// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>Builds the <see cref="RunGraph"/> of one execution from its recorded history.</summary>
/// <remarks>
/// <strong>History order is what edges are made of.</strong> A turn is recorded as its marker, then the events that
/// arrived, then the work the workflow scheduled in answer. The work one turn schedules is one batch, and each node of a
/// batch gets an edge from every node that finished since the previous batch, so a fan-in shows all its branches. When
/// nothing finished in between, the batch follows whatever the previous batch followed. The completion of the execution
/// belongs to the batch of the turn that recorded it.
/// <para>
/// <strong>Events.</strong> A wait with a timeout is recorded as a timer carrying the event name, and is the node the
/// event resolves. A wait without a timeout leaves no record, so the arriving event is a node of its own: it follows
/// what had finished since the previous batch, and the next batch follows the event rather than repeating those edges.
/// </para>
/// <para>
/// <strong>Approvals.</strong> An approval is a node from its request to its decision, expiry or withdrawal. A decision
/// and a withdrawal name the approval's id, so one made for an approval that has since been asked again under a new id
/// answers nothing. A withdrawal is something the body does while it schedules, so nothing is drawn as following it.
/// The store closes whatever an ended execution left open, so such an approval is
/// <see cref="RunGraphNodeState.Canceled"/>, never waiting; where the execution continued as new, its decision may be
/// in the turn that is not stored, so it is <see cref="RunGraphNodeState.NotRecorded"/>.
/// </para>
/// <para>
/// <strong>What is not a node.</strong> The execution deadline timer decorates the start node. Turn markers, sent
/// events, recorded versions, suspension, resumption and rewind records add nothing. A history state record only fills
/// in a start or end that no other record describes. An entity lock is one node from its request to its release;
/// releases carry no correlation, so the most recently granted lock is released first.
/// </para>
/// <para>
/// <strong>Continued as new.</strong> The graph of such an execution ends in a
/// <see cref="RunGraphNodeKind.ContinuedAsNew"/> node instead of an <see cref="RunGraphNodeKind.End"/> node. The
/// engine does not store the turn that continued it, so work whose outcome arrived in that turn has none on record:
/// it is <see cref="RunGraphNodeState.NotRecorded"/>, as is any work an ended execution holds no outcome for. A
/// rewound execution is reported as continued as new too, but its history records how it ended, so a recorded
/// failure, termination or cancellation keeps the ordinary end node. A recorded success does not. Such an execution
/// ran even when its history records nothing, so its start node is never <see cref="RunGraphNodeState.Pending"/>.
/// </para>
/// <para>
/// A record that cannot be read or correlated is skipped: this is a picture of the history, not a check of it.
/// </para>
/// <para>
/// <strong>Retries.</strong> Each attempt of a retried step is a node of its own, with the number history records for it
/// (<see cref="RunGraphNode.Attempt"/>). History does not name the attempt before it, so
/// <see cref="RunGraphNode.PreviousAttemptId"/> is worked out: the oldest failed step of the same name and version with
/// the number before, preferring one with the same input, that no other step follows. Where identical calls retry side
/// by side, which of them an attempt belongs to cannot be told. Sub-workflows and entity calls record no number.
/// </para>
/// </remarks>
public static class RunGraphBuilder
{
	/// <summary>Builds the run graph of one execution.</summary>
	/// <param name="history">The execution's history as the history endpoint returns it; it is read in sequence-number order.</param>
	/// <param name="executionStatus">
	/// The execution's status as the API reports it, or <see langword="null"/>. It is used when the history records no
	/// completion, which is the case for an execution that continued as new: the engine does not store the turn that
	/// did so. <c>ContinuedAsNew</c> also replaces a recorded success. A status that is not terminal is ignored.
	/// </param>
	/// <param name="nextExecutionId">
	/// The id of the execution that took over from this one, or <see langword="null"/> when the caller does not know it.
	/// It is carried by the <see cref="RunGraphNodeKind.ContinuedAsNew"/> node and ignored when there is none.
	/// </param>
	/// <returns>The graph. It always has a start node and an end node, even for an empty history.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="history"/> is <see langword="null"/>.</exception>
	public static RunGraph Build(IReadOnlyList<WorkflowHistoryEventResponse> history, string? executionStatus = null, string? nextExecutionId = null)
	{
		ArgumentNullException.ThrowIfNull(history);

		Accumulator accumulator = new();
		foreach (WorkflowHistoryEventResponse entry in history.OrderBy(item => item.SequenceNumber))
		{
			accumulator.Apply(entry);
		}

		return accumulator.ToGraph(executionStatus, nextExecutionId);
	}

	private static RunGraphNodeState? ToOutcome(string? status) => status switch
	{
		"Completed" => RunGraphNodeState.Completed,
		"Failed" => RunGraphNodeState.Failed,
		"Terminated" => RunGraphNodeState.Terminated,
		"Canceled" => RunGraphNodeState.Canceled,
		"ContinuedAsNew" => RunGraphNodeState.ContinuedAsNew,
		_ => null,
	};

	private static bool TryRead(JsonElement element, string name, out JsonElement value)
	{
		if (element.ValueKind == JsonValueKind.Object)
		{
			return element.TryGetProperty(name, out value);
		}

		value = default;
		return false;
	}

	private static string? ReadString(JsonElement element, string name)
		=> TryRead(element, name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

	// A payload is a string produced by a pluggable serializer, so it is passed on as it is and never parsed here.
	private static string? ReadPayload(JsonElement element, string name)
	{
		if (!TryRead(element, name, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
		{
			return null;
		}

		return value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText();
	}

	private static int? ReadInt(JsonElement element, string name)
		=> TryRead(element, name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : null;

	private static DateTimeOffset? ReadTime(JsonElement element, string name)
		=> TryRead(element, name, out JsonElement value) && value.ValueKind == JsonValueKind.String && value.TryGetDateTimeOffset(out DateTimeOffset time) ? time : null;

	private static string[] ReadStrings(JsonElement element, string name)
		=> TryRead(element, name, out JsonElement value) && value.ValueKind == JsonValueKind.Array
			? [.. value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!)]
			: [];

	private static RunGraphFailure? ReadFailure(JsonElement record)
	{
		RunGraphFailure? failure = TryRead(record, "failureDetails", out JsonElement value) ? ReadFailureDetails(value) : null;
		string? reason = ReadString(record, "reason");
		string? details = ReadString(record, "details");

		return reason is null && details is null
			? failure
			: (failure ?? new RunGraphFailure()) with { Reason = reason, Details = details };
	}

	private static RunGraphFailure? ReadFailureDetails(JsonElement failure)
		=> failure.ValueKind != JsonValueKind.Object
			? null
			: new RunGraphFailure
			{
				ErrorType = ReadString(failure, "errorType"),
				ErrorMessage = ReadString(failure, "errorMessage"),
				StackTrace = ReadString(failure, "stackTrace"),
				InnerFailure = TryRead(failure, "innerFailure", out JsonElement inner) ? ReadFailureDetails(inner) : null,
			};

	private static RunGraphNode CreateNode(WorkflowHistoryEventResponse entry, RunGraphNodeKind kind, RunGraphNodeState state, JsonElement raw)
		=> new()
		{
			Id = entry.SequenceNumber,
			Kind = kind,
			State = state,
			Name = ReadString(raw, "name"),
			Version = ReadString(raw, "version"),
			TaskId = entry.EventId,
			Input = ReadPayload(raw, "input"),
			SequenceNumber = entry.SequenceNumber,
			StartedAt = entry.Timestamp,
		};

	/// <summary>The graph under construction. Nodes are addressed by their position in the node list; position 0 is the start node.</summary>
	private sealed class Accumulator
	{
		private readonly List<RunGraphNode> _nodes = [new() { Id = RunGraph.START_NODE_ID, Kind = RunGraphNodeKind.Start, State = RunGraphNodeState.Pending }];
		private readonly List<RunGraphEdge> _edges = [];

		// Task id, which is unique within an execution, to node.
		private readonly Dictionary<int, int> _tasks = [];

		// Unresolved event waits with a timeout, oldest first: an event resolves the oldest one of its name.
		private readonly List<int> _eventWaits = [];

		// Granted and not yet released, in grant order.
		private readonly List<int> _heldLocks = [];

		// What finished since the previous batch, in the order it finished.
		private readonly List<int> _finished = [];

		// Nodes of events that no recorded wait accounts for.
		private readonly HashSet<int> _arrivals = [];

		// Finished nodes that such an event already follows, so the next batch need not.
		private readonly HashSet<int> _followed = [];

		// Numbered attempts of steps, as what tells their input apart in either kind of read.
		private readonly Dictionary<int, (string? Input, long? Size)> _attemptInputs = [];

		// Failed attempts that a later one already follows.
		private readonly HashSet<int> _retried = [];

		private List<int> _previousSources = [0];
		private List<int>? _batchSources;
		private RunGraphNode _end = new() { Id = RunGraph.END_NODE_ID, Kind = RunGraphNodeKind.End, State = RunGraphNodeState.Pending };
		private WorkflowHistoryEventResponse? _historyState;
		private int? _deadlineTimerId;

		private bool Ended => _end.State != RunGraphNodeState.Pending;

		public void Apply(WorkflowHistoryEventResponse entry)
		{
			JsonElement raw = entry.Raw.GetValueOrDefault();
			switch (entry.EventType)
			{
				case "TurnStarted":
				case "TurnCompleted":
					CloseBatch();
					break;

				case "ExecutionStarted":
					Start(entry, raw);
					break;

				case "StepScheduled":
					ScheduleStep(entry, raw);
					break;

				case "SubWorkflowCreated":
					Schedule(entry, CreateNode(entry, RunGraphNodeKind.SubWorkflow, RunGraphNodeState.Scheduled, raw) with { TargetInstanceId = ReadString(raw, "instanceId") });
					break;

				case "EntityCallScheduled":
					Schedule(entry, CreateNode(entry, RunGraphNodeKind.EntityCall, RunGraphNodeState.Scheduled, raw) with { TargetInstanceId = ReadString(raw, "instanceId") });
					break;

				case "EntityLockRequested":
					Schedule(entry, CreateNode(entry, RunGraphNodeKind.EntityLock, RunGraphNodeState.Waiting, raw) with { LockSet = ReadStrings(raw, "lockSet") });
					break;

				case "TimerCreated":
					CreateTimer(entry, raw);
					break;

				case "ApprovalRequested":
					RequestApproval(entry, raw);
					break;

				case "ApprovalResolved":
					Decide(entry, raw);
					break;

				case "ApprovalCanceled":
					Withdraw(entry, raw);
					break;

				case "StepCompleted":
					Settle(entry, raw, RunGraphNodeKind.Step, RunGraphNodeState.Completed);
					break;

				case "StepFailed":
					Settle(entry, raw, RunGraphNodeKind.Step, RunGraphNodeState.Failed);
					break;

				case "SubWorkflowCompleted":
					Settle(entry, raw, RunGraphNodeKind.SubWorkflow, RunGraphNodeState.Completed);
					break;

				case "SubWorkflowFailed":
					Settle(entry, raw, RunGraphNodeKind.SubWorkflow, RunGraphNodeState.Failed);
					break;

				case "EntityCallCompleted":
					Settle(entry, raw, RunGraphNodeKind.EntityCall, RunGraphNodeState.Completed);
					break;

				case "EntityCallFailed":
					Settle(entry, raw, RunGraphNodeKind.EntityCall, RunGraphNodeState.Failed);
					break;

				case "EntityLockGranted":
					Grant(entry, raw);
					break;

				case "EntityLockReleased":
					Release(entry);
					break;

				case "TimerFired":
					Fire(entry, raw);
					break;

				case "EventRaised":
					Receive(entry, raw);
					break;

				case "ExecutionCompleted":
				case "ContinueAsNew":
					Complete(entry, raw);
					break;

				case "HistoryState":
					_historyState = entry;
					break;
			}
		}

		public RunGraph ToGraph(string? executionStatus, string? nextExecutionId)
		{
			if (_historyState is { } historyState)
			{
				ApplyHistoryState(historyState);
			}

			ApplyExecutionStatus(ToOutcome(executionStatus));

			if (Ended)
			{
				// The store closed the approvals the execution left open. One that continued as new may have been decided
				// in the turn that is not stored, so nothing is claimed about it.
				RunGraphNodeState leftOpen = _end.State == RunGraphNodeState.ContinuedAsNew ? RunGraphNodeState.NotRecorded : RunGraphNodeState.Canceled;

				for (int index = 0; index < _nodes.Count; index++)
				{
					if (_nodes[index].State is RunGraphNodeState.Scheduled or RunGraphNodeState.Waiting)
					{
						_nodes[index] = _nodes[index] with { State = _nodes[index].Kind == RunGraphNodeKind.Approval ? leftOpen : RunGraphNodeState.NotRecorded };
					}
				}
			}

			// Decided only now, because a recorded termination can still override a recorded continue-as-new.
			if (_end.State == RunGraphNodeState.ContinuedAsNew)
			{
				_end = _end with { Kind = RunGraphNodeKind.ContinuedAsNew, NextExecutionId = nextExecutionId };

				// It handed over, so it started, whatever its history holds.
				if (_nodes[0].State == RunGraphNodeState.Pending)
				{
					_nodes[0] = _nodes[0] with { State = RunGraphNodeState.Completed };
				}
			}

			return new RunGraph { Nodes = [.. _nodes, _end], Edges = _edges };
		}

		private void ApplyExecutionStatus(RunGraphNodeState? reported)
		{
			if (!Ended && reported is { } outcome)
			{
				SetEnd(outcome, output: null, failure: null, sequenceNumber: null, endedAt: null);
			}
			else if (reported == RunGraphNodeState.ContinuedAsNew && _end.State == RunGraphNodeState.Completed)
			{
				_end = _end with { State = RunGraphNodeState.ContinuedAsNew };
			}
		}

		private void Start(WorkflowHistoryEventResponse entry, JsonElement raw)
		{
			_nodes[0] = _nodes[0] with
			{
				State = RunGraphNodeState.Completed,
				Name = ReadString(raw, "name"),
				Version = ReadString(raw, "version"),
				Input = ReadPayload(raw, "input"),
				SequenceNumber = entry.SequenceNumber,
				StartedAt = entry.Timestamp,
				EndedAt = entry.Timestamp,
			};
			SetDeadline(ReadTime(raw, "deadline"));
		}

		private void SetDeadline(DateTimeOffset? dueAt)
		{
			if (dueAt is { } value)
			{
				_nodes[0] = _nodes[0] with { Deadline = new RunGraphDeadline { DueAt = value } };
			}
		}

		private void ScheduleStep(WorkflowHistoryEventResponse entry, JsonElement raw)
		{
			RunGraphNode node = CreateNode(entry, RunGraphNodeKind.Step, RunGraphNodeState.Scheduled, raw) with { Attempt = ReadInt(raw, "attempt") };
			if (node.Attempt is not { } attempt)
			{
				Schedule(entry, node);
				return;
			}

			// A summary read holds a preview and a size in place of the input.
			(string? Input, long? Size) input = (entry.PayloadPreview ?? node.Input, entry.PayloadSize);
			int? previous = FindPreviousAttempt(node, attempt, input);

			if (Schedule(entry, previous is { } found ? node with { PreviousAttemptId = _nodes[found].Id } : node) is { } index)
			{
				_attemptInputs[index] = input;
				if (previous is { } retried)
				{
					_retried.Add(retried);
				}
			}
		}

		private int? FindPreviousAttempt(RunGraphNode next, int attempt, (string? Input, long? Size) input)
		{
			int? other = null;
			for (int index = 0; index < _nodes.Count; index++)
			{
				RunGraphNode candidate = _nodes[index];
				if (candidate is not { Kind: RunGraphNodeKind.Step, State: RunGraphNodeState.Failed }
					|| candidate.Attempt != attempt - 1
					|| _retried.Contains(index)
					|| !string.Equals(candidate.Name, next.Name, StringComparison.Ordinal)
					|| !string.Equals(candidate.Version, next.Version, StringComparison.Ordinal))
				{
					continue;
				}

				if (_attemptInputs.GetValueOrDefault(index) == input)
				{
					return index;
				}

				other ??= index;
			}

			return other;
		}

		private int? Schedule(WorkflowHistoryEventResponse entry, RunGraphNode node)
		{
			if (Ended)
			{
				return null;
			}

			int index = _nodes.Count;
			_nodes.Add(node);
			Link(BatchSources(), node.Id);

			if (entry.EventId is { } taskId)
			{
				_tasks[taskId] = index;
			}

			return index;
		}

		private void CreateTimer(WorkflowHistoryEventResponse entry, JsonElement raw)
		{
			DateTimeOffset? fireAt = ReadTime(raw, "fireAt");
			if (TryRead(raw, "isExecutionDeadline", out JsonElement isDeadline) && isDeadline.ValueKind == JsonValueKind.True)
			{
				if (!Ended)
				{
					// A later deadline supersedes an earlier one, whose timer may still fire and means nothing.
					_deadlineTimerId = entry.EventId;
					SetDeadline(fireAt);
				}

				return;
			}

			string? eventName = ReadString(raw, "eventName");
			RunGraphNodeKind kind = eventName is null ? RunGraphNodeKind.Timer : RunGraphNodeKind.EventWait;
			RunGraphNode node = CreateNode(entry, kind, RunGraphNodeState.Waiting, raw) with { Name = eventName, DueAt = fireAt };

			if (Schedule(entry, node) is { } index && eventName is not null)
			{
				_eventWaits.Add(index);
			}
		}

		private void RequestApproval(WorkflowHistoryEventResponse entry, JsonElement raw)
			=> Schedule(entry, CreateNode(entry, RunGraphNodeKind.Approval, RunGraphNodeState.Waiting, raw) with
			{
				Name = ReadString(raw, "groupName"),
				ApprovalId = ReadString(raw, "approvalId"),
				Description = ReadString(raw, "description"),
				DueAt = ReadTime(raw, "expiresAt"),
			});

		// By task id and then by approval id, as the engine matches it.
		private bool TryFindApproval(JsonElement raw, out int index)
			=> TryFindOpen(ReadInt(raw, "taskScheduledId"), out index)
				&& _nodes[index].Kind == RunGraphNodeKind.Approval
				&& string.Equals(_nodes[index].ApprovalId, ReadString(raw, "approvalId"), StringComparison.Ordinal);

		private void Decide(WorkflowHistoryEventResponse entry, JsonElement raw)
		{
			RunGraphNodeState? decided = ReadString(raw, "decision") switch
			{
				"Approve" => RunGraphNodeState.Approved,
				"Deny" => RunGraphNodeState.Denied,
				"TimeOut" => RunGraphNodeState.TimedOut,
				_ => null,
			};

			if (decided is not { } state || !TryFindApproval(raw, out int index))
			{
				return;
			}

			Resolve(index, _nodes[index] with
			{
				State = state,
				DecisionReason = ReadString(raw, "reason"),
				DecidedBy = ReadString(raw, "decidedBy"),
				OutcomeSequenceNumber = entry.SequenceNumber,
				EndedAt = entry.Timestamp,
			});
		}

		private void Withdraw(WorkflowHistoryEventResponse entry, JsonElement raw)
		{
			if (TryFindApproval(raw, out int index))
			{
				// Not among what finished: the work the same turn schedules does not follow from the withdrawal.
				_nodes[index] = _nodes[index] with
				{
					State = RunGraphNodeState.Canceled,
					OutcomeSequenceNumber = entry.SequenceNumber,
					EndedAt = entry.Timestamp,
				};
			}
		}

		private bool TryFindOpen(int? taskId, out int index)
		{
			index = 0;
			return taskId is { } id
				&& _tasks.TryGetValue(id, out index)
				&& _nodes[index].State is RunGraphNodeState.Scheduled or RunGraphNodeState.Waiting;
		}

		private void Resolve(int index, RunGraphNode resolved)
		{
			CloseBatch();
			_nodes[index] = resolved;
			_finished.Add(index);
		}

		private void Settle(WorkflowHistoryEventResponse entry, JsonElement raw, RunGraphNodeKind kind, RunGraphNodeState state)
		{
			if (!TryFindOpen(ReadInt(raw, "taskScheduledId"), out int index))
			{
				return;
			}

			// A refused lock request is answered with a failed entity call.
			bool isRefusedLock = _nodes[index].Kind == RunGraphNodeKind.EntityLock
				&& kind == RunGraphNodeKind.EntityCall
				&& state == RunGraphNodeState.Failed;
			if (_nodes[index].Kind != kind && !isRefusedLock)
			{
				return;
			}

			Resolve(index, _nodes[index] with
			{
				State = state,
				Output = ReadPayload(raw, "result"),
				Failure = state == RunGraphNodeState.Failed ? ReadFailure(raw) : null,
				OutcomeSequenceNumber = entry.SequenceNumber,
				EndedAt = entry.Timestamp,
			});
		}

		private void Grant(WorkflowHistoryEventResponse entry, JsonElement raw)
		{
			if (TryFindOpen(ReadInt(raw, "taskScheduledId"), out int index) && _nodes[index].Kind == RunGraphNodeKind.EntityLock)
			{
				// The grant is what the locked section is scheduled after, so the lock finishes here as far as edges go.
				Resolve(index, _nodes[index] with { State = RunGraphNodeState.Held, OutcomeSequenceNumber = entry.SequenceNumber });
				_heldLocks.Add(index);
			}
		}

		private void Release(WorkflowHistoryEventResponse entry)
		{
			if (_heldLocks.Count == 0)
			{
				return;
			}

			int index = _heldLocks[^1];
			_heldLocks.RemoveAt(_heldLocks.Count - 1);
			_nodes[index] = _nodes[index] with { State = RunGraphNodeState.Completed, EndedAt = entry.Timestamp };
		}

		private void Fire(WorkflowHistoryEventResponse entry, JsonElement raw)
		{
			int? timerId = ReadInt(raw, "timerId");
			if (timerId is not null && timerId == _deadlineTimerId)
			{
				if (!Ended && _nodes[0].Deadline is { } deadline)
				{
					_nodes[0] = _nodes[0] with { Deadline = deadline with { IsExceeded = true } };
				}

				return;
			}

			if (!TryFindOpen(timerId, out int index) || _nodes[index].Kind is not (RunGraphNodeKind.Timer or RunGraphNodeKind.EventWait))
			{
				return;
			}

			bool timedOut = _eventWaits.Remove(index);
			Resolve(index, _nodes[index] with
			{
				State = timedOut ? RunGraphNodeState.TimedOut : RunGraphNodeState.Completed,
				OutcomeSequenceNumber = entry.SequenceNumber,
				EndedAt = entry.Timestamp,
			});
		}

		private void Receive(WorkflowHistoryEventResponse entry, JsonElement raw)
		{
			if (Ended)
			{
				return;
			}

			string? name = ReadString(raw, "name");
			string? payload = ReadPayload(raw, "input");
			int position = _eventWaits.FindIndex(wait => string.Equals(_nodes[wait].Name, name, StringComparison.OrdinalIgnoreCase));
			if (position >= 0)
			{
				int index = _eventWaits[position];
				_eventWaits.RemoveAt(position);
				Resolve(index, _nodes[index] with
				{
					State = RunGraphNodeState.Completed,
					Output = payload,
					OutcomeSequenceNumber = entry.SequenceNumber,
					EndedAt = entry.Timestamp,
				});
				return;
			}

			CloseBatch();

			// Other arrivals are left out, so events awaited together stay side by side instead of forming a chain.
			List<int> before = [.. _finished.Where(index => !_arrivals.Contains(index))];
			int arrival = _nodes.Count;
			_nodes.Add(new RunGraphNode
			{
				Id = entry.SequenceNumber,
				Kind = RunGraphNodeKind.EventWait,
				State = RunGraphNodeState.Completed,
				Name = name,
				Output = payload,
				SequenceNumber = entry.SequenceNumber,
				OutcomeSequenceNumber = entry.SequenceNumber,
				EndedAt = entry.Timestamp,
			});
			Link(before.Count > 0 ? before : _previousSources, entry.SequenceNumber);

			_followed.UnionWith(before);
			_arrivals.Add(arrival);
			_finished.Add(arrival);
		}

		private void Complete(WorkflowHistoryEventResponse entry, JsonElement raw)
		{
			RunGraphNodeState outcome = ToOutcome(ReadString(raw, "orchestrationStatus"))
				?? (entry.EventType == "ContinueAsNew" ? RunGraphNodeState.ContinuedAsNew : RunGraphNodeState.Completed);

			// Termination overrides an execution that had already planned to continue as new. Any other second completion
			// is a replay artifact, as it is to the engine.
			if (Ended && !(_end.State == RunGraphNodeState.ContinuedAsNew && outcome == RunGraphNodeState.Terminated))
			{
				return;
			}

			SetEnd(outcome, ReadPayload(raw, "result"), ReadFailure(raw), entry.SequenceNumber, entry.Timestamp);
		}

		private void ApplyHistoryState(WorkflowHistoryEventResponse entry)
		{
			if (!TryRead(entry.Raw.GetValueOrDefault(), "state", out JsonElement snapshot))
			{
				return;
			}

			if (_nodes[0].State == RunGraphNodeState.Pending)
			{
				DateTimeOffset? createdAt = ReadTime(snapshot, "createdTime");
				_nodes[0] = _nodes[0] with
				{
					State = RunGraphNodeState.Completed,
					Name = ReadString(snapshot, "name"),
					Version = ReadString(snapshot, "version"),
					Input = ReadPayload(snapshot, "input"),
					SequenceNumber = entry.SequenceNumber,
					StartedAt = createdAt,
					EndedAt = createdAt,
				};
			}

			if (!Ended && ToOutcome(ReadString(snapshot, "orchestrationStatus")) is { } outcome)
			{
				SetEnd(outcome, ReadPayload(snapshot, "output"), ReadFailure(snapshot), entry.SequenceNumber, ReadTime(snapshot, "completedTime"));
			}
		}

		private void SetEnd(RunGraphNodeState state, string? output, RunGraphFailure? failure, long? sequenceNumber, DateTimeOffset? endedAt)
		{
			if (!Ended)
			{
				Link(BatchSources(), RunGraph.END_NODE_ID);
			}

			_end = _end with
			{
				State = state,
				Output = output,
				Failure = failure,
				OutcomeSequenceNumber = sequenceNumber,
				EndedAt = endedAt,
			};
		}

		private List<int> BatchSources()
		{
			if (_batchSources is null)
			{
				List<int> sources = [.. _finished.Where(index => !_followed.Contains(index))];
				_batchSources = sources.Count > 0 ? sources : _previousSources;
				_finished.Clear();
				_followed.Clear();
			}

			return _batchSources;
		}

		private void CloseBatch()
		{
			if (_batchSources is not null)
			{
				_previousSources = _batchSources;
				_batchSources = null;
			}
		}

		private void Link(List<int> sources, long targetId)
		{
			foreach (int source in sources)
			{
				_edges.Add(new RunGraphEdge { SourceId = _nodes[source].Id, TargetId = targetId });
			}
		}
	}
}

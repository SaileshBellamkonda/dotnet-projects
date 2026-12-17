// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

public static partial class RunGraphBuilder
{
	private sealed partial class Accumulator
	{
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
	}
}

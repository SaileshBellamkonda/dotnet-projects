// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Accumulates a workflow instance's replayable history into the state a replay executor folds it into:
/// the events seen so far, the two events that mark an execution's start and end, and the lifecycle status those
/// events (plus suspend/resume) drive.
/// </summary>
/// <remarks>
/// The replay-state bookkeeping rules are determinism-critical: <c>StepCompleted</c> de-duplication by event
/// id, the "a second <see cref="ExecutionStartedRecord"/> is corruption" guard, the continue-as-new-then-terminated
/// status override, and the suspend/resume status transitions.
/// <see cref="Output"/> returns only the completed execution's result, never conflated with a failure description
/// (<see cref="FailureDetails"/> is its own, independently readable property here), and <see cref="CompletedTime"/>
/// is a plain nullable <see cref="DateTime"/> rather than a "safe max date" sentinel, matching
/// <see cref="WorkflowSnapshot.CompletedTime"/>'s own convention.
/// </remarks>
public sealed class WorkflowReplayState
{
	private readonly List<WorkflowEvent> _events = [];
	private readonly List<WorkflowEvent> _newEvents = [];
	private readonly List<WorkflowEvent> _pastEvents = [];
	private readonly HashSet<int> _completedTaskEventIds = [];
	private WorkflowStatus _status = WorkflowStatus.Running;

	/// <summary>Initializes a new, empty instance of the <see cref="WorkflowReplayState"/> class.</summary>
	public WorkflowReplayState()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowReplayState"/> class, replaying a previously-persisted history.</summary>
	/// <param name="pastHistory">The instance's previously-persisted history, applied in order as past (already-replayed) events.</param>
	/// <exception cref="ArgumentNullException"><paramref name="pastHistory"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException"><paramref name="pastHistory"/> contains more than one <see cref="ExecutionStartedRecord"/>.</exception>
	public WorkflowReplayState(IEnumerable<WorkflowEvent> pastHistory)
	{
		ArgumentNullException.ThrowIfNull(pastHistory);

		foreach (WorkflowEvent workflowEvent in pastHistory)
		{
			AddEvent(workflowEvent, isNewEvent: false);
		}
	}

	/// <summary>Gets every event recorded for this instance so far, in the order they were added.</summary>
	/// <remarks>Frequently the concatenation of <see cref="PastEvents"/> and <see cref="NewEvents"/>, but not guaranteed to be — a duplicate <c>StepCompleted</c> event is silently dropped from all three.</remarks>
	public IReadOnlyList<WorkflowEvent> Events => _events;

	/// <summary>Gets the subset of <see cref="Events"/> added as new, not-yet-persisted events.</summary>
	public IReadOnlyList<WorkflowEvent> NewEvents => _newEvents;

	/// <summary>Gets the subset of <see cref="Events"/> that were already persisted before this replay began.</summary>
	public IReadOnlyList<WorkflowEvent> PastEvents => _pastEvents;

	/// <summary>Gets the event that marked this execution's start, or <see langword="null"/> if none has been recorded yet.</summary>
	public ExecutionStartedRecord? ExecutionStartedEvent { get; private set; }

	/// <summary>Gets the event that marked this execution's end, or <see langword="null"/> while it is still running.</summary>
	public ExecutionCompletedRecord? ExecutionCompletedEvent { get; private set; }

	/// <summary>Gets the UTC instant this execution was created.</summary>
	/// <exception cref="InvalidOperationException">No <see cref="ExecutionStartedRecord"/> has been recorded yet.</exception>
	public DateTime CreatedTime => GetExecutionStartedEventOrThrow().Timestamp;

	/// <summary>Gets the UTC instant this execution finished, or <see langword="null"/> while still running.</summary>
	public DateTime? CompletedTime => ExecutionCompletedEvent?.Timestamp;

	/// <summary>Gets the serialized input this execution started with.</summary>
	/// <exception cref="InvalidOperationException">No <see cref="ExecutionStartedRecord"/> has been recorded yet.</exception>
	public string? Input => GetExecutionStartedEventOrThrow().Input;

	/// <summary>Gets the serialized output this execution produced, or <see langword="null"/> if it has not completed successfully.</summary>
	public string? Output => ExecutionCompletedEvent?.Result;

	/// <summary>Gets the details of the failure that ended this execution, if it ended in failure.</summary>
	public FailureDetails? FailureDetails => ExecutionCompletedEvent?.FailureDetails;

	/// <summary>Gets the workflow's registered name.</summary>
	/// <exception cref="InvalidOperationException">No <see cref="ExecutionStartedRecord"/> has been recorded yet.</exception>
	public string? Name => GetExecutionStartedEventOrThrow().Name;

	/// <summary>Gets the workflow's registered version.</summary>
	/// <exception cref="InvalidOperationException">No <see cref="ExecutionStartedRecord"/> has been recorded yet.</exception>
	public string? Version => GetExecutionStartedEventOrThrow().Version;

	/// <summary>Gets the user-supplied, queryable key/value tags attached to this instance.</summary>
	/// <remarks>
	/// Deliberately does not throw when no <see cref="ExecutionStartedRecord"/> has been recorded yet — this
	/// property must be safely readable from defensive/diagnostic code paths that run before an instance's
	/// history is known to be well-formed (mirrors <see cref="Instance"/>/<see cref="Parent"/>).
	/// </remarks>
	public IReadOnlyDictionary<string, string>? Tags => ExecutionStartedEvent?.Tags;

	/// <summary>Gets a value indicating whether the instance is hidden.</summary>
	/// <value><see langword="true"/> if the recorded start says the instance is hidden; otherwise, <see langword="false"/>.</value>
	/// <remarks>Deliberately does not throw when no <see cref="ExecutionStartedRecord"/> has been recorded yet -- mirrors <see cref="Tags"/>.</remarks>
	public bool IsHidden => ExecutionStartedEvent?.IsHidden ?? false;

	/// <summary>Gets the fairness key of the instance, or <see langword="null"/> when it has none.</summary>
	/// <remarks>Deliberately does not throw when no <see cref="ExecutionStartedRecord"/> has been recorded yet -- mirrors <see cref="Tags"/>.</remarks>
	public string? FairnessKey => ExecutionStartedEvent?.FairnessKey;

	/// <summary>Gets the UTC instant this execution was scheduled to start, or <see langword="null"/> if it started as soon as claimed.</summary>
	/// <remarks>Deliberately does not throw when no <see cref="ExecutionStartedRecord"/> has been recorded yet -- mirrors <see cref="Tags"/>.</remarks>
	public DateTime? ScheduledStartTime => ExecutionStartedEvent?.ScheduledStartTime;

	/// <summary>Gets this execution's current lifecycle status.</summary>
	/// <exception cref="InvalidOperationException">No <see cref="ExecutionStartedRecord"/> has been recorded yet.</exception>
	public WorkflowStatus Status
	{
		get
		{
			GetExecutionStartedEventOrThrow();
			return _status;
		}
	}

	/// <summary>Gets the identity of the workflow instance and execution this state describes, or <see langword="null"/> if no <see cref="ExecutionStartedRecord"/> has been recorded yet.</summary>
	public WorkflowInstanceId? Instance => ExecutionStartedEvent?.Instance;

	/// <summary>Gets the parent workflow that created this instance, if it is a sub-workflow.</summary>
	public ParentWorkflowInfo? Parent => ExecutionStartedEvent?.Parent;

	/// <summary>Gets whether this state's recorded history is internally consistent.</summary>
	/// <value>
	/// <see langword="true"/> if no events have been recorded yet, only a single <see cref="WorkflowEventType.TurnStarted"/>
	/// event has been recorded, or an <see cref="ExecutionStartedRecord"/> has been recorded; otherwise
	/// <see langword="false"/>, indicating the replayed history is corrupt.
	/// </value>
	public bool IsValid =>
		_events.Count == 0
		|| (_events.Count == 1 && _events[0].EventType == WorkflowEventType.TurnStarted)
		|| ExecutionStartedEvent is not null;

	/// <summary>Records a new event, folding it into <see cref="Events"/> and the derived state above.</summary>
	/// <param name="workflowEvent">The event to record.</param>
	/// <param name="isNewEvent">Whether this is a newly-produced event (added to <see cref="NewEvents"/>) rather than a previously-persisted one being replayed (added to <see cref="PastEvents"/>).</param>
	/// <exception cref="ArgumentNullException"><paramref name="workflowEvent"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">A second <see cref="ExecutionStartedRecord"/> was recorded for this state.</exception>
	public void AddEvent(WorkflowEvent workflowEvent, bool isNewEvent = true)
	{
		ArgumentNullException.ThrowIfNull(workflowEvent);

		if (IsDuplicateTaskCompletion(workflowEvent))
		{
			return;
		}

		_events.Add(workflowEvent);
		(isNewEvent ? _newEvents : _pastEvents).Add(workflowEvent);

		SetMarkerEvents(workflowEvent);
	}

	private ExecutionStartedRecord GetExecutionStartedEventOrThrow()
		=> ExecutionStartedEvent ?? throw new InvalidOperationException("An ExecutionStarted event is required.");

	private bool IsDuplicateTaskCompletion(WorkflowEvent workflowEvent)
		=> workflowEvent.EventId >= 0
			&& workflowEvent.EventType == WorkflowEventType.StepCompleted
			&& !_completedTaskEventIds.Add(workflowEvent.EventId);

	private void SetMarkerEvents(WorkflowEvent workflowEvent)
	{
		switch (workflowEvent)
		{
			case ExecutionStartedRecord started:
				if (ExecutionStartedEvent is not null)
				{
					throw new InvalidOperationException("Multiple ExecutionStarted events were recorded for one execution; the replayed history is corrupt.");
				}

				ExecutionStartedEvent = started;
				break;

			case ExecutionCompletedRecord completed:
				if (ExecutionCompletedEvent is null)
				{
					ExecutionCompletedEvent = completed;
					_status = completed.Status;
				}
				else if (_status == WorkflowStatus.ContinuedAsNew && completed.Status == WorkflowStatus.Terminated)
				{
					// Termination is forceful: it overrides an execution that had already planned to continue-as-new.
					ExecutionCompletedEvent = completed;
					_status = completed.Status;
				}

				// Otherwise a duplicate/late completion is a legitimate replay artifact, not a code-change signal — discard it.
				break;

			case ExecutionSuspendedRecord:
				_status = WorkflowStatus.Suspended;
				break;

			case ExecutionResumedRecord:
				if (ExecutionCompletedEvent is null)
				{
					_status = WorkflowStatus.Running;
				}

				break;
		}
	}
}

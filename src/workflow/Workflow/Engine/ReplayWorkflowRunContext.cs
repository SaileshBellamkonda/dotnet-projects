// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The concrete <see cref="WorkflowRunContext"/> a replayed workflow executes against.
/// </summary>
/// <remarks>
/// Owns the two determinism-critical bookkeeping maps: <c>openTasks</c> (task id → the <see cref="TaskCompletionSource{TResult}"/>
/// an in-flight <see cref="ScheduleStep{TResult}(string, string?, object?[])"/>/<see cref="CreateSubWorkflow{TResult}(string, string?, string?, object?)"/>/<see cref="CreateTimer{T}"/>
/// call is awaiting) and <c>pendingActions</c> (task id → the action scheduled at that sequence position, not yet
/// confirmed by a matching historical event). Every method that constructs a new task id and adds to
/// <c>pendingActions</c> is only ever called from the workflow thread, which <see cref="WorkflowReplayExecutor"/>
/// guarantees is single-threaded (its private <see cref="SynchronizationContext"/> over <see cref="InlineTaskScheduler"/>)
/// — so no locking is needed around either map.
/// </remarks>
internal sealed partial class ReplayWorkflowRunContext : WorkflowRunContext
{
	/// <summary>
	/// The namespace <see cref="NewGuid"/> derives execution-scoped identifiers within.
	/// </summary>
	/// <remarks>
	/// <strong>This value must never change.</strong> It is part of the derivation, so a different namespace makes
	/// every workflow that has already recorded a GUID derive a different one on its next replay.
	/// </remarks>
	private static readonly Guid _guidNamespace = new("6514b4e7-7992-4a39-b32f-2af3505ef154");

	/// <summary>The options an options-less <see cref="ScheduleStep{TResult}(string, string?, object?[])"/> call schedules with — no attempt timeout, no abandon token.</summary>
	private static readonly StepScheduleOptions _defaultStepScheduleOptions = new();

	private readonly SortedDictionary<int, WorkflowAction> _pendingActions = [];
	private readonly Dictionary<int, OpenTask> _openTasks = [];

	/// <summary>Approvals still awaiting a decision, by the task id of the request.</summary>
	private readonly Dictionary<int, OpenApproval> _openApprovals = [];
	private readonly Queue<WorkflowEvent> _eventsWhileSuspended = new();
	private readonly IPayloadSerializer _payloadSerializer;

	/// <summary>The execution id <see cref="NewGuid"/> derives its values from, or <see langword="null"/> for this execution's own.</summary>
	private readonly string? _guidSeed;

	/// <summary>
	/// Timer task ids whose <see cref="CreateTimerAction"/> was withdrawn from <see cref="_pendingActions"/>
	/// because <see cref="CreateTimer{T}"/>'s <c>cancellationToken</c> fired before this turn's action ever reached
	/// a checkpoint.
	/// </summary>
	/// <remarks>
	/// Exists purely for legacy-history compatibility: before this withdrawal existed, a same-turn-canceled timer
	/// was still recorded, so an instance whose history predates this fix can carry a genuine
	/// <see cref="TimerCreatedRecord"/> at an id this replay no longer schedules. <see cref="HandleTimerCreatedEvent"/>
	/// checks this set before treating that absence as non-determinism. A timer withdrawn here never became a real
	/// durable timer or history row on this replay, so nothing needs undoing on the store side — see
	/// <see cref="CreateTimer{T}"/>'s own remarks for why the withdrawal itself is safe.
	/// </remarks>
	private readonly HashSet<int> _cancelledUnrecordedTimerIds = [];

	/// <summary>Events raised for a name with no outstanding <see cref="ReceiveEvent{T}"/> waiter, in arrival order, per name.</summary>
	private readonly Dictionary<string, Queue<EventRaisedRecord>> _eventBuffers = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// Version keys already pinned this execution: seeded from <see cref="WorkflowReplayExecutor"/>'s pre-scan of
	/// the replay state for a matching <see cref="VersionRecordedRecord"/>, then grown in place by
	/// <see cref="GetVersion"/> on a genuine first evaluation. Ordinal, matching every other string-keyed lookup
	/// in this class — a version key is caller-chosen, not user-displayed text.
	/// </summary>
	private readonly Dictionary<string, string> _pinnedVersions;

	/// <summary>
	/// Keys in <see cref="_pinnedVersions"/> whose pinning call took a task id that the first <see cref="GetVersion"/>
	/// call of this replay has not taken again yet.
	/// </summary>
	private readonly HashSet<string> _versionKeysOwedTaskId;

	/// <summary>Timer task ids history records exactly once, so one of them without the deadline flag may still be a deadline.</summary>
	private readonly HashSet<int> _timerIdsRecordedOnce;

	/// <summary>Outstanding <see cref="ReceiveEvent{T}"/> calls with no buffered event yet to consume, in registration order, per name.</summary>
	private readonly Dictionary<string, Queue<EventWaiter>> _eventWaiters = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>The retry loop behind each retry delay, by the delay's task id.</summary>
	private readonly Dictionary<int, RetryScope> _retryDelays = [];

	/// <summary>The retry loop behind each step scheduled inside one, by the step's task id.</summary>
	private readonly Dictionary<int, RetryScope> _retriedSteps = [];

	/// <summary>The retry loops history records a numbered delay of.</summary>
	private readonly HashSet<RetryScope> _recordedRetries = [];

	/// <summary>The global step results history holds, by the task id of the call.</summary>
	private readonly IReadOnlyDictionary<int, GlobalStepResult> _globalResults;

	/// <summary>The task ids history records a task under, where no global step result can be computed.</summary>
	private readonly HashSet<int> _recordedTaskIds;

	/// <summary>The global step results this turn computed, in the order of the calls.</summary>
	private readonly List<GlobalStepResult> _newGlobalResults = [];

	/// <summary>The first disagreement with history over a global step, waiting to fail the turn.</summary>
	private NonDeterministicWorkflowException? _globalStepMismatch;

	/// <summary>How many times <see cref="NewGuid"/> has been called during this execution.</summary>
	private int _guidCount;
	private SortedDictionary<int, WorkflowAction>? _suspendedActions;
	private CompleteWorkflowAction? _pendingContinueAsNew;
	private bool _executionCompletedOrTerminated;
	private bool _isReplaying;
	private DateTime _currentUtcDateTime;
	private int _nextTaskId;

	/// <summary>
	/// The task id of the current execution deadline's <see cref="CreateTimerAction"/>/<see cref="TimerCreatedRecord"/>,
	/// or <see langword="null"/> if none is set. Rebuilt from scratch on every fresh replay by
	/// <see cref="HandleTimerCreatedEvent"/> as it walks <c>PastEvents</c> — this field carries no state across
	/// <see cref="ReplayWorkflowRunContext"/> instances by itself. <see cref="SetDeadline"/> overwrites it, so
	/// calling it a second time simply retargets which fired timer, if any, ends the execution; a superseded
	/// timer that still fires later finds no match here and is a no-op.
	/// </summary>
	private int? _deadlineTimerId;

	private string? _fairnessKey;

	/// <summary>Initializes a new instance of the <see cref="ReplayWorkflowRunContext"/> class.</summary>
	/// <param name="instance">The identity of the workflow instance and execution this context runs as.</param>
	/// <param name="payloadSerializer">The serializer used for step/sub-workflow/event payloads.</param>
	/// <param name="pinnedVersions">
	/// Version keys already pinned before this execution's body ever runs, from <see cref="WorkflowReplayExecutor"/>'s
	/// pre-scan of the replay state for a <see cref="VersionRecordedRecord"/>. Defaults to none pinned.
	/// </param>
	/// <param name="versionKeysOwedTaskId">
	/// The keys among <paramref name="pinnedVersions"/> whose pinning call took a task id, so that the first
	/// <see cref="GetVersion"/> call for each takes one again. Defaults to none.
	/// </param>
	/// <param name="timerIdsRecordedOnce">
	/// The task ids history records exactly one timer under, from <see cref="WorkflowReplayExecutor"/>'s pre-scan. Only
	/// such a record may stand for a deadline without carrying the flag; see <see cref="HandleTimerCreatedEvent"/>.
	/// Defaults to none.
	/// </param>
	/// <param name="guidSeed">The execution id <see cref="NewGuid"/> derives its values from. Defaults to this execution's own.</param>
	/// <param name="globalResults">The global step results history holds, by task id. Defaults to none.</param>
	/// <param name="recordedTaskIds">The task ids history records a task under. Defaults to none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="instance"/> or <paramref name="payloadSerializer"/> is <see langword="null"/>.</exception>
	internal ReplayWorkflowRunContext(WorkflowInstanceId instance, IPayloadSerializer payloadSerializer, IReadOnlyDictionary<string, string>? pinnedVersions = null, IEnumerable<string>? versionKeysOwedTaskId = null, IEnumerable<int>? timerIdsRecordedOnce = null, string? guidSeed = null, IReadOnlyDictionary<int, GlobalStepResult>? globalResults = null, IEnumerable<int>? recordedTaskIds = null)
	{
		ArgumentNullException.ThrowIfNull(instance);
		ArgumentNullException.ThrowIfNull(payloadSerializer);

		Instance = instance;
		this._payloadSerializer = payloadSerializer;
		this._pinnedVersions = pinnedVersions is null ? [] : new Dictionary<string, string>(pinnedVersions, StringComparer.Ordinal);
		this._versionKeysOwedTaskId = new HashSet<string>(versionKeysOwedTaskId ?? [], StringComparer.Ordinal);
		this._timerIdsRecordedOnce = [.. timerIdsRecordedOnce ?? []];
		this._guidSeed = guidSeed;
		this._globalResults = globalResults ?? new Dictionary<int, GlobalStepResult>();
		this._recordedTaskIds = [.. recordedTaskIds ?? []];
	}

	/// <summary>
	/// Gets the retry loop the calling code runs in, or <see langword="null"/> outside one. The retry loop sets it, every
	/// step scheduled under it records its attempt number, and its delay timers record the attempt they follow.
	/// </summary>
	/// <remarks>
	/// Async-local rather than a parameter or a field, because the retried call is arbitrary workflow code: it may
	/// schedule after an await, or schedule several steps. The value follows that code and nothing else, the innermost
	/// of nested retries wins, and every replay rebuilds it from the retry loop's own counter.
	/// </remarks>
	internal static AsyncLocal<RetryScope?> Retry { get; } = new();

	/// <inheritdoc/>
	public override WorkflowInstanceId Instance { get; }

	/// <inheritdoc/>
	public override IPayloadSerializer PayloadSerializer => _payloadSerializer;

	/// <inheritdoc/>
	public override bool IsReplaying => _isReplaying;

	/// <inheritdoc/>
	public override string? FairnessKey => _fairnessKey;

	/// <summary>Sets the key that the start record of this execution holds, before the body runs.</summary>
	/// <param name="fairnessKey">The key, or <see langword="null"/> for none.</param>
	internal void SetFairnessKey(string? fairnessKey) => _fairnessKey = fairnessKey;

	/// <inheritdoc/>
	public override DateTime CurrentUtcDateTime => _currentUtcDateTime;

	/// <summary>Gets whether any task scheduled by this context, or any approval it asked for, is still awaiting the history event that answers it.</summary>
	internal bool HasOpenTasks => _openTasks.Count > 0 || _openApprovals.Count > 0;

	/// <summary>Gets whether this workflow instance's execution is currently suspended.</summary>
	internal bool IsSuspended => _suspendedActions is not null;

	/// <summary>Gets the names of the events a <see cref="ReceiveEvent{T}"/> call is still waiting for, once each, in name order.</summary>
	/// <remarks>
	/// Read only: it records nothing and takes no task id, so reading it leaves replay unchanged. A name is listed while
	/// any receive of it has been neither answered, timed out, canceled nor abandoned.
	/// </remarks>
	internal IReadOnlyList<string> PendingEventNames
		=>
		[
			.. _eventWaiters
				.Where(static pair => pair.Value.Any(static waiter => !waiter.IsAbandoned))
				.Select(static pair => pair.Key)
				.Order(StringComparer.OrdinalIgnoreCase),
		];

	/// <summary>Gets the global step results this turn computed, late ones included.</summary>
	internal IReadOnlyList<GlobalStepResult> NewGlobalResults => _newGlobalResults;

	/// <summary>Gets the task id the next call that takes one is given.</summary>
	internal int NextTaskId => _nextTaskId;

	/// <summary>Gets the actions this turn has produced that have not (yet) been confirmed by a matching historical event.</summary>
	/// <remarks>Ordered by <see cref="WorkflowAction.Id"/> — the actions genuinely new to this turn, since any action already reflected by history was removed by the corresponding <c>Handle*Event</c> validation method.</remarks>
	internal IReadOnlyList<WorkflowAction> PendingActions => [.. _pendingActions.Values];

	private string ResolveSubWorkflowInstanceId(string? instanceId, int taskId)
	{
		if (!string.IsNullOrWhiteSpace(instanceId))
		{
			return instanceId;
		}

		if (string.IsNullOrEmpty(Instance.ExecutionId))
		{
			throw new InvalidOperationException(
				"Cannot auto-generate a sub-workflow instance ID: the current execution has no ExecutionId. Supply an explicit instanceId instead.");
		}

		return $"{Instance.ExecutionId}:{taskId}";
	}

	private TResult DeserializeResult<TResult>(string? serialized)
		=> serialized is null ? default! : (TResult)_payloadSerializer.Deserialize(serialized, typeof(TResult))!;

	private WorkflowAction RequirePendingAction(int taskId, string kind, string descriptor)
		=> _pendingActions.TryGetValue(taskId, out WorkflowAction? action)
			? action
			: throw new NonDeterministicWorkflowException(
				$"A previous execution scheduled {kind} {descriptor} at sequence {taskId}, but the current replay hasn't (yet?) scheduled anything at this sequence. Was the workflow code changed after this instance had already started running?");

	private static NonDeterministicWorkflowException NonDeterministic(int taskId, string kind, string descriptor, WorkflowAction actual)
		=> new($"A previous execution scheduled {kind} {descriptor} at sequence {taskId}, but the current replay instead produced a {actual.GetType().Name} action at this sequence. Was the workflow code changed after this instance had already started running?");

	/// <summary>Delivers a raised event to the oldest outstanding <see cref="ReceiveEvent{T}"/> waiter for its name, or buffers it if none is waiting.</summary>
	private void DispatchToReceivers(EventRaisedRecord eventRaised)
	{
		if (TryDequeueWaiter(eventRaised.Name, out EventWaiter? waiter))
		{
			waiter.TimerCancel?.Cancel();
			waiter.Tcs.TrySetResult(eventRaised);
			return;
		}

		if (!_eventBuffers.TryGetValue(eventRaised.Name, out Queue<EventRaisedRecord>? buffer))
		{
			buffer = new Queue<EventRaisedRecord>();
			_eventBuffers[eventRaised.Name] = buffer;
		}

		buffer.Enqueue(eventRaised);
	}

	private bool TryDequeueBufferedEvent(string name, [NotNullWhen(true)] out EventRaisedRecord? eventRaised)
	{
		if (_eventBuffers.TryGetValue(name, out Queue<EventRaisedRecord>? buffer) && buffer.Count > 0)
		{
			eventRaised = buffer.Dequeue();
			return true;
		}

		eventRaised = null;
		return false;
	}

	private void RegisterWaiter(string name, EventWaiter waiter)
	{
		if (!_eventWaiters.TryGetValue(name, out Queue<EventWaiter>? queue))
		{
			queue = new Queue<EventWaiter>();
			_eventWaiters[name] = queue;
		}

		queue.Enqueue(waiter);
	}

	/// <summary>Finds the oldest non-abandoned waiter for a name, skipping (and thereby dropping) any already-abandoned ones ahead of it.</summary>
	private bool TryDequeueWaiter(string name, [NotNullWhen(true)] out EventWaiter? waiter)
	{
		if (_eventWaiters.TryGetValue(name, out Queue<EventWaiter>? queue))
		{
			while (queue.TryDequeue(out EventWaiter? candidate))
			{
				if (!candidate.IsAbandoned)
				{
					waiter = candidate;
					return true;
				}
			}
		}

		waiter = null;
		return false;
	}

	private sealed record OpenTask(string? Name, string? Version, TaskCompletionSource<string?> Result);

	/// <summary>An approval awaiting its decision.</summary>
	private sealed class OpenApproval
	{
		/// <summary>Gets the completion source the decision resolves, or a withdrawal cancels.</summary>
		public TaskCompletionSource<ApprovalResolvedRecord> Decision { get; } = new();

		/// <summary>Gets or sets the id history recorded for the request, or <see langword="null"/> while it is unrecorded.</summary>
		public string? ApprovalId { get; set; }
	}

	/// <summary>An outstanding <see cref="ReceiveEvent{T}"/> call with no buffered event yet to consume.</summary>
	private sealed class EventWaiter
	{
		/// <summary>Gets the completion source a matching event resolves, or an external cancellation/abandonment faults.</summary>
		public TaskCompletionSource<EventRaisedRecord> Tcs { get; } = new();

		/// <summary>Gets or sets the source that cancels this waiter's internal timeout timer, or <see langword="null"/> if it has none (an unbounded wait).</summary>
		public CancellationTokenSource? TimerCancel { get; set; }

		/// <summary>Gets or sets whether this waiter timed out, was canceled, or was abandoned — and so must never be handed a later event even if it is still sitting in its name's queue.</summary>
		public bool IsAbandoned { get; set; }
	}

	/// <summary>The critical section handed to a workflow, which releases every entity in it when disposed.</summary>
	/// <remarks>
	/// Disposal is idempotent, because <c>await using</c> plus an explicit release is a shape authors write and
	/// the second release would be a second action — a history divergence rather than a harmless repeat.
	/// </remarks>
	private sealed class EntityLockScope(ReplayWorkflowRunContext context, IReadOnlyList<string> instanceIds) : IAsyncDisposable
	{
		private bool _released;

		public ValueTask DisposeAsync()
		{
			if (!_released)
			{
				_released = true;
				context.ReleaseEntityLocks(instanceIds);
			}

			return ValueTask.CompletedTask;
		}
	}
}

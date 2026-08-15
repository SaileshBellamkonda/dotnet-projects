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
internal sealed class ReplayWorkflowRunContext : WorkflowRunContext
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

	/// <inheritdoc/>
	public override Task<TResult> ScheduleStep<TResult>(string name, string? version, params object?[] parameters)
		=> ScheduleStep<TResult>(name, version, _defaultStepScheduleOptions, parameters);

	/// <inheritdoc/>
	public override async Task<TResult> ScheduleStep<TResult>(string name, string? version, StepScheduleOptions options, params object?[] parameters)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(options);

		if (WorkflowGlobalSteps.IsReserved(name))
		{
			return await ScheduleGlobalStep<TResult>(name, options, parameters).ConfigureAwait(true);
		}

		if (!TryTakeTaskId($"step '{name}'", out int taskId))
		{
			return await Never<TResult>().ConfigureAwait(true);
		}

		string? serializedInput = _payloadSerializer.Serialize(parameters);
		RetryScope? retry = Retry.Value;
		_pendingActions[taskId] = new ScheduleStepAction { Id = taskId, Name = name, Version = version, Input = serializedInput, AttemptTimeout = options.AttemptTimeout, Attempt = retry?.Attempt };
		if (retry is not null)
		{
			_retriedSteps[taskId] = retry;
		}

		TaskCompletionSource<string?> tcs = new();
		_openTasks[taskId] = new OpenTask(name, version, tcs);

		if (options.AbandonToken is { CanBeCanceled: true } abandonToken)
		{
			abandonToken.Register(() =>
			{
				if (tcs.TrySetCanceled(abandonToken))
				{
					// Only the local wait ends here -- see StepScheduleOptions.AbandonToken's own remarks for why
					// the pending action is never withdrawn the way a same-turn timer cancellation withdraws its own.
					_openTasks.Remove(taskId);
				}
			});
		}

		string? result = await tcs.Task.ConfigureAwait(true);
		return DeserializeResult<TResult>(result);
	}

	/// <inheritdoc/>
	public override Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input)
		=> CreateSubWorkflow<TResult>(name, version, instanceId, input, new SubWorkflowOptions());

	/// <inheritdoc/>
	public override async Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input, SubWorkflowOptions options)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(options);

		// The id a caller chose is checked before a task id is taken, as the other guards are, so a refused call leaves
		// no trace and every replay of it throws the same exception.
		if (!string.IsNullOrWhiteSpace(instanceId))
		{
			InstanceIdRule.ThrowIfInvalid(instanceId, nameof(instanceId));
		}

		if (!TryTakeTaskId($"sub-workflow '{name}'", out int taskId))
		{
			return await Never<TResult>().ConfigureAwait(true);
		}

		string actualInstanceId = ResolveSubWorkflowInstanceId(instanceId, taskId);
		InstanceIdRule.ThrowIfInvalid(actualInstanceId, nameof(instanceId));
		string? serializedInput = _payloadSerializer.Serialize(input);
		_pendingActions[taskId] = new CreateSubWorkflowAction
		{
			Id = taskId,
			Name = name,
			Version = version,
			InstanceId = actualInstanceId,
			Input = serializedInput,
			IsHidden = options.IsHidden,
		};

		TaskCompletionSource<string?> tcs = new();
		_openTasks[taskId] = new OpenTask(name, version, tcs);

		string? result = await tcs.Task.ConfigureAwait(true);
		return DeserializeResult<TResult>(result);
	}

	/// <inheritdoc/>
	public override Task<T> CreateTimer<T>(DateTime fireAt, T state, CancellationToken cancellationToken = default)
		=> CreateTimerCore(fireAt, state, eventName: null, cancellationToken);

	/// <inheritdoc/>
	/// <remarks>
	/// See the base member's remarks for the overall design. A buffered event is consumed synchronously, with no
	/// action and no timer. Otherwise a waiter is registered and, for a finite <paramref name="timeout"/>, raced
	/// against an internal timer created via <see cref="CreateTimerCore{T}"/>.
	/// <para>
	/// <strong>Deliberately not a <see cref="Task.WhenAny(Task[])"/> race.</strong> Both sides instead resolve the
	/// SAME <see cref="EventWaiter.Tcs"/> directly — <see cref="ObserveTimerAsync"/> faults it if the timer wins,
	/// <see cref="DispatchToReceivers"/> resolves it (and cancels the timer) if the event wins. This is what
	/// preserves the single-threaded replay's synchronous-resumption guarantee: a plain <c>await</c> on one
	/// <see cref="TaskCompletionSource{TResult}"/>'s own task resumes inline on whichever call sets its result, the
	/// same as every other awaited task in this class, but <see cref="Task.WhenAny(Task[])"/>'s own internal
	/// combinator does not carry that guarantee through to its continuation.
	/// </para>
	/// </remarks>
	public override Task<T> ReceiveEvent<T>(string name, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		if (timeout is { } value && value < TimeSpan.Zero)
		{
			throw new ArgumentOutOfRangeException(nameof(timeout), value, "timeout must not be negative.");
		}

		if (TryDequeueBufferedEvent(name, out EventRaisedRecord? buffered))
		{
			return Task.FromResult(DeserializeResult<T>(buffered.Input));
		}

		return timeout == TimeSpan.Zero
			? Task.FromException<T>(new EventReceiveTimeoutException(name))
			: ReceiveEventAwaited<T>(name, timeout, cancellationToken);
	}

	[SuppressMessage("Reliability", "CA2025", Justification = "ObserveTimerAsync deliberately runs unawaited (see its own call site remarks) and disposes its own CancellationTokenSource once its task completes; nothing here uses timerCancel afterward.")]
	private async Task<T> ReceiveEventAwaited<T>(string name, TimeSpan? timeout, CancellationToken cancellationToken)
	{
		EventWaiter waiter = new();
		RegisterWaiter(name, waiter);

		using CancellationTokenRegistration registration = cancellationToken.CanBeCanceled
			? cancellationToken.Register(() =>
			{
				if (waiter.Tcs.TrySetCanceled(cancellationToken))
				{
					waiter.IsAbandoned = true;
					waiter.TimerCancel?.Cancel();
				}
			})
			: default;

		if (timeout is { } finiteTimeout)
		{
			CancellationTokenSource timerCancel = new();
			waiter.TimerCancel = timerCancel;

			// Not awaited here -- it resolves waiter.Tcs itself if the timer wins; see the class remarks above.
			_ = ObserveTimerAsync(waiter, name, _currentUtcDateTime + finiteTimeout, timerCancel);
		}

		EventRaisedRecord received = await waiter.Tcs.Task.ConfigureAwait(true);
		return DeserializeResult<T>(received.Input);
	}

	/// <summary>Faults <paramref name="waiter"/>'s completion source with <see cref="EventReceiveTimeoutException"/> if its internal timer fires before the event does; a no-op if the event wins and cancels <paramref name="timerCancel"/> first.</summary>
	private async Task ObserveTimerAsync(EventWaiter waiter, string name, DateTime fireAt, CancellationTokenSource timerCancel)
	{
		try
		{
			await CreateTimerCore(fireAt, true, name, timerCancel.Token).ConfigureAwait(true);
		}
		catch (OperationCanceledException)
		{
			return;
		}
		finally
		{
			timerCancel.Dispose();
		}

		waiter.IsAbandoned = true;
		waiter.Tcs.TrySetException(new EventReceiveTimeoutException(name));
	}

	/// <summary>Abandons every outstanding <see cref="ReceiveEvent{T}"/> waiter, canceling any internal timeout timer it created.</summary>
	/// <remarks>
	/// Called by <see cref="WorkflowReplayExecutor.Execute"/> once this execution's body has finished — nothing it
	/// does from here on could possibly still be awaiting one of these, so any still-outstanding waiter (the
	/// losing side of an author-level <see cref="Task.WhenAny(Task[])"/>, most commonly) is safe to clear.
	/// Without this, a losing receive's still-open timeout timer would keep <see cref="HasOpenTasks"/> true and
	/// block this execution from ever checkpointing as complete.
	/// </remarks>
	internal void AbandonOutstandingReceives()
	{
		foreach (Queue<EventWaiter> queue in _eventWaiters.Values)
		{
			foreach (EventWaiter waiter in queue)
			{
				// Already resolved (timed out, canceled, or abandoned by an earlier pass) -- its TimerCancel, if it
				// had one, is already disposed by ObserveTimerAsync's own finally, so calling Cancel() again here
				// would throw ObjectDisposedException instead of being the harmless no-op a plain re-abandon should be.
				if (waiter.IsAbandoned)
				{
					continue;
				}

				waiter.IsAbandoned = true;
				waiter.TimerCancel?.Cancel();
			}
		}
	}

	/// <summary>The shared implementation behind <see cref="CreateTimer{T}"/> and <see cref="ReceiveEvent{T}"/>'s internal timeout timer.</summary>
	/// <param name="fireAt">The UTC instant the timer should fire.</param>
	/// <param name="state">The value to return once the timer fires.</param>
	/// <param name="eventName">The receive event name this timer is racing, carried onto <see cref="CreateTimerAction.EventName"/> for replay's own determinism check, or <see langword="null"/> for a plain <see cref="CreateTimer{T}"/> call.</param>
	/// <param name="cancellationToken">A token that, when canceled, cancels the pending timer.</param>
	private async Task<T> CreateTimerCore<T>(DateTime fireAt, T state, string? eventName, CancellationToken cancellationToken)
	{
		if (!TryTakeTaskId("a timer", out int taskId))
		{
			await Never<string?>().ConfigureAwait(true);
		}

		RetryScope? current = Retry.Value;
		RetryScope? delaying = current is not null && current.IsDelaying ? current : null;
		_pendingActions[taskId] = new CreateTimerAction { Id = taskId, FireAt = fireAt, EventName = eventName, RetryAttempt = delaying?.Attempt };
		if (delaying is not null)
		{
			_retryDelays[taskId] = delaying;
		}

		TaskCompletionSource<string?> tcs = new();
		_openTasks[taskId] = new OpenTask(Name: null, Version: null, tcs);

		if (cancellationToken != CancellationToken.None)
		{
			cancellationToken.Register(() =>
			{
				if (tcs.TrySetCanceled(cancellationToken))
				{
					_openTasks.Remove(taskId);

					// Withdraw the action before it can ever be translated into a real durable timer or history
					// row -- a caller that never observed this timer (a losing WhenAny branch, say) should cost
					// the store nothing. Only possible while the action is still pending: once an earlier turn's
					// HandleTimerCreatedEvent has already confirmed and removed it, the timer is checkpointed and
					// immutable, and a later-turn cancellation here is a no-op by design.
					if (_pendingActions.TryGetValue(taskId, out WorkflowAction? pendingAction) && pendingAction is CreateTimerAction)
					{
						_pendingActions.Remove(taskId);
						_cancelledUnrecordedTimerIds.Add(taskId);
					}
				}
			});
		}

		await tcs.Task.ConfigureAwait(true);
		return state;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Parked like a timer, and counted by <see cref="HasOpenTasks"/> like one, so it holds completion the same way.
	/// Unlike a timer, cancelling it after it has been recorded is not a no-op: the store has it open, so
	/// <see cref="CancelApproval"/> records the withdrawal. The expiry is not computed here — the dispatcher takes it
	/// from the turn that first records the request, which is not the turn replay is passing through when a request set
	/// aside by a suspension is finally emitted.
	/// </remarks>
	public override async Task<ApprovalResult> RequestApproval(string groupName, string description, TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(groupName);
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);

		if (!TryTakeTaskId($"an approval from group '{groupName}'", out int taskId))
		{
			return await Never<ApprovalResult>().ConfigureAwait(true);
		}

		_pendingActions[taskId] = new RequestApprovalAction { Id = taskId, GroupName = groupName, Description = description, Timeout = timeout };

		OpenApproval approval = new();
		_openApprovals[taskId] = approval;

		using CancellationTokenRegistration registration = cancellationToken.CanBeCanceled
			? cancellationToken.Register(() => CancelApproval(taskId, cancellationToken))
			: default;

		ApprovalResolvedRecord resolved = await approval.Decision.Task.ConfigureAwait(true);
		return new ApprovalResult(resolved.Decision, resolved.Reason);
	}

	/// <inheritdoc/>
	public override async Task<TResult> CallEntity<TResult>(string instanceId, string operationName, object? input)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		InstanceIdRule.ThrowIfInvalid(instanceId, nameof(instanceId));
		ArgumentException.ThrowIfNullOrWhiteSpace(operationName);

		string? result = await ScheduleEntityCall(instanceId, operationName, () => _payloadSerializer.Serialize(input)).ConfigureAwait(true);
		return DeserializeResult<TResult>(result);
	}

	/// <inheritdoc/>
	internal override Task<string?> CallEntitySerialized(string instanceId, string operationName, string? input)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		InstanceIdRule.ThrowIfInvalid(instanceId, nameof(instanceId));
		ArgumentException.ThrowIfNullOrWhiteSpace(operationName);

		return ScheduleEntityCall(instanceId, operationName, () => input);
	}

	/// <summary>Records an entity call as the next task and parks on its reply.</summary>
	/// <remarks>The input is read after the task id is taken, so a serializer that throws still uses up the id, which replay relies on.</remarks>
	private Task<string?> ScheduleEntityCall(string instanceId, string operationName, Func<string?> readInput)
	{
		if (!TryTakeTaskId($"a call of '{operationName}' on entity '{instanceId}'", out int taskId))
		{
			return Never<string?>();
		}

		_pendingActions[taskId] = new CallEntityAction
		{
			Id = taskId,
			InstanceId = instanceId,
			OperationName = operationName,
			Input = readInput(),
		};

		// Parked exactly as a step is. The entity id and operation ride in OpenTask's Name/Version slots purely
		// so the failure exception can name them without a second dictionary.
		TaskCompletionSource<string?> tcs = new();
		_openTasks[taskId] = new OpenTask(instanceId, operationName, tcs);

		return tcs.Task;
	}

	/// <inheritdoc/>
	public override async Task<IAsyncDisposable> LockEntities(IReadOnlyList<string> instanceIds)
	{
		ArgumentNullException.ThrowIfNull(instanceIds);

		// Sorted and de-duplicated HERE, once, and forwarded in that order from entity to entity. Every caller
		// therefore acquires an overlapping set in the same order, which is the whole deadlock-freedom argument;
		// leaving the caller's order intact would let two workflows each hold what the other needs next.
		List<string> sorted = [.. instanceIds.Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal)];
		if (sorted.Count == 0)
		{
			throw new ArgumentException("At least one entity must be locked.", nameof(instanceIds));
		}

		foreach (string instanceId in sorted)
		{
			InstanceIdRule.ThrowIfInvalid(instanceId, nameof(instanceIds));

			// The blank NAME is checked separately, because EntityInstanceId deliberately admits "@@key" as
			// well-formed. Nothing can ever be registered under an empty name, so a lock on one would be parked
			// by the dispatcher and the caller would wait for a grant that cannot come.
			if (!EntityInstanceId.TryParse(instanceId, out string? entityName, out _) || string.IsNullOrWhiteSpace(entityName))
			{
				throw new ArgumentException($"'{instanceId}' is not an entity instance id; expected '@name@key'.", nameof(instanceIds));
			}
		}

		if (!TryTakeTaskId("an entity lock", out int taskId))
		{
			return await Never<IAsyncDisposable>().ConfigureAwait(true);
		}

		_pendingActions[taskId] = new LockEntitiesAction { Id = taskId, InstanceIds = sorted };

		TaskCompletionSource<string?> tcs = new();
		_openTasks[taskId] = new OpenTask(string.Join(',', sorted), null, tcs);

		await tcs.Task.ConfigureAwait(true);
		return new EntityLockScope(this, sorted);
	}

	/// <inheritdoc/>
	public override void SendEvent(string instanceId, string eventName, object? eventData, DateTime? deliverAt = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		InstanceIdRule.ThrowIfInvalid(instanceId, nameof(instanceId));
		ArgumentException.ThrowIfNullOrWhiteSpace(eventName);

		if (!TryTakeTaskId($"event '{eventName}'", out int taskId))
		{
			return;
		}

		string? serializedEventData = _payloadSerializer.Serialize(eventData);
		_pendingActions[taskId] = new SendEventAction { Id = taskId, InstanceId = instanceId, EventName = eventName, EventData = serializedEventData, DeliverAt = deliverAt };
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Returns synchronously and records at most one <see cref="RecordVersionAction"/> per key: a key already in
	/// <see cref="_pinnedVersions"/> — either from <see cref="WorkflowReplayExecutor"/>'s pre-scan of persisted
	/// history and carried-over records, or from an earlier call this same turn — returns its pinned value
	/// immediately, ignoring <paramref name="currentVersion"/> entirely. Only a genuine first evaluation pins one,
	/// fire-and-forget like <see cref="SendEvent"/> — no <see cref="OpenTask"/>, since there is nothing to await.
	/// <para>
	/// That first evaluation takes a task id, so the first call for the key in a later replay takes one too, although
	/// it records nothing; otherwise everything scheduled after the call would be one id lower than history has it.
	/// A repeat call takes none.
	/// </para>
	/// </remarks>
	public override string GetVersion(string versionKey, string currentVersion)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(versionKey);
		ArgumentException.ThrowIfNullOrWhiteSpace(currentVersion);

		if (_pinnedVersions.TryGetValue(versionKey, out string? pinned))
		{
			if (_versionKeysOwedTaskId.Remove(versionKey))
			{
				_ = TryTakeTaskId($"version '{versionKey}'", out _);
			}

			return pinned;
		}

		_pinnedVersions[versionKey] = currentVersion;
		if (TryTakeTaskId($"version '{versionKey}'", out int taskId))
		{
			_pendingActions[taskId] = new RecordVersionAction { Id = taskId, VersionKey = versionKey, Value = currentVersion };
		}

		return currentVersion;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Fire-and-forget like <see cref="SendEvent"/> — no <see cref="OpenTask"/>, since there is nothing to await; the
	/// deadline fires independently of whatever the body is doing, or blocked on, when it does. Calling this a
	/// second time simply overwrites <see cref="_deadlineTimerId"/>: the superseded timer, if it still fires later,
	/// is checkpointed into history like any other timer but finds no match in <see cref="HandleTimerFiredEvent"/>
	/// and is a no-op.
	/// </remarks>
	public override void SetDeadline(DateTime deadline)
	{
		if (!TryTakeTaskId("the execution deadline", out int taskId))
		{
			return;
		}

		_pendingActions[taskId] = new CreateTimerAction { Id = taskId, FireAt = deadline, IsExecutionDeadline = true };
		_deadlineTimerId = taskId;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <paramref name="carryUnreceivedEvents"/> only drains what is currently buffered — an event that arrives
	/// after this call, in the same turn, follows the existing carryover path in
	/// <see cref="HandleEventRaisedEvent"/> regardless of this flag; a <see cref="ReceiveEvent{T}"/> call still
	/// waiting on a name is unaffected either way, since it holds no buffered event to drain.
	/// </remarks>
	public override void ContinueAsNew(object? input, string? newVersion = null, bool carryUnreceivedEvents = false, bool carryVersions = false)
	{
		string? serializedInput = _payloadSerializer.Serialize(input);
		CompleteWorkflowAction action = new()
		{
			Id = 0,
			Status = WorkflowStatus.ContinuedAsNew,
			Result = serializedInput,
			NewVersion = newVersion,
		};

		if (carryUnreceivedEvents)
		{
			foreach (Queue<EventRaisedRecord> buffer in _eventBuffers.Values)
			{
				while (buffer.TryDequeue(out EventRaisedRecord? eventRaised))
				{
					action.CarryoverEvents.Add(eventRaised);
				}
			}
		}

		if (carryVersions)
		{
			foreach ((string versionKey, string value) in _pinnedVersions)
			{
				action.CarryoverEvents.Add(new VersionRecordedRecord { EventId = -1, VersionKey = versionKey, Value = value });
			}
		}

		_pendingContinueAsNew = action;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Derived from the execution id plus a counter incremented on each call, so the Nth call of a given execution
	/// always yields the same GUID. The counter is what makes successive calls differ; the execution id is what
	/// keeps two executions — including two generations of the same instance — from colliding. A rewound execution, and
	/// one that runs another again from one of its tasks, derives from the original's id instead
	/// (<see cref="ExecutionStartedRecord.GuidSeed"/>), so that replaying the kept history yields the values it recorded.
	/// <para>
	/// Not thread-safe, and deliberately so: workflow code runs on a single-threaded scheduler, and a GUID whose
	/// value depended on thread interleaving would not be deterministic in the first place.
	/// </para>
	/// </remarks>
	public override Guid NewGuid() => NameBasedGuid.Create(_guidNamespace, $"{_guidSeed ?? Instance.ExecutionId}/{++_guidCount}");

	/// <summary>Sets whether the workflow is currently replaying previously-persisted history.</summary>
	/// <param name="value">The new value of <see cref="IsReplaying"/>.</param>
	internal void SetIsReplaying(bool value) => _isReplaying = value;

	/// <summary>Sets the current UTC time, sourced from the most recent <see cref="TurnStartedRecord"/>.</summary>
	/// <param name="value">The new value of <see cref="CurrentUtcDateTime"/>.</param>
	internal void SetCurrentUtcDateTime(DateTime value) => _currentUtcDateTime = value;

	/// <summary>Records that the workflow's execution was terminated by an explicit termination request.</summary>
	/// <param name="terminated">The termination event.</param>
	internal void HandleExecutionTerminatedEvent(ExecutionTerminatedRecord terminated)
		=> CompleteWorkflow(terminated.Input, WorkflowStatus.Terminated);

	/// <summary>Records that the workflow body completed successfully.</summary>
	/// <param name="result">The workflow's serialized output.</param>
	internal void CompleteWorkflow(string? result) => CompleteWorkflow(result, WorkflowStatus.Completed);

	/// <summary>Records that the workflow's execution ended in failure, reusing structured failure detail already carried by <paramref name="failure"/> where available.</summary>
	/// <param name="failure">The exception that ended the workflow's execution.</param>
	/// <exception cref="ArgumentNullException"><paramref name="failure"/> is <see langword="null"/>.</exception>
	internal void FailWorkflow(Exception failure)
	{
		ArgumentNullException.ThrowIfNull(failure);

		FailureDetails failureDetails = failure switch
		{
			StepFailedException stepFailed => stepFailed.FailureDetails ?? FailureDetails.FromException(failure),
			SubWorkflowFailedException subWorkflowFailed => subWorkflowFailed.FailureDetails ?? FailureDetails.FromException(failure),
			_ => FailureDetails.FromException(failure),
		};

		CompleteWorkflow(failure.Message, WorkflowStatus.Failed, failureDetails);
	}

	/// <summary>Records that a step task was confirmed scheduled, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="scheduled">The confirming history event.</param>
	/// <exception cref="NonDeterministicWorkflowException">No matching pending <see cref="ScheduleStepAction"/> exists, or it does not match <paramref name="scheduled"/>.</exception>
	internal void HandleStepScheduledEvent(StepScheduledRecord scheduled)
	{
		int taskId = scheduled.EventId;
		WorkflowAction action = RequirePendingAction(taskId, "a step task", $"named '{scheduled.Name}' (version '{scheduled.Version}')");
		if (action is not ScheduleStepAction currentAction)
		{
			throw NonDeterministic(taskId, "a step task", $"named '{scheduled.Name}'", action);
		}

		if (!string.Equals(scheduled.Name, currentAction.Name, StringComparison.OrdinalIgnoreCase))
		{
			throw new NonDeterministicWorkflowException(
				$"A previous execution scheduled a step task named '{scheduled.Name}' at sequence {taskId}, but the current replay scheduled '{currentAction.Name}' at this sequence instead. Was the workflow code changed after this instance had already started running?");
		}

		_pendingActions.Remove(taskId);
	}

	/// <summary>Records that a durable timer was confirmed created, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="timerCreated">The confirming history event.</param>
	/// <remarks>
	/// A confirmed deadline also refreshes <see cref="_deadlineTimerId"/>
	/// to this record's id — the mechanism that rebuilds "the latest active deadline across every prior turn" on
	/// each fresh replay, since <see cref="_deadlineTimerId"/> otherwise starts <see langword="null"/> every turn.
	/// A later deadline record in <c>PastEvents</c> — a genuine re-<see cref="SetDeadline"/> call in some earlier
	/// generation of this same turn sequence — is processed after this one and correctly wins.
	/// <para>
	/// Histories persisted before the dispatcher copied the flag record a deadline as a plain timer. Such a record
	/// confirms a pending deadline when it carries the same instant and is the only timer history has under its id.
	/// A second record under the id means a replay already rejected the first and failed the execution, recording the
	/// deadline again along with whatever else it had not confirmed: that history stays rejected, since accepting the
	/// first record would only move the mismatch further on, after the body had asked for more work.
	/// </para>
	/// </remarks>
	/// <exception cref="NonDeterministicWorkflowException">
	/// No matching pending <see cref="CreateTimerAction"/> exists and <paramref name="timerCreated"/>'s id is not a
	/// known legacy same-turn cancellation (see <see cref="_cancelledUnrecordedTimerIds"/>), or the matching
	/// action's <see cref="CreateTimerAction.EventName"/> or <see cref="CreateTimerAction.IsExecutionDeadline"/>
	/// does not match <paramref name="timerCreated"/>'s.
	/// </exception>
	internal void HandleTimerCreatedEvent(TimerCreatedRecord timerCreated)
	{
		int taskId = timerCreated.EventId;

		// A pre-fix instance can carry a genuine TimerCreatedRecord at an id this replay withdrew before ever
		// reaching this event -- see _cancelledUnrecordedTimerIds' own remarks. Expected, not a divergence.
		if (_cancelledUnrecordedTimerIds.Remove(taskId))
		{
			return;
		}

		WorkflowAction action = RequirePendingAction(taskId, "a timer task", "scheduled");
		if (action is not CreateTimerAction currentAction)
		{
			throw NonDeterministic(taskId, "a timer task", "scheduled", action);
		}

		// Catches, for example, code changed from ReceiveEvent("A", timeout) to ReceiveEvent("B", timeout) at the
		// same call site: the replayed timer would otherwise be silently misattributed to the wrong receive.
		if (!string.Equals(timerCreated.EventName, currentAction.EventName, StringComparison.OrdinalIgnoreCase))
		{
			throw new NonDeterministicWorkflowException(
				$"A previous execution scheduled a timer task at sequence {taskId} for receive event '{timerCreated.EventName}', but the current replay scheduled one for '{currentAction.EventName}' at this sequence instead. Was the workflow code changed after this instance had already started running?");
		}

		if (timerCreated.IsExecutionDeadline != currentAction.IsExecutionDeadline && !IsUnflaggedDeadline(timerCreated, currentAction))
		{
			throw new NonDeterministicWorkflowException(
				$"A previous execution scheduled a timer task at sequence {taskId} with IsExecutionDeadline={timerCreated.IsExecutionDeadline}, but the current replay scheduled one with IsExecutionDeadline={currentAction.IsExecutionDeadline} at this sequence instead. Was the workflow code changed after this instance had already started running?");
		}

		if (currentAction.IsExecutionDeadline)
		{
			_deadlineTimerId = taskId;
		}

		if (timerCreated.RetryAttempt is not null && _retryDelays.TryGetValue(taskId, out RetryScope? retry))
		{
			_recordedRetries.Add(retry);
		}

		_pendingActions.Remove(taskId);
	}

	/// <summary>Fails the turn if a call disagreed with history over a global step.</summary>
	/// <exception cref="NonDeterministicWorkflowException">A call recorded such a disagreement.</exception>
	/// <remarks>
	/// The disagreement is only recorded where it is found, and thrown from here, outside the workflow's own code, so
	/// that nothing the workflow catches can hide it. Work history already records under a task id is not asked for a
	/// second time by the turn that fails the run: replay stops before it reaches the record that would confirm it.
	/// </remarks>
	internal void ThrowIfGlobalStepMismatch()
	{
		if (_globalStepMismatch is not { } mismatch)
		{
			return;
		}

		foreach (int taskId in _recordedTaskIds)
		{
			_pendingActions.Remove(taskId);
		}

		throw mismatch;
	}

	/// <summary>A task nothing completes, which parks the code awaiting it until the turn fails.</summary>
	private static Task<T> Never<T>() => new TaskCompletionSource<T>().Task;

	/// <summary>Takes the next task id for a call that is not a global step.</summary>
	/// <param name="request">What the call asks for, named in the failure.</param>
	/// <param name="taskId">The task id taken.</param>
	/// <returns><see langword="false"/> when a global step result holds the id, so the call must ask for nothing.</returns>
	private bool TryTakeTaskId(string request, out int taskId)
	{
		taskId = _nextTaskId++;
		if (!_globalResults.TryGetValue(taskId, out GlobalStepResult? held))
		{
			return true;
		}

		RecordGlobalStepMismatch(
			$"A previous execution gave task id {taskId} to global step '{held.Step}' (call '{held.Name}'), but the current replay used that task id for {request}.");
		return false;
	}

	private void RecordGlobalStepMismatch(string message)
		=> _globalStepMismatch ??= new NonDeterministicWorkflowException($"{message} Was the workflow code changed after this instance had already started running?");

	/// <summary>Answers a call of a global step, from history or by computing the result.</summary>
	/// <remarks>
	/// A call that throws takes no task id, and every replay of it throws again: cancellation, the name and the input are
	/// checked first. Whether the workflow is replaying plays no part: the call computes wherever history holds neither a
	/// result nor a task under its id.
	/// </remarks>
	private Task<TResult> ScheduleGlobalStep<TResult>(string step, StepScheduleOptions options, object?[] parameters)
	{
		options.AbandonToken?.ThrowIfCancellationRequested();

		if (!string.Equals(step, WorkflowGlobalSteps.HASH, StringComparison.Ordinal))
		{
			int unanswered = _nextTaskId++;
			RecordGlobalStepMismatch($"The workflow called global step '{step}' at task id {unanswered}, which this engine does not have.");
			return Never<TResult>();
		}

		if (parameters is not [string name, var input])
		{
			throw new ArgumentException($"Global step '{step}' takes the name of the call and its input.", nameof(parameters));
		}

		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(name.Length, WorkflowGlobalSteps.MAX_CALL_NAME_LENGTH, nameof(name));
		CanonicalJson.RequireWellFormed(name);

		if (!typeof(TResult).IsAssignableFrom(typeof(string)))
		{
			throw new ArgumentException($"Global step '{step}' returns a string, not a {typeof(TResult)}.", nameof(step));
		}

		string canonicalInput = CanonicalJson.Serialize(input);

		int taskId = _nextTaskId++;
		string call = $"global step '{step}' (call '{name}') at task id {taskId}";
		if (_globalResults.TryGetValue(taskId, out GlobalStepResult? held))
		{
			if (string.Equals(held.Step, step, StringComparison.Ordinal) && string.Equals(held.Name, name, StringComparison.Ordinal))
			{
				return Task.FromResult((TResult)(object)held.Result);
			}

			RecordGlobalStepMismatch($"The current replay called {call}, where a previous execution called global step '{held.Step}' (call '{held.Name}').");
		}
		else if (_recordedTaskIds.Contains(taskId))
		{
			RecordGlobalStepMismatch($"The current replay called {call}, but history records another task under that task id.");
		}
		else if (_newGlobalResults.Count >= WorkflowGlobalSteps.MAX_RESULTS_PER_TURN)
		{
			RecordGlobalStepMismatch($"The current turn called {call}, after computing the {WorkflowGlobalSteps.MAX_RESULTS_PER_TURN} global step results one turn may compute.");
		}
		else
		{
			string result = WorkflowGlobalSteps.ComputeHash(Instance, taskId, _currentUtcDateTime, name, canonicalInput);
			_newGlobalResults.Add(new GlobalStepResult { TaskId = taskId, Step = step, Name = name, Result = result });
			return Task.FromResult((TResult)(object)result);
		}

		return Never<TResult>();
	}

	/// <summary>Gives every retry loop history records a numbered delay of its whole budget again, as of the current turn.</summary>
	/// <remarks>
	/// Called when replay reaches the record of an operator cutting history, by a rewind or a run again from a task.
	/// Everything recorded after it was decided
	/// with the budgets started again, so every later replay decides the same way. A loop whose delays history records
	/// without an attempt number keeps the budget it had, as it did when its history was written.
	/// </remarks>
	internal void RestartRetryBudgets()
	{
		foreach (RetryScope retry in _recordedRetries)
		{
			retry.Restart(_currentUtcDateTime);
		}

		// A step such a loop has already asked for, and that is about to be recorded, is its first attempt now.
		foreach ((int taskId, RetryScope retry) in _retriedSteps)
		{
			if (_recordedRetries.Contains(retry) && _pendingActions.TryGetValue(taskId, out WorkflowAction? action) && action is ScheduleStepAction step)
			{
				step.Attempt = 1;
			}
		}
	}

	/// <summary>Determines whether a timer record without the deadline flag is the pending deadline, persisted before the flag was copied onto it.</summary>
	private bool IsUnflaggedDeadline(TimerCreatedRecord recorded, CreateTimerAction pending)
	{
		// A record is read back as UTC; the action holds whatever the caller passed.
		DateTime deadline = pending.FireAt.Kind == DateTimeKind.Local ? pending.FireAt.ToUniversalTime() : pending.FireAt;

		return pending.IsExecutionDeadline
			&& !recorded.IsExecutionDeadline
			&& recorded.FireAt == deadline
			&& _timerIdsRecordedOnce.Contains(recorded.EventId);
	}

	/// <summary>Records that an approval was confirmed requested, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="requested">The confirming history event.</param>
	/// <remarks>This is where an awaited approval learns its id, which a decision has to name and a withdrawal has to quote.</remarks>
	/// <exception cref="NonDeterministicWorkflowException">No matching pending <see cref="RequestApprovalAction"/> exists, or it asks a different group.</exception>
	internal void HandleApprovalRequestedEvent(ApprovalRequestedRecord requested)
	{
		int taskId = requested.EventId;
		WorkflowAction action = RequirePendingAction(taskId, "an approval", $"from group '{requested.GroupName}'");
		if (action is not RequestApprovalAction currentAction)
		{
			throw NonDeterministic(taskId, "an approval", $"from group '{requested.GroupName}'", action);
		}

		if (!string.Equals(requested.GroupName, currentAction.GroupName, StringComparison.OrdinalIgnoreCase))
		{
			throw new NonDeterministicWorkflowException(
				$"A previous execution asked group '{requested.GroupName}' for an approval at sequence {taskId}, but the current replay asked '{currentAction.GroupName}' at this sequence instead. Was the workflow code changed after this instance had already started running?");
		}

		_pendingActions.Remove(taskId);

		if (_openApprovals.TryGetValue(taskId, out OpenApproval? approval))
		{
			approval.ApprovalId = requested.ApprovalId;
		}
	}

	/// <summary>Resolves a decided approval's awaiter.</summary>
	/// <param name="resolved">The decision.</param>
	/// <remarks>
	/// Matched by task id and then by approval id, never by name. A rewind asks again under the same task id with a new
	/// approval id, so a decision on the superseded request must find no one waiting for it.
	/// </remarks>
	internal void HandleApprovalResolvedEvent(ApprovalResolvedRecord resolved)
	{
		if (_openApprovals.TryGetValue(resolved.TaskScheduledId, out OpenApproval? approval)
			&& string.Equals(approval.ApprovalId, resolved.ApprovalId, StringComparison.Ordinal))
		{
			_openApprovals.Remove(resolved.TaskScheduledId);
			approval.Decision.SetResult(resolved);
		}
	}

	/// <summary>Records that an approval's withdrawal was confirmed, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="canceled">The confirming history event.</param>
	/// <exception cref="NonDeterministicWorkflowException">No matching pending <see cref="CancelApprovalAction"/> exists, or it withdraws a different approval.</exception>
	internal void HandleApprovalCanceledEvent(ApprovalCanceledRecord canceled)
	{
		int taskId = canceled.EventId;
		string descriptor = $"of the approval requested at sequence {canceled.TaskScheduledId}";
		WorkflowAction action = RequirePendingAction(taskId, "a withdrawal", descriptor);
		if (action is not CancelApprovalAction currentAction || currentAction.ApprovalTaskId != canceled.TaskScheduledId)
		{
			throw NonDeterministic(taskId, "a withdrawal", descriptor, action);
		}

		_pendingActions.Remove(taskId);
	}

	/// <summary>Records that a sub-workflow instance was confirmed created, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="subCreated">The confirming history event.</param>
	/// <exception cref="NonDeterministicWorkflowException">No matching pending <see cref="CreateSubWorkflowAction"/> exists, or it does not match <paramref name="subCreated"/>.</exception>
	internal void HandleSubWorkflowCreatedEvent(SubWorkflowCreatedRecord subCreated)
	{
		int taskId = subCreated.EventId;
		WorkflowAction action = RequirePendingAction(taskId, "a sub-workflow task", $"named '{subCreated.Name}' (instance '{subCreated.InstanceId}')");
		if (action is not CreateSubWorkflowAction currentAction)
		{
			throw NonDeterministic(taskId, "a sub-workflow task", $"named '{subCreated.Name}'", action);
		}

		if (!string.Equals(subCreated.Name, currentAction.Name, StringComparison.OrdinalIgnoreCase))
		{
			throw new NonDeterministicWorkflowException(
				$"A previous execution created a sub-workflow named '{subCreated.Name}' at sequence {taskId}, but the current replay created '{currentAction.Name}' at this sequence instead. Was the workflow code changed after this instance had already started running?");
		}

		_pendingActions.Remove(taskId);
	}

	/// <summary>Records that an external event send was confirmed, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="eventSent">The confirming history event.</param>
	/// <exception cref="NonDeterministicWorkflowException">No matching pending <see cref="SendEventAction"/> exists, or it does not match <paramref name="eventSent"/>.</exception>
	internal void HandleEventSentEvent(EventSentRecord eventSent)
	{
		int taskId = eventSent.EventId;
		WorkflowAction action = RequirePendingAction(taskId, "a send-event task", $"named '{eventSent.Name}'");
		if (action is not SendEventAction currentAction)
		{
			throw NonDeterministic(taskId, "a send-event task", $"named '{eventSent.Name}'", action);
		}

		if (!string.Equals(eventSent.Name, currentAction.EventName, StringComparison.OrdinalIgnoreCase))
		{
			throw new NonDeterministicWorkflowException(
				$"A previous execution sent an event named '{eventSent.Name}' at sequence {taskId}, but the current replay sent '{currentAction.EventName}' at this sequence instead. Was the workflow code changed after this instance had already started running?");
		}

		_pendingActions.Remove(taskId);
	}

	/// <summary>Stops waiting for an approval whose token was canceled, and keeps it from being, or staying, open.</summary>
	/// <remarks>
	/// A request still pending was never recorded, so withdrawing the action means nothing is ever opened. One already
	/// recorded is open in the store, which only an action can close; that action takes a task id like any other. Both
	/// happen before the awaiting code resumes, so its own actions follow the withdrawal.
	/// </remarks>
	private void CancelApproval(int taskId, CancellationToken cancellationToken)
	{
		if (!_openApprovals.Remove(taskId, out OpenApproval? approval))
		{
			return;
		}

		if (!_pendingActions.Remove(taskId) && approval.ApprovalId is { } approvalId && TryTakeTaskId("the withdrawal of an approval", out int cancelTaskId))
		{
			_pendingActions[cancelTaskId] = new CancelApprovalAction { Id = cancelTaskId, ApprovalTaskId = taskId, ApprovalId = approvalId };
		}

		approval.Decision.TrySetCanceled(cancellationToken);
	}

	/// <summary>Emits the release for a critical section this workflow is leaving.</summary>
	/// <remarks>Recorded as an action like any other, so it replays deterministically and is not re-sent on a second pass.</remarks>
	private void ReleaseEntityLocks(IReadOnlyList<string> instanceIds)
	{
		if (!TryTakeTaskId("the release of an entity lock", out int taskId))
		{
			return;
		}

		_pendingActions[taskId] = new ReleaseEntityLocksAction { Id = taskId, InstanceIds = instanceIds };
	}

	/// <summary>Records that a lock request was confirmed sent, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="requested">The confirming history event.</param>
	/// <exception cref="NonDeterministicWorkflowException">No matching pending <see cref="LockEntitiesAction"/> exists, or it locks a different set.</exception>
	internal void HandleEntityLockRequestedEvent(EntityLockRequestedRecord requested)
	{
		int taskId = requested.EventId;
		WorkflowAction action = RequirePendingAction(taskId, "an entity lock", $"over [{string.Join(", ", requested.LockSet)}]");
		if (action is not LockEntitiesAction currentAction)
		{
			throw NonDeterministic(taskId, "an entity lock", $"over [{string.Join(", ", requested.LockSet)}]", action);
		}

		if (!requested.LockSet.SequenceEqual(currentAction.InstanceIds, StringComparer.Ordinal))
		{
			throw new NonDeterministicWorkflowException(
				$"A previous execution locked [{string.Join(", ", requested.LockSet)}] at sequence {taskId}, but the current replay locked [{string.Join(", ", currentAction.InstanceIds)}] at this sequence instead. Was the workflow code changed after this instance had already started running?");
		}

		_pendingActions.Remove(taskId);
	}

	/// <summary>Records that a lock release was confirmed sent, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="released">The confirming history event.</param>
	/// <exception cref="NonDeterministicWorkflowException">No matching pending <see cref="ReleaseEntityLocksAction"/> exists.</exception>
	internal void HandleEntityLockReleasedEvent(EntityLockReleasedRecord released)
	{
		int taskId = released.EventId;
		WorkflowAction action = RequirePendingAction(taskId, "an entity lock release", $"by '{released.LockedBy}'");
		if (action is not ReleaseEntityLocksAction)
		{
			throw NonDeterministic(taskId, "an entity lock release", $"by '{released.LockedBy}'", action);
		}

		_pendingActions.Remove(taskId);
	}

	/// <summary>Resolves a granted critical section, waking the workflow that asked for it.</summary>
	/// <param name="granted">The grant event.</param>
	internal void HandleEntityLockGrantedEvent(EntityLockGrantedRecord granted)
	{
		if (_openTasks.Remove(granted.TaskScheduledId, out OpenTask? task))
		{
			task.Result.SetResult(null);
		}
	}

	/// <summary>Records that a durable-entity call was confirmed scheduled, validating it against the action this replay produced at the same sequence position.</summary>
	/// <param name="scheduled">The confirming history event.</param>
	/// <exception cref="NonDeterministicWorkflowException">No matching pending <see cref="CallEntityAction"/> exists, or it does not match <paramref name="scheduled"/>.</exception>
	/// <remarks>
	/// The check that a <em>signal</em> was not silently edited into a <em>call</em>: the recorded event type is
	/// <see cref="EntityCallScheduledRecord"/> and the replayed action must be a <see cref="CallEntityAction"/>,
	/// so swapping one for the other at the same sequence fails here instead of parking an awaiter nothing will
	/// ever resolve.
	/// </remarks>
	internal void HandleEntityCallScheduledEvent(EntityCallScheduledRecord scheduled)
	{
		int taskId = scheduled.EventId;
		WorkflowAction action = RequirePendingAction(taskId, "an entity call", $"'{scheduled.Name}' on '{scheduled.InstanceId}'");
		if (action is not CallEntityAction currentAction)
		{
			throw NonDeterministic(taskId, "an entity call", $"'{scheduled.Name}' on '{scheduled.InstanceId}'", action);
		}

		if (!string.Equals(scheduled.InstanceId, currentAction.InstanceId, StringComparison.Ordinal)
			|| !string.Equals(scheduled.Name, currentAction.OperationName, StringComparison.OrdinalIgnoreCase))
		{
			throw new NonDeterministicWorkflowException(
				$"A previous execution called '{scheduled.Name}' on entity '{scheduled.InstanceId}' at sequence {taskId}, but the current replay called '{currentAction.OperationName}' on '{currentAction.InstanceId}' at this sequence instead. Was the workflow code changed after this instance had already started running?");
		}

		_pendingActions.Remove(taskId);
	}

	/// <summary>Resolves a completed entity call's reply, waking its awaiter.</summary>
	/// <param name="completed">The completion event.</param>
	internal void HandleEntityCallCompletedEvent(EntityCallCompletedRecord completed)
	{
		if (_openTasks.Remove(completed.TaskScheduledId, out OpenTask? task))
		{
			task.Result.SetResult(completed.Result);
		}
	}

	/// <summary>Faults a failed entity call's awaiter with an <see cref="EntityCallFailedException"/>.</summary>
	/// <param name="failed">The failure event.</param>
	internal void HandleEntityCallFailedEvent(EntityCallFailedRecord failed)
	{
		if (_openTasks.Remove(failed.TaskScheduledId, out OpenTask? task))
		{
			task.Result.SetException(new EntityCallFailedException(
				failed.TaskScheduledId, task.Name!, task.Version ?? string.Empty, failed.Reason ?? "The entity call failed.", failed.FailureDetails));
		}
	}

	/// <summary>
	/// Delivers an external event: to both <see cref="WorkflowDefinition.HandleExternalEvent"/> and the oldest
	/// outstanding <see cref="ReceiveEvent{T}"/> waiter for its name (buffering it if none is waiting), or —
	/// instead of either — into a pending continue-as-new's carryover, per <paramref name="skipCarryOverEvents"/>.
	/// </summary>
	/// <param name="eventRaised">The event.</param>
	/// <param name="skipCarryOverEvents">Whether external events should never be carried over into a continue-as-new's next generation.</param>
	/// <param name="definition">The workflow definition to deliver the event to.</param>
	internal void HandleEventRaisedEvent(EventRaisedRecord eventRaised, bool skipCarryOverEvents, WorkflowDefinition definition)
	{
		if (skipCarryOverEvents || _pendingContinueAsNew is null)
		{
			definition.HandleExternalEvent(this, eventRaised.Name, eventRaised.Input);
			DispatchToReceivers(eventRaised);
		}
		else
		{
			_pendingContinueAsNew.CarryoverEvents.Add(eventRaised);
		}
	}

	/// <summary>Resolves a completed step task's result, waking its awaiter.</summary>
	/// <param name="completed">The completion event.</param>
	internal void HandleStepCompletedEvent(StepCompletedRecord completed)
	{
		if (_openTasks.Remove(completed.TaskScheduledId, out OpenTask? task))
		{
			task.Result.SetResult(completed.Result);
		}
	}

	/// <summary>Faults a failed step task's awaiter with an <see cref="StepFailedException"/>.</summary>
	/// <param name="failed">The failure event.</param>
	internal void HandleStepFailedEvent(StepFailedRecord failed)
	{
		if (_openTasks.Remove(failed.TaskScheduledId, out OpenTask? task))
		{
			task.Result.SetException(new StepFailedException(
				failed.TaskScheduledId, task.Name!, task.Version, failed.Reason ?? "The step failed.", failed.FailureDetails));
		}
	}

	/// <summary>Resolves a completed sub-workflow task's result, waking its awaiter.</summary>
	/// <param name="completed">The completion event.</param>
	internal void HandleSubWorkflowCompletedEvent(SubWorkflowCompletedRecord completed)
	{
		if (_openTasks.Remove(completed.TaskScheduledId, out OpenTask? task))
		{
			task.Result.SetResult(completed.Result);
		}
	}

	/// <summary>Faults a failed sub-workflow task's awaiter with a <see cref="SubWorkflowFailedException"/>.</summary>
	/// <param name="failed">The failure event.</param>
	internal void HandleSubWorkflowFailedEvent(SubWorkflowFailedRecord failed)
	{
		if (_openTasks.Remove(failed.TaskScheduledId, out OpenTask? task))
		{
			task.Result.SetException(new SubWorkflowFailedException(
				failed.TaskScheduledId, task.Name!, task.Version, failed.Reason ?? "The sub-workflow failed.", failed.FailureDetails));
		}
	}

	/// <summary>Resolves a fired timer's awaiter, or fails the execution if the firing timer is the current deadline.</summary>
	/// <param name="timerFired">The firing event.</param>
	/// <remarks>
	/// A deadline timer registers no <see cref="OpenTask"/> — <see cref="SetDeadline"/> never creates one, since
	/// nothing awaits it — so it is checked first, ahead of the ordinary open-task removal below which would
	/// otherwise simply miss it. <see cref="CompleteWorkflow(string?)"/>'s own
	/// <see cref="_executionCompletedOrTerminated"/> guard already makes a deadline firing after the body
	/// legitimately finished in the same batch a safe no-op.
	/// </remarks>
	internal void HandleTimerFiredEvent(TimerFiredRecord timerFired)
	{
		if (timerFired.TimerId == _deadlineTimerId)
		{
			FailWorkflow(new ExecutionDeadlineExceededException(timerFired.FireAt));
			return;
		}

		if (_openTasks.Remove(timerFired.TimerId, out OpenTask? task))
		{
			task.Result.SetResult(string.Empty);
		}
	}

	/// <summary>Buffers an event that arrived while the workflow is suspended, for replay once it resumes.</summary>
	/// <param name="workflowEvent">The event to buffer.</param>
	internal void HandleEventWhileSuspended(WorkflowEvent workflowEvent)
	{
		if (workflowEvent.EventType != WorkflowEventType.ExecutionSuspended)
		{
			_eventsWhileSuspended.Enqueue(workflowEvent);
		}
	}

	/// <summary>Suspends the workflow, moving any actions already pending this turn aside until it resumes.</summary>
	/// <param name="suspended">The suspension event.</param>
	internal void HandleExecutionSuspendedEvent(ExecutionSuspendedRecord suspended)
	{
		_suspendedActions ??= new SortedDictionary<int, WorkflowAction>(_pendingActions);
		_pendingActions.Clear();
	}

	/// <summary>Resumes the workflow, restoring any actions set aside at suspension and replaying any events buffered while suspended.</summary>
	/// <param name="resumed">The resumption event.</param>
	/// <param name="eventProcessor">The callback used to replay a buffered event.</param>
	internal void HandleExecutionResumedEvent(ExecutionResumedRecord resumed, Action<WorkflowEvent> eventProcessor)
	{
		if (_suspendedActions is not null)
		{
			foreach (KeyValuePair<int, WorkflowAction> pair in _suspendedActions)
			{
				_pendingActions[pair.Key] = pair.Value;
			}

			_suspendedActions = null;
		}

		while (_eventsWhileSuspended.Count > 0)
		{
			eventProcessor(_eventsWhileSuspended.Dequeue());
		}
	}

	private void CompleteWorkflow(string? result, WorkflowStatus status, FailureDetails? failureDetails = null)
	{
		int taskId = _nextTaskId++;
		CompleteWorkflowAction action;

		if (status == WorkflowStatus.Completed && _pendingContinueAsNew is not null)
		{
			action = _pendingContinueAsNew;
			action.Id = taskId;
		}
		else
		{
			if (_executionCompletedOrTerminated)
			{
				return;
			}

			_executionCompletedOrTerminated = true;
			action = new CompleteWorkflowAction { Id = taskId, Status = status, Result = result, FailureDetails = failureDetails };
		}

		_pendingActions[taskId] = action;
	}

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

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Starts, inspects and signals workflow instances from outside the engine, and decides their approvals.
/// </summary>
/// <remarks>
/// Every method is one <see cref="IWorkflowStore"/> call plus serialization, except
/// <see cref="ResolveApprovalAsync"/>, which first reads the approval it addresses; the client holds no state and
/// runs no loops apart from <see cref="WaitForCompletionAsync"/>'s poll.
/// <para>
/// Covers start, terminate, suspend, resume, raise-event, rewind, force-release-entity-lock, entity signal,
/// state/history reads, wait-for-completion, purge, and, over a store that implements
/// <see cref="IWorkflowApprovalStore"/>, approvals — everything this solution's own callers have needed so far.
/// </para>
/// <para>
/// <see cref="TerminateAsync"/>, <see cref="SuspendAsync"/>, <see cref="ResumeAsync"/>,
/// <see cref="RaiseEventAsync"/>, and <see cref="RewindAsync"/> all send messages that are <em>addressed to an
/// instance but not to an execution</em>, and that is load-bearing rather than incidental. Reconciliation
/// discards any non-<c>ExecutionStarted</c> message whose non-blank execution id is not the current generation,
/// so pinning the execution id returned by <see cref="StartWorkflowAsync(string, string?, object?, CancellationToken)"/>
/// would make every one of them silently vanish as soon as the workflow continued as new — precisely when a
/// caller is most likely to reach for them.
/// </para>
/// </remarks>
public sealed class WorkflowClient : IWorkflowClient, IWorkflowApprovalClient
{
	private readonly IWorkflowStore _store;
	private readonly IPayloadSerializer _serializer;

	/// <summary>Initializes a new instance of the <see cref="WorkflowClient"/> class.</summary>
	/// <param name="store">The store this client reads from and writes to.</param>
	/// <param name="serializer">The serializer for the user payloads this client sends (workflow inputs and raised-event inputs), or <see langword="null"/> for <see cref="JsonPayloadSerializer.Default"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The serializer never touches the message envelopes and history events this client writes: those are the
	/// engine's fixed JSON wire format and always go through <see cref="JsonPayloadSerializer.Default"/>, so a
	/// custom payload serializer cannot make a message undeliverable. The instance reaches the client from
	/// dependency injection (<c>IPayloadSerializer</c>) when it is built by <c>AddWorkflowClient</c>.
	/// </remarks>
	public WorkflowClient(IWorkflowStore store, IPayloadSerializer? serializer = null)
	{
		ArgumentNullException.ThrowIfNull(store);

		this._store = store;
		this._serializer = serializer ?? JsonPayloadSerializer.Default;
	}

	/// <summary>Gets the time provider used to stamp execution creation times.</summary>
	/// <remarks>
	/// Injected rather than read from <see cref="DateTime"/> because a store may partition on the creation time
	/// it is given, which makes this a routing key rather than a diagnostic timestamp.
	/// </remarks>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>Gets how long <see cref="WaitForCompletionAsync"/> sleeps between state reads.</summary>
	public TimeSpan WaitPollInterval { get; init; } = TimeSpan.FromSeconds(1);

	/// <summary>Gets the source this client's spans are started from. Defaults to the engine's shared source.</summary>
	/// <remarks>
	/// The client is where a workflow's trace begins, and that is not optional decoration: a worker only ever
	/// re-parents from what was persisted at start, so a client that recorded nothing would leave every instance
	/// rooted at nothing. Starting a span here rather than merely reading <see cref="Activity.Current"/> is what
	/// makes it work in the deployments this repo actually ships — in a console app or a hosted background service
	/// there is no ambient activity to read.
	/// </remarks>
	public ActivitySource ActivitySource { get; init; } = EngineTracing.Source;

	/// <summary>Starts a new workflow instance under a generated instance id.</summary>
	/// <param name="name">The registered workflow name to run.</param>
	/// <param name="version">The registered version to run, or <see langword="null"/> for the unversioned registration.</param>
	/// <param name="input">The input to serialize and pass to the workflow, or <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A token to observe while starting.</param>
	/// <returns>A task completing with the new instance and execution ids.</returns>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, or white space.</exception>
	public async Task<WorkflowInstanceId> StartWorkflowAsync(string name, string? version, object? input, CancellationToken cancellationToken = default)
		=> await StartWorkflowAsync(Guid.NewGuid().ToString("N"), name, version, input, cancellationToken).ConfigureAwait(false);

	/// <summary>Starts a new workflow instance under a caller-chosen instance id.</summary>
	/// <param name="instanceId">The instance id to start under.</param>
	/// <param name="name">The registered workflow name to run.</param>
	/// <param name="version">The registered version to run, or <see langword="null"/> for the unversioned registration.</param>
	/// <param name="input">The input to serialize and pass to the workflow, or <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A token to observe while starting.</param>
	/// <returns>A task completing with the instance and execution ids.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> or <paramref name="name"/> is <see langword="null"/>, empty, or white space, or <paramref name="instanceId"/> breaks <see cref="InstanceIdRule"/> (the exception names <c>instanceId</c> and nothing is queued).</exception>
	/// <exception cref="Store.Exceptions.WorkflowInstanceAlreadyExistsException">An instance with this id already exists.</exception>
	/// <remarks>
	/// The execution id comes back with the instance id because it is what
	/// <see cref="WaitForCompletionAsync"/> takes: a caller holding only the instance id cannot tell this run
	/// from a later one started under the same id.
	/// <para>
	/// No existing instance is ever replaced. The store is given an empty permit list, so an instance already
	/// present under this id blocks in whatever status it is in — which is what makes a retried start idempotent
	/// rather than destroying a run already in flight.
	/// </para>
	/// </remarks>
	public async Task<WorkflowInstanceId> StartWorkflowAsync(string instanceId, string name, string? version, object? input, CancellationToken cancellationToken = default)
		=> await StartWorkflowAsync(instanceId, name, version, input, options: null, cancellationToken).ConfigureAwait(false);

	/// <summary>Starts a new workflow instance under a caller-chosen instance id, with tags, a deferred start, or replace-if-terminal semantics.</summary>
	/// <param name="instanceId">The instance id to start under.</param>
	/// <param name="name">The registered workflow name to run.</param>
	/// <param name="version">The registered version to run, or <see langword="null"/> for the unversioned registration.</param>
	/// <param name="input">The input to serialize and pass to the workflow, or <see langword="null"/> for none.</param>
	/// <param name="options">Tags, a deferred start time, and/or replace-if-terminal semantics, or <see langword="null"/> for today's defaults.</param>
	/// <param name="cancellationToken">A token to observe while starting.</param>
	/// <returns>A task completing with the instance and execution ids.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="instanceId"/> or <paramref name="name"/> is <see langword="null"/>, empty, or white space;
	/// <paramref name="instanceId"/> breaks <see cref="InstanceIdRule"/> (the exception names <c>instanceId</c> and nothing is queued); or
	/// <paramref name="options"/> names more than 64 tags, a tag key that is empty, over 128 characters, or contains
	/// <c>:</c>, a tag value over 1,024 characters, or a <see cref="StartWorkflowOptions.ReuseIfStatus"/> that is
	/// not <see cref="WorkflowStatusExtensions.IsTerminal(WorkflowStatus)"/>.
	/// </exception>
	/// <exception cref="Store.Exceptions.WorkflowInstanceAlreadyExistsException">An instance with this id already exists in a status <see cref="StartWorkflowOptions.ReuseIfStatus"/> does not permit.</exception>
	/// <remarks>
	/// The execution id comes back with the instance id because it is what
	/// <see cref="WaitForCompletionAsync"/> takes: a caller holding only the instance id cannot tell this run
	/// from a later one started under the same id.
	/// <para>
	/// No existing instance is ever replaced unless <paramref name="options"/> sets
	/// <see cref="StartWorkflowOptions.ReuseIfStatus"/>: the store is otherwise given an empty permit list, so an
	/// instance already present under this id blocks in whatever status it is in — which is what makes a retried
	/// start idempotent rather than destroying a run already in flight.
	/// </para>
	/// </remarks>
	public async Task<WorkflowInstanceId> StartWorkflowAsync(string instanceId, string name, string? version, object? input, StartWorkflowOptions? options, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		InstanceIdRule.ThrowIfInvalid(instanceId, nameof(instanceId));
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ValidateOptions(options);

		WorkflowInstanceId instance = new() { InstanceId = instanceId, ExecutionId = Guid.NewGuid().ToString("N") };

		// Producer, not Client: the caller does not wait for the workflow, and this span ends the moment the start
		// message is queued. Started BEFORE the record is built, since the record captures this span's own context.
		using Activity? activity = ActivitySource.StartActivity(EngineTracing.SpanName(EngineTracing.CREATE_WORKFLOW_SPAN, name), ActivityKind.Producer);
		activity?.SetTag(EngineMetrics.WORKFLOW_NAME_TAG, name);
		activity?.SetTag(EngineTracing.INSTANCE_ID_ATTRIBUTE, instanceId);
		activity?.SetTag(EngineTracing.EXECUTION_ID_ATTRIBUTE, instance.ExecutionId);

		(string? traceParent, string? traceState) = EngineTracing.CaptureCurrent();
		ExecutionStartedRecord started = new()
		{
			EventId = -1,
			Name = name,
			Version = version,
			Input = SerializeInput(input),
			Instance = instance,
			Timestamp = TimeProvider.GetUtcNow().UtcDateTime,
			Tags = options?.Tags,
			ScheduledStartTime = options?.StartAt,
			Deadline = options?.Deadline,
			IsHidden = options?.IsHidden ?? false,
			TraceParent = traceParent,
			TraceState = traceState,
		};

		await _store.CreateWorkflowAsync(
			new CreateWorkflowRequest
			{
				InstanceId = instanceId,
				ExecutionId = instance.ExecutionId,
				ExecutionCreatedAt = TimeProvider.GetUtcNow().UtcDateTime,
				Name = name,
				Version = version ?? string.Empty,
				StartMessagePayload = Envelope(started, instance),
				Tags = options?.Tags,
				ScheduledStartTime = options?.StartAt,
				IsHidden = options?.IsHidden ?? false,
				DedupeStatuses = options?.ReuseIfStatus is { } reuseIfStatus ? [reuseIfStatus] : [],
			},
			cancellationToken).ConfigureAwait(false);

		return instance;
	}

	/// <summary>The most tags <see cref="StartWorkflowOptions.Tags"/> may carry.</summary>
	private const int MAX_TAG_COUNT = 64;

	/// <summary>The longest a single tag key in <see cref="StartWorkflowOptions.Tags"/> may be.</summary>
	private const int MAX_TAG_KEY_LENGTH = 128;

	/// <summary>The longest a single tag value in <see cref="StartWorkflowOptions.Tags"/> may be.</summary>
	private const int MAX_TAG_VALUE_LENGTH = 1024;

	/// <summary>Validates <see cref="StartWorkflowOptions"/> before anything is sent to the store.</summary>
	/// <param name="options">The options to validate, or <see langword="null"/> to validate nothing.</param>
	/// <exception cref="ArgumentException">A tag, or <see cref="StartWorkflowOptions.ReuseIfStatus"/>, violates its documented constraint.</exception>
	private static void ValidateOptions(StartWorkflowOptions? options)
	{
		if (options is null)
		{
			return;
		}

		if (options.Tags is { } tags)
		{
			if (tags.Count > MAX_TAG_COUNT)
			{
				throw new ArgumentException($"At most {MAX_TAG_COUNT} tags are allowed; {tags.Count} were given.", nameof(options));
			}

			foreach ((string key, string value) in tags)
			{
				if (string.IsNullOrEmpty(key) || key.Length > MAX_TAG_KEY_LENGTH || key.Contains(':', StringComparison.Ordinal))
				{
					throw new ArgumentException($"Tag key '{key}' must be 1-{MAX_TAG_KEY_LENGTH} characters and must not contain ':'.", nameof(options));
				}

				if (value.Length > MAX_TAG_VALUE_LENGTH)
				{
					throw new ArgumentException($"Tag value for key '{key}' must be at most {MAX_TAG_VALUE_LENGTH} characters.", nameof(options));
				}
			}
		}

		if (options.ReuseIfStatus is { } reuseIfStatus && !reuseIfStatus.IsTerminal())
		{
			throw new ArgumentException($"ReuseIfStatus must be a terminal status; {reuseIfStatus} is not terminal.", nameof(options));
		}
	}

	/// <summary>Terminates a running instance.</summary>
	/// <param name="instanceId">The instance to terminate.</param>
	/// <param name="reason">Why it is being terminated, recorded in the instance's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the terminate message is durably queued.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <remarks>
	/// Asynchronous: the message is queued here and applied when the instance is next dispatched, so a completed
	/// task means the request was accepted, not that the workflow has stopped. Steps already in flight run to
	/// completion.
	/// </remarks>
	public async Task TerminateAsync(string instanceId, string reason, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		await SendToInstanceAsync(instanceId, new ExecutionTerminatedRecord { EventId = -1, Input = reason }, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Suspends a running instance, holding its messages until it is resumed.</summary>
	/// <param name="instanceId">The instance to suspend.</param>
	/// <param name="reason">Why it is being suspended, recorded in history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the suspend message is durably queued.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <remarks>
	/// Asynchronous, like <see cref="TerminateAsync"/>: a completed task means the request was accepted, not that
	/// the instance has stopped. Messages arriving while suspended are held rather than dropped — the replay
	/// executor defers everything except resume and terminate, which is what makes a suspension recoverable.
	/// </remarks>
	public async Task SuspendAsync(string instanceId, string reason, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		await SendToInstanceAsync(instanceId, new ExecutionSuspendedRecord { EventId = -1, Reason = reason }, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Resumes a suspended instance, releasing the messages held while it was suspended.</summary>
	/// <param name="instanceId">The instance to resume.</param>
	/// <param name="reason">Why it is being resumed, recorded in history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the resume message is durably queued.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <remarks>Resuming an instance that was never suspended is consumed and does nothing, rather than failing.</remarks>
	public async Task ResumeAsync(string instanceId, string reason, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		await SendToInstanceAsync(instanceId, new ExecutionResumedRecord { EventId = -1, Reason = reason }, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Raises an external event into a running instance.</summary>
	/// <param name="instanceId">The instance to raise the event into.</param>
	/// <param name="eventName">The event name the workflow is waiting on.</param>
	/// <param name="input">The event payload, serialized with this client's serializer.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the event is durably queued.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> or <paramref name="eventName"/> is <see langword="null"/>, empty, or white space, or <paramref name="instanceId"/> breaks <see cref="InstanceIdRule"/> (the exception names <c>instanceId</c> and nothing is queued).</exception>
	/// <remarks>
	/// <strong>Fire-and-forget on the sending side.</strong> The receiving instance sees it two ways, in history
	/// order on its next turn: a <see cref="WorkflowBase{TInput, TResult}"/> always observes it through the
	/// synchronous <c>OnEvent</c>/<c>HandleExternalEvent</c> callback, and independently, the oldest outstanding
	/// <see cref="WorkflowRunContext.ReceiveEvent{T}"/> call for this name (if any) consumes it — or, if none is
	/// waiting yet, it is buffered until one calls <see cref="WorkflowRunContext.ReceiveEvent{T}"/> for this name.
	/// An event nothing ever calls <see cref="WorkflowRunContext.ReceiveEvent{T}"/> for is not an error — the
	/// sender cannot know what the workflow does with events, which is the whole reason they exist — but it does
	/// sit in that buffer for the life of the execution unless the workflow eventually drains it.
	/// <para>
	/// The trace context is captured here so the workflow's handling of the event links back to whoever raised it,
	/// matching what <see cref="RewindAsync"/> does. Without it a raised event begins a fresh, unattached trace.
	/// </para>
	/// <para>
	/// <strong>An id in <c>@name@key</c> form addresses a durable entity</strong>, and the event is then a signal, sent
	/// as <see cref="SignalEntityAsync"/> sends one: the message carries the instance row it needs, which the store writes
	/// only if the entity is absent, so the first event raised at an entity creates it rather than being dropped. An
	/// event creates nothing else. One raised at a workflow nobody has started waits in the store for an instance of that
	/// id, and starting one removes what was already due by then, so the event is lost rather than delivered, and
	/// cannot hold up the start.
	/// </para>
	/// </remarks>
	[SuppressMessage("Design", "CA1030:Use events where appropriate",
		Justification = "This raises a durable workflow event into a remote instance through the store; a CLR event is not a substitute for a queued message.")]
	public async Task RaiseEventAsync(string instanceId, string eventName, object? input, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		InstanceIdRule.ThrowIfInvalid(instanceId, nameof(instanceId));
		ArgumentException.ThrowIfNullOrWhiteSpace(eventName);

		WorkflowInstanceBootstrap? bootstrap = EntityInstanceId.TryParse(instanceId, out string? entityName, out _)
			? CreateEntityBootstrap(entityName)
			: null;

		(string? traceParent, string? traceState) = EngineTracing.CaptureCurrent();
		await SendToInstanceAsync(
			instanceId,
			new EventRaisedRecord
			{
				EventId = -1,
				Name = eventName,
				Input = SerializeInput(input),
				TraceParent = traceParent,
				TraceState = traceState,
			},
			bootstrap,
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Rewinds a failed instance so it can run again from before its failures.</summary>
	/// <param name="instanceId">The instance to rewind.</param>
	/// <param name="reason">Why it is being rewound, recorded in the new execution's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the rewind message is durably queued.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <remarks>
	/// Takes effect only on an instance that is <em>not</em> running; a rewind aimed at a running instance is
	/// consumed and does nothing. It mints a new execution seeded with the old history minus the failed steps
	/// and sub-workflows that stopped the run, so the workflow resumes from what went wrong rather than from the start.
	/// A failure the workflow handled, with something recorded coming of it, stays in that history so that replay takes
	/// the same path; where such a failure was compensated and rethrown, the new execution fails as the old one did.
	/// Telling the two apart replays the registered workflow. Attempts
	/// a retry already followed up stay in that history too; the retried call then has its whole budget again, the attempt
	/// run again counting as the first. A history recorded before retry delays carried their attempt number runs only
	/// the last attempt again. A task still outstanding is not issued again; its result reaches the new execution when it arrives. A suspended
	/// instance stays suspended until it is resumed. Approvals nobody decided are asked again, and so are those that
	/// timed out, unless the workflow recorded further work after the timeout (see
	/// <see cref="WorkflowRunContext.RequestApproval"/>). An approval granted or denied keeps its decision.
	/// <para>
	/// Whatever reached a failed instance after it failed is claimed with the rewind. A task result or external event
	/// is carried into the new execution, a timer that came due is queued again for it, and a terminate, suspend or
	/// resume aimed at the failed execution is discarded. What is claimed with the rewind of a suspended instance is
	/// all carried into the new execution, except that a terminate wins: it ends the instance and nothing is rewound.
	/// Two rewinds racing each other, or a rewind racing another signal into the same claim window, is inherently
	/// unordered.
	/// </para>
	/// <para>
	/// <strong>Experimental</strong> — the clean-path storage-side transition (rewind's message actually reaching
	/// a real, failed instance's inbox) is proven by <c>RealStoreWorkerRoundTripTests</c>.
	/// </para>
	/// </remarks>
	public async Task RewindAsync(string instanceId, string reason, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		// Unsuffixed span name: a rewind targets an instance, and an instance id in a span name is the archetypal
		// excessive-cardinality mistake. It goes in an attribute instead.
		using Activity? activity = ActivitySource.StartActivity(EngineTracing.REWIND_WORKFLOW_SPAN, ActivityKind.Producer);
		activity?.SetTag(EngineTracing.INSTANCE_ID_ATTRIBUTE, instanceId);

		(string? traceParent, string? traceState) = EngineTracing.CaptureCurrent();
		await SendToInstanceAsync(
			instanceId,
			new ExecutionRewoundRecord { EventId = -1, Reason = reason, TraceParent = traceParent, TraceState = traceState },
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Asks for a finished execution to be run again from one of its tasks, in a new execution.</summary>
	/// <param name="instanceId">The instance to run again.</param>
	/// <param name="expectedExecutionId">The execution the task was picked in.</param>
	/// <param name="sequenceNumber">The sequence number, in that execution's history, of the record that scheduled the picked step, sub-workflow, entity call or approval.</param>
	/// <param name="reason">Why it is being run again, recorded in the new execution's history.</param>
	/// <param name="cancellationToken">A token to observe while reading and sending.</param>
	/// <returns>A task that completes once the request is durably queued.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> or <paramref name="expectedExecutionId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="WorkflowRerunRefusedException">The instance or the task cannot be run again; <see cref="WorkflowRerunRefusedException.Refusal"/> says why.</exception>
	/// <remarks>
	/// Only a completed, failed or terminated execution can be run again, and neither a sub-workflow nor a durable
	/// entity. The new execution keeps the history up to the end of the turn that recorded the picked task, without
	/// that task, and runs it and everything recorded later again, side effects included; tasks recorded in the same
	/// turn or earlier keep their results. See <see cref="WorkflowRerunPlanner"/>. External events the execution
	/// received are delivered again. Approvals at or after the point are asked again.
	/// <para>
	/// The checks made here are repeated when the request is applied, together with a replay of the kept history by
	/// the registered workflow. A request refused then is only logged by the worker, and the execution keeps its state.
	/// </para>
	/// <para>
	/// The store must revive the finished instance for the request, so one whose
	/// <see cref="IWorkflowMessageTransport.CanReviveForRerun"/> is <see langword="false"/> is refused before anything is
	/// sent. A store that cannot know until it sends, such as the HTTP store against an earlier server, throws a
	/// <see cref="WorkflowStoreException"/> then, with nothing sent. A worker that predates this operation cannot read
	/// the request or the history it creates, so upgrade all workers first.
	/// </para>
	/// </remarks>
	public async Task RerunFromAsync(string instanceId, string expectedExecutionId, long sequenceNumber, string reason, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(expectedExecutionId);

		using Activity? activity = ActivitySource.StartActivity(EngineTracing.RERUN_WORKFLOW_SPAN, ActivityKind.Producer);
		activity?.SetTag(EngineTracing.INSTANCE_ID_ATTRIBUTE, instanceId);

		WorkflowRerunPlan plan = await PlanRerunAsync(instanceId, expectedExecutionId, sequenceNumber, cancellationToken).ConfigureAwait(false);
		if (plan.Refusal is { } refusal)
		{
			throw new WorkflowRerunRefusedException(refusal, plan.RefusalReason!);
		}

		(string? traceParent, string? traceState) = EngineTracing.CaptureCurrent();
		await SendToInstanceAsync(
			instanceId,
			new ExecutionRerunRecord
			{
				EventId = -1,
				FromSequenceNumber = sequenceNumber,
				ExpectedExecutionId = expectedExecutionId,
				Reason = reason,
				TraceParent = traceParent,
				TraceState = traceState,
			},
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> or <paramref name="expectedExecutionId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <remarks>
	/// <see cref="RerunFromAsync"/> asks this first and sends only a plan without a refusal. The plan is read from the
	/// persisted history: what reached the instance after it finished is not seen, and the worker, which also replays
	/// the history with the registered workflow, may still refuse.
	/// </remarks>
	public async Task<WorkflowRerunPlan> PlanRerunAsync(string instanceId, string expectedExecutionId, long sequenceNumber, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(expectedExecutionId);

		if (EntityInstanceId.TryParse(instanceId, out _, out _))
		{
			return WorkflowRerunPlanner.Refuse(WorkflowRerunRefusal.EntityInstance, $"'{instanceId}' is a durable entity, which has no tasks to run again.");
		}

		if (!_store.CanReviveForRerun)
		{
			return WorkflowRerunPlanner.Refuse(WorkflowRerunRefusal.RerunUnsupported, $"The workflow store '{_store.GetType().Name}' cannot deliver a request to run a finished instance again: its {nameof(IWorkflowMessageTransport.CanReviveForRerun)} is false.");
		}

		WorkflowSnapshot? state = await _store.GetWorkflowStateAsync(instanceId, executionId: null, cancellationToken).ConfigureAwait(false);
		if (state is null)
		{
			return WorkflowRerunPlanner.Refuse(WorkflowRerunRefusal.InstanceNotFound, $"There is no instance '{instanceId}'.");
		}

		if (!string.Equals(state.Instance.ExecutionId, expectedExecutionId, StringComparison.Ordinal))
		{
			return WorkflowRerunPlanner.Refuse(WorkflowRerunRefusal.StaleExecution, $"Instance '{instanceId}' has moved on from execution '{expectedExecutionId}'.");
		}

		if (state.Status is not (WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Terminated))
		{
			return WorkflowRerunPlanner.Refuse(WorkflowRerunRefusal.NotFinished, $"Only a completed, failed or terminated execution can be run again; this one is {state.Status}.");
		}

		IReadOnlyList<WorkflowHistoryEnvelope> envelopes = await _store.GetHistoryEventsAsync(instanceId, expectedExecutionId, cancellationToken).ConfigureAwait(false);
		List<WorkflowEvent> history =
		[
			.. envelopes
				.OrderBy(static envelope => envelope.SequenceNumber)
				.Select(static envelope => (WorkflowEvent)JsonPayloadSerializer.Default.Deserialize(envelope.Payload, typeof(WorkflowEvent))!),
		];

		return WorkflowRerunPlanner.Plan(history, sequenceNumber, TimeProvider.GetUtcNow().UtcDateTime);
	}

	/// <summary>Force-releases a durable entity's critical section from outside the workflow that acquired it.</summary>
	/// <param name="instanceId">The locked entity to release.</param>
	/// <param name="lockedBy">The instance id currently recorded as the lock's holder.</param>
	/// <param name="reason">Why the lock is being force-released, recorded in the entity's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the force-release message is durably queued.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> or <paramref name="lockedBy"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <remarks>
	/// Asynchronous, like every other control operation: a completed task means the request was accepted, not
	/// that the entity has processed it. <paramref name="lockedBy"/> is supplied by the caller rather than looked
	/// up here — the entity dispatcher applies the same holder-identity check an ordinary release gets, so a
	/// stale value simply no-ops instead of stealing a section a legitimate, newer holder now relies on.
	/// </remarks>
	public async Task ForceReleaseEntityLockAsync(string instanceId, string lockedBy, string reason, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(lockedBy);

		await SendToInstanceAsync(instanceId, new EntityLockForceReleasedRecord { EventId = -1, LockedBy = lockedBy, Reason = reason }, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Signals a durable entity from outside a workflow, creating the entity if it does not exist.</summary>
	/// <param name="instanceId">The target entity's id, in <c>@name@key</c> form. See <see cref="EntityInstanceId.Format"/>.</param>
	/// <param name="operationName">The operation to invoke.</param>
	/// <param name="input">The operation's input, serialized with this client's serializer, or <see langword="null"/> for none.</param>
	/// <param name="deliverAt">The UTC instant before which the signal must not be delivered, or <see langword="null"/> to deliver it as soon as possible. A value of unspecified kind is taken to be UTC.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the signal is durably queued.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="instanceId"/> breaks <see cref="InstanceIdRule"/> or is not an entity id with a name, or
	/// <paramref name="operationName"/> is <see langword="null"/>, empty, or white space. The parameter the exception names
	/// is always <c>instanceId</c>, also when the fault is in the entity name or the key inside it, because this member takes the
	/// composed id rather than the two parts; nothing is queued.
	/// </exception>
	/// <remarks>
	/// The message carries the instance row it needs, which the store writes only if the entity is absent, as for a
	/// signal sent by a workflow. It therefore never leaves a message queued against an instance that does not exist.
	/// </remarks>
	public async Task SignalEntityAsync(string instanceId, string operationName, object? input, DateTime? deliverAt = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		InstanceIdRule.ThrowIfInvalid(instanceId, nameof(instanceId));
		ArgumentException.ThrowIfNullOrWhiteSpace(operationName);
		if (!EntityInstanceId.TryParse(instanceId, out string? entityName, out _) || string.IsNullOrWhiteSpace(entityName))
		{
			throw new ArgumentException($"'{instanceId}' is not an entity instance id; expected '@name@key'.", nameof(instanceId));
		}

		// Normalized here because it becomes a store timestamp, and a store may refuse any other kind.
		DateTime? due = deliverAt switch
		{
			null => null,
			{ Kind: DateTimeKind.Local } local => local.ToUniversalTime(),
			{ } other => DateTime.SpecifyKind(other, DateTimeKind.Utc),
		};

		(string? traceParent, string? traceState) = EngineTracing.CaptureCurrent();
		EventRaisedRecord signal = new()
		{
			EventId = -1,
			Name = operationName,
			Input = SerializeInput(input),
			DeliverAt = due,
			TraceParent = traceParent,
			TraceState = traceState,
		};

		await _store.SendMessagesAsync(
			[new WorkflowOutboundMessage
			{
				TargetInstanceId = instanceId,
				Payload = Envelope(signal, new WorkflowInstanceId { InstanceId = instanceId }),
				AvailableAt = due,
				TargetInstanceBootstrap = CreateEntityBootstrap(entityName),
			}],
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Reads an instance's current state.</summary>
	/// <param name="instanceId">The instance to read.</param>
	/// <param name="executionId">The execution to read, or <see langword="null"/> for the current one.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the state, or <see langword="null"/> if no such instance or execution exists.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> is <see langword="null"/>, empty, or white space.</exception>
	public async Task<WorkflowSnapshot?> GetStateAsync(string instanceId, string? executionId = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		return await _store.GetWorkflowStateAsync(instanceId, executionId, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Polls until an instance finishes, or the timeout elapses.</summary>
	/// <param name="instanceId">The instance to wait on.</param>
	/// <param name="executionId">The execution to start watching, or <see langword="null"/> for the current one.</param>
	/// <param name="timeout">How long to wait before giving up.</param>
	/// <param name="cancellationToken">A token to observe while waiting.</param>
	/// <returns>A task completing with the final state, or <see langword="null"/> if the timeout elapsed first.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled while waiting.</exception>
	/// <remarks>
	/// Finished means <see cref="WorkflowStatus.Completed"/>, <see cref="WorkflowStatus.Failed"/>,
	/// <see cref="WorkflowStatus.Terminated"/> or <see cref="WorkflowStatus.Canceled"/>. Notably
	/// <see cref="WorkflowStatus.Suspended"/> is <em>not</em> finished — it is a pause, and the instance resumes.
	/// A timeout returns <see langword="null"/> rather than throwing, so an expected non-completion is not an
	/// exception; cancellation does throw, since that is the caller changing their mind.
	/// <para>
	/// The state is read before the deadline is checked, so an instance that has already finished is always
	/// reported even with a zero timeout.
	/// </para>
	/// <para>
	/// <strong>Continue-as-new is followed, permanently.</strong> Once a generation reports
	/// <see cref="WorkflowStatus.ContinuedAsNew"/> this stops pinning an execution id and watches the instance
	/// instead, for every read thereafter. A superseded generation stays <c>ContinuedAsNew</c> forever, so
	/// re-reading the caller's original execution id would spin until the timeout — and following only one hop
	/// would do the same on the next continuation.
	/// </para>
	/// </remarks>
	public async Task<WorkflowSnapshot?> WaitForCompletionAsync(string instanceId, string? executionId, TimeSpan timeout, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		DateTimeOffset deadline = TimeProvider.GetUtcNow() + timeout;
		string? watchedExecutionId = executionId;

		while (true)
		{
			WorkflowSnapshot? state = await _store.GetWorkflowStateAsync(instanceId, watchedExecutionId, cancellationToken).ConfigureAwait(false);

			if (state?.Status == WorkflowStatus.ContinuedAsNew)
			{
				watchedExecutionId = null;
			}
			else if (state is not null && IsFinished(state.Status))
			{
				return state;
			}

			// A null state means the instance has not been claimed yet — a start message still queued reads as
			// nothing at all — so it is "not finished", never "finished with no result".
			if (TimeProvider.GetUtcNow() >= deadline)
			{
				return null;
			}

			await Task.Delay(WaitPollInterval, TimeProvider, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Permanently deletes the instances a filter selects.</summary>
	/// <param name="filter">Which instances to delete.</param>
	/// <param name="cancellationToken">A token to observe while purging.</param>
	/// <returns>A task completing with what was deleted.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="filter"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Unrecoverable. See <see cref="WorkflowPurgeFilter"/> for what an empty status list means — it is not
	/// "nothing".
	/// </remarks>
	public async Task<WorkflowPurgeResult> PurgeAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(filter);

		return await _store.PurgeInstancesAsync(filter, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException"><paramref name="approvalId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="NotSupportedException">The store does not implement <see cref="IWorkflowApprovalStore"/>.</exception>
	public async Task<WorkflowApproval?> GetApprovalAsync(string approvalId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(approvalId);

		return await RequireApprovalStore().GetApprovalAsync(approvalId, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="query"/> is <see langword="null"/>.</exception>
	/// <exception cref="NotSupportedException">The store does not implement <see cref="IWorkflowApprovalStore"/>.</exception>
	public async Task<WorkflowApprovalQueryResult> QueryApprovalsAsync(WorkflowApprovalQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		return await RequireApprovalStore().QueryApprovalsAsync(query, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException"><paramref name="approvalId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="result"/> is <see langword="null"/>.</exception>
	/// <exception cref="NotSupportedException">The store does not implement <see cref="IWorkflowApprovalStore"/>.</exception>
	public async Task<WorkflowApprovalResolveResult> ResolveApprovalAsync(string approvalId, ApprovalResult result, string? decidedBy = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(approvalId);
		ArgumentNullException.ThrowIfNull(result);

		IWorkflowApprovalStore approvals = RequireApprovalStore();

		// Read only to address the decision, which nothing about the approval's state can change. Whether it is still
		// accepted is the store's compare-and-set, below.
		WorkflowApproval? approval = await approvals.GetApprovalAsync(approvalId, cancellationToken).ConfigureAwait(false);
		if (approval is null)
		{
			return WorkflowApprovalResolveResult.NotFound;
		}

		// Pinned to the execution that asked, unlike the other messages this client sends: a decision is only good for that one.
		WorkflowInstanceId target = new() { InstanceId = approval.Request.InstanceId, ExecutionId = approval.Request.ExecutionId };
		ApprovalResolvedRecord resolved = new()
		{
			EventId = -1,
			TaskScheduledId = approval.Request.TaskScheduledId,
			ApprovalId = approvalId,
			Decision = result.Decision,
			Reason = result.Reason,
			DecidedBy = decidedBy,
			Timestamp = TimeProvider.GetUtcNow().UtcDateTime,
		};

		return await approvals.ResolveApprovalAsync(
			new WorkflowStoreApprovalResolution
			{
				ApprovalId = approvalId,
				Result = result,
				DecidedBy = decidedBy,
				Message = new WorkflowOutboundMessage { TargetInstanceId = target.InstanceId, Payload = Envelope(resolved, target) },
			},
			cancellationToken).ConfigureAwait(false);
	}

	private IWorkflowApprovalStore RequireApprovalStore()
		=> _store as IWorkflowApprovalStore
			?? throw new NotSupportedException($"The workflow store '{_store.GetType().Name}' keeps no approvals: it does not implement {nameof(IWorkflowApprovalStore)}.");

	private static bool IsFinished(WorkflowStatus status)
		=> status is WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Terminated or WorkflowStatus.Canceled;

	private Task SendToInstanceAsync(string instanceId, WorkflowEvent workflowEvent, CancellationToken cancellationToken)
		=> SendToInstanceAsync(instanceId, workflowEvent, bootstrap: null, cancellationToken);

	/// <summary>Sends one event to an instance, with the instance row to create if the store has none.</summary>
	/// <param name="instanceId">The instance to send to.</param>
	/// <param name="workflowEvent">The event to send.</param>
	/// <param name="bootstrap">The instance to create if none exists under <paramref name="instanceId"/>, or <see langword="null"/> to create none.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	private async Task SendToInstanceAsync(string instanceId, WorkflowEvent workflowEvent, WorkflowInstanceBootstrap? bootstrap, CancellationToken cancellationToken)
	{
		// Addressed to the instance only — see the type's remarks for why an execution id here would be dropped.
		WorkflowInstanceId target = new() { InstanceId = instanceId };

		await _store.SendMessagesAsync(
			[new WorkflowOutboundMessage
			{
				TargetInstanceId = instanceId,
				Payload = Envelope(workflowEvent, target),
				TargetInstanceBootstrap = bootstrap,
				RevivesTerminalInstance = WorkflowStoreBinding.RevivesTerminalInstance(workflowEvent),
				RevivesForRerun = WorkflowStoreBinding.RevivesForRerun(workflowEvent),
			}],
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Builds the instance row a signal to an entity carries, for the store to write only if the entity is absent.</summary>
	/// <param name="entityName">The registered entity name, the first half of the <c>@name@key</c> id.</param>
	/// <returns>The bootstrap that creates the entity under a fresh execution.</returns>
	/// <remarks>
	/// The same shape the engine gives a signal sent from inside a workflow, so an entity is created the same way
	/// whoever signals it first.
	/// </remarks>
	private WorkflowInstanceBootstrap CreateEntityBootstrap(string entityName) => new()
	{
		ExecutionId = Guid.NewGuid().ToString("N"),
		ExecutionCreatedAt = TimeProvider.GetUtcNow().UtcDateTime,

		// The name half of "@name@key" is the registration name the entity dispatcher resolves.
		Name = entityName,
		Version = string.Empty,
	};

	/// <summary>Serializes a caller-supplied payload with the injected serializer, storing a pre-serialized payload verbatim.</summary>
	/// <param name="input">The payload to serialize, or <see langword="null"/> for none.</param>
	/// <returns>The text to store, or <see langword="null"/> for no payload.</returns>
	/// <remarks>
	/// A top-level <see cref="PreSerializedPayload"/> (what the REST API hands the keyed client) is unwrapped here,
	/// before the injected serializer is consulted, so the caller's exact bytes are stored whatever serializer is
	/// plugged in and a custom implementation never has to know the type.
	/// </remarks>
	private string? SerializeInput(object? input)
		=> input is PreSerializedPayload raw ? raw.Text : _serializer.Serialize(input);

	/// <summary>Serializes an event as the addressed message envelope a dispatcher can route.</summary>
	/// <remarks>
	/// A bare event would deserialize to a message with no instance, which nothing can deliver. Always the
	/// engine's fixed JSON format, never the injected payload serializer.
	/// </remarks>
	private static string Envelope(WorkflowEvent workflowEvent, WorkflowInstanceId instance)
		=> JsonPayloadSerializer.Default.Serialize(new WorkflowMessage { Event = workflowEvent, Instance = instance })!;
}

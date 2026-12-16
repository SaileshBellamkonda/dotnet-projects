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
public sealed partial class WorkflowClient : IWorkflowClient, IWorkflowApprovalClient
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

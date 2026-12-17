// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Fetches workflow work items, replays them against their <see cref="WorkflowDefinition"/>, translates the
/// resulting actions into outbound messages and history, and checkpoints the result.
/// </summary>
/// <remarks>
/// A thin façade over <see cref="WorkItemPump{T}"/>. It
/// covers the single-batch dispatch path: reconciliation, action→message translation, rewind, and a
/// bounded continue-as-new loop. Extended sessions are deliberately not implemented —
/// every work item here gets exactly one dispatch pass through one lock hold, which is also exactly how this
/// dispatcher would behave with extended sessions if a provider never opted into a multi-batch session
/// (today's Postgres provider never sets one), so this is a real, useful subset rather than a stub.
/// </remarks>
public sealed partial class WorkflowDispatcher : IDisposable
{
	private const int DEFAULT_MAX_CONCURRENT_WORK_ITEMS = 20;
	private const int DEFAULT_MAX_CONTINUE_AS_NEW_CHAIN_LENGTH = 100;
	private const int DEFAULT_MAX_DELIVERY_ATTEMPTS = 10;

	private readonly string _name;
	private readonly Func<TimeSpan, CancellationToken, Task<WorkflowWorkItem?>> _fetch;
	private readonly Func<WorkflowCheckpointRequest, Task> _checkpoint;
	private readonly RegisteredInstanceCatalog<WorkflowDefinition> _catalog;
	private readonly DispatchPipeline _pipeline = new();
	private WorkItemPump<WorkflowWorkItem>? _pump;
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="WorkflowDispatcher"/> class.</summary>
	/// <param name="name">A name identifying this dispatcher for logging and diagnostics.</param>
	/// <param name="fetch">Fetches the next workflow work item, waiting up to the given timeout; returns <see langword="null"/> if none is available.</param>
	/// <param name="checkpoint">Atomically persists one dispatched batch's result — see <see cref="WorkflowCheckpointRequest"/>.</param>
	/// <param name="catalog">Resolves a <see cref="WorkflowDefinition"/> by the registered name/version an instance was started with.</param>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="fetch"/>, <paramref name="checkpoint"/>, or <paramref name="catalog"/> is <see langword="null"/>.</exception>
	public WorkflowDispatcher(
		string name,
		Func<TimeSpan, CancellationToken, Task<WorkflowWorkItem?>> fetch,
		Func<WorkflowCheckpointRequest, Task> checkpoint,
		RegisteredInstanceCatalog<WorkflowDefinition> catalog)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(fetch);
		ArgumentNullException.ThrowIfNull(checkpoint);
		ArgumentNullException.ThrowIfNull(catalog);

		this._name = name;
		this._fetch = fetch;
		this._checkpoint = checkpoint;
		this._catalog = catalog;
	}

	/// <summary>Adds a middleware component wrapping every workflow-body execution.</summary>
	/// <param name="middleware">The middleware; its second parameter continues to the next component, ending in the engine's own replay of the workflow body.</param>
	/// <remarks>
	/// The first component added is the <em>outermost</em>: it runs first on the way in and last on the way out,
	/// with each later component nested inside it. Registration order is therefore also execution order.
	/// <para>
	/// Runs once per generation, so a chained continue-as-new invokes it once per generation rather than once for
	/// the whole batch. The shared context carries the work item, the generation's replay state and its
	/// definition instance; after the terminal stage it also carries the actions the body produced.
	/// </para>
	/// <para>
	/// A rewind that has to tell which failures the workflow handled runs it too, once for each replay of the history
	/// it needs. Nothing the body asks for in such a replay is acted on, and a component that does not call through
	/// keeps the rewind from telling.
	/// </para>
	/// </remarks>
	public void Use(Func<DispatchContext, Func<Task>, Task> middleware)
	{
		ArgumentNullException.ThrowIfNull(middleware);
		_pipeline.Use(middleware);
	}

	/// <summary>Gets the maximum number of workflow work items processed concurrently.</summary>
	public int MaxConcurrentWorkItems { get; init; } = DEFAULT_MAX_CONCURRENT_WORK_ITEMS;

	/// <summary>Gets the number of independent fetch/dispatch loops this dispatcher runs.</summary>
	public int DispatcherCount { get; init; } = 1;

	/// <summary>
	/// Gets the maximum number of continue-as-new transitions this dispatcher will execute for one dispatched
	/// batch before failing the workflow instead of continuing to loop.
	/// </summary>
	/// <remarks>
	/// Without a cap, a pure continue-as-new-with-no-await workflow would spin
	/// its loop indefinitely within one call, holding its work item's lease alive the whole time and
	/// never returning to the pump. Once this many transitions have already succeeded, the generation that
	/// requests one more is checkpointed as <see cref="WorkflowStatus.Failed"/> instead of transitioning again —
	/// that generation still exists as a real, newly-started execution (its seed history simply ends in the
	/// failure rather than a further continuation), never silently discarded, so a checkpoint's
	/// <see cref="WorkflowCheckpointRequest.NewExecution"/> can still be non-<see langword="null"/> even when this
	/// bound is what ended the chain.
	/// </remarks>
	public int MaxContinueAsNewChainLength { get; init; } = DEFAULT_MAX_CONTINUE_AS_NEW_CHAIN_LENGTH;

	/// <summary>Gets the maximum number of times a work item may be claimed before it is failed outright instead of being retried again. Defaults to ten; zero disables poisoning entirely.</summary>
	/// <remarks>
	/// Read from <see cref="WorkflowWorkItem.DequeueCount"/> — a consecutive-failure streak, not a lifetime total —
	/// so a batch that eventually checkpoints successfully resets it, and only a genuine, uninterrupted run of
	/// failures ever reaches this ceiling. See <see cref="PoisonAsync"/>.
	/// </remarks>
	public int MaxDeliveryAttempts { get; init; } = DEFAULT_MAX_DELIVERY_ATTEMPTS;

	/// <summary>Gets the hook invoked to hand a fetched work item back without processing it — a graceful-shutdown race, or an abandoned work item after processing.</summary>
	public Func<WorkflowWorkItem, Task>? ReleaseWorkItem { get; init; }

	/// <summary>Gets the hook invoked when a work item's processing fails, before <see cref="ReleaseWorkItem"/>.</summary>
	public Func<WorkflowWorkItem, Task>? AbandonWorkItem { get; init; }

	/// <summary>
	/// Gets the hook invoked periodically to extend a work item's lease while it is being processed, or
	/// <see langword="null"/> if this dispatcher's provider has no lease to renew.
	/// </summary>
	/// <remarks>
	/// Started once per dispatched batch (spanning every generation of a chained continue-as-new, not restarted
	/// per generation) and only when <see cref="WorkflowWorkItem.LockedUntilUtc"/> is finite — a provider without
	/// lease semantics signals that by leaving it at <see cref="DateTime.MaxValue"/>.
	/// The hook itself is optional, since not every provider this repo ships models a lease at all.
	/// </remarks>
	public Func<WorkflowWorkItem, CancellationToken, Task>? RenewWorkItem { get; init; }

	/// <summary>Gets the minimum delay between successive lock-renewal attempts. Defaults to 5 seconds.</summary>
	public TimeSpan MinRenewalInterval { get; init; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets the maximum delay between successive lock-renewal attempts. Defaults to 30 seconds.</summary>
	public TimeSpan MaxRenewalInterval { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets how far ahead of a work item's lock expiry a renewal is attempted. Defaults to 30 seconds.</summary>
	public TimeSpan RenewalSafetyMargin { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the function computing how many seconds to back off after a fetch failure. Defaults to always returning zero.</summary>
	public Func<Exception, int> GetFetchBackoffSeconds { get; init; } = static _ => 0;

	/// <summary>Gets the function computing how many seconds to back off after a processing failure. Defaults to always returning zero.</summary>
	public Func<Exception, int> GetProcessBackoffSeconds { get; init; } = static _ => 0;

	/// <summary>Gets the longest a single dispatch loop's own backoff delay is allowed to grow to. Defaults to one minute.</summary>
	public TimeSpan MaxBackoff { get; init; } = TimeSpan.FromMinutes(1);

	/// <summary>Gets the timeout passed to the fetch delegate on every call.</summary>
	public TimeSpan FetchTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the maximum time a graceful <see cref="StopAsync"/> waits for in-flight work to finish.</summary>
	public TimeSpan GracefulStopTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>
	/// Gets the factory used to create a DI scope for each dispatched batch's <see cref="WorkflowDefinition"/>
	/// resolution and execution, or <see langword="null"/> to resolve without a scope.
	/// </summary>
	/// <remarks>
	/// One scope spans a whole dispatched batch, including every generation of a chained continue-as-new — not
	/// one scope per generation — since a chained batch is conceptually one unit of work (native
	/// DI scoping).
	/// </remarks>
	public IServiceScopeFactory? ServiceScopeFactory { get; init; }

	/// <summary>Gets the serializer used for step/sub-workflow/event payloads. Defaults to <see cref="JsonPayloadSerializer.Default"/>.</summary>
	public IPayloadSerializer PayloadSerializer { get; init; } = JsonPayloadSerializer.Default;

	/// <summary>Gets whether external events raised while a continue-as-new is pending should be carried over into the next execution generation. Defaults to <see langword="true"/>.</summary>
	public bool CarryOverExternalEvents { get; init; } = true;

	/// <summary>Gets whether the checkpoint delegate can keep the approvals a turn opens. Defaults to <see langword="true"/>.</summary>
	/// <remarks>
	/// A worker sets it from its store: <see langword="false"/> when the store does not implement
	/// <see cref="IWorkflowApprovalStore"/>. A turn that would then open an approval fails the workflow instead, and sends
	/// nothing else that turn decided: otherwise the workflow would wait for a decision nobody could make, its timeout
	/// included. The failure is not retriable, and a rewind asks again.
	/// </remarks>
	public bool SupportsApprovals { get; init; } = true;

	/// <summary>Gets the time provider driving every marker timestamp and backoff delay. Defaults to <see cref="System.TimeProvider.System"/>.</summary>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>Gets the logger this dispatcher reports failures to. Defaults to a no-op logger.</summary>
	public ILogger Logger { get; init; } = NullLogger.Instance;

	/// <summary>Gets what keeps the entries a workflow logs, or <see langword="null"/> to keep none.</summary>
	internal WorkflowLogWriter? LogWriter { get; init; }

	/// <summary>Gets the meter this dispatcher and its pump publish metrics to. Defaults to the shared core meter.</summary>
	public Meter Meter { get; init; } = WorkflowEngineMeter.Instance;

	/// <summary>Gets the source this dispatcher's per-generation spans are started from. Defaults to the engine's shared source.</summary>
	public ActivitySource ActivitySource { get; init; } = EngineTracing.Source;

	/// <summary>Gets the instrument set for <see cref="Meter"/>, materialized on first use.</summary>
	/// <remarks><see cref="Meter"/> is <see langword="init"/>-only and therefore set after the constructor runs, so this must never be built eagerly — the same constraint that makes <see cref="BuildPump"/> and <see cref="BuildRenewalLoop"/> lazy.</remarks>
	private EngineMetrics Metrics => field ??= EngineMetrics.For(Meter);

	/// <summary>Gets a value indicating whether this dispatcher's fetch/dispatch loops are currently running.</summary>
	internal bool IsRunning => _pump?.IsRunning ?? false;

	/// <summary>Starts <see cref="DispatcherCount"/> independent fetch/dispatch loops.</summary>
	/// <param name="cancellationToken">A token to observe while acquiring the internal start lock.</param>
	/// <returns>A task that completes once every loop has been launched.</returns>
	public async Task StartAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		_pump ??= BuildPump();
		await _pump.StartAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Stops every running fetch/dispatch loop.</summary>
	/// <param name="forced"><see langword="true"/> to return immediately without waiting for in-flight work items to finish processing; <see langword="false"/> to wait up to <see cref="GracefulStopTimeout"/>.</param>
	/// <param name="cancellationToken">A token to observe while acquiring the internal stop lock and while waiting for a graceful drain.</param>
	/// <returns>A task that completes once every loop has stopped.</returns>
	public async Task StopAsync(bool forced, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		if (_pump is not null)
		{
			await _pump.StopAsync(forced, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		_pump?.Dispose();
		GC.SuppressFinalize(this);
	}

	private WorkItemPump<WorkflowWorkItem> BuildPump() => new(_name, static workItem => workItem.InstanceId, _fetch, ProcessAsync)
	{
		MaxConcurrentWorkItems = MaxConcurrentWorkItems,
		DispatcherCount = DispatcherCount,
		ReleaseWorkItem = ReleaseWorkItem,
		AbandonWorkItem = AbandonWorkItem,
		GetFetchBackoffSeconds = GetFetchBackoffSeconds,
		GetProcessBackoffSeconds = GetProcessBackoffSeconds,
		MaxBackoff = MaxBackoff,
		FetchTimeout = FetchTimeout,
		GracefulStopTimeout = GracefulStopTimeout,
		TimeProvider = TimeProvider,
		Logger = Logger,
		Meter = Meter,
	};

	/// <summary>What a scheduled step or sub-workflow called, and which retry attempt recorded it.</summary>
	private sealed record ScheduledCall(bool IsSubWorkflow, string? Name, string? Version, string? Input, int? Attempt);

	/// <summary>What preparing a run again from a task produced: why it is refused, or what its first turn commits.</summary>
	private sealed class RerunTurn
	{
		/// <summary>Gets why the request is refused, or <see langword="null"/> if it is not.</summary>
		public WorkflowRerunRefusal? Refusal { get; init; }

		/// <summary>Gets the refusal in words.</summary>
		public string Detail { get; init; } = string.Empty;

		/// <summary>Gets or sets the execution to start.</summary>
		public WorkflowNewExecution? NewExecution { get; set; }

		/// <summary>Gets the status the workflow published.</summary>
		public string? CustomStatus { get; init; }

		/// <summary>Gets the names of the events the new execution's first turn leaves it waiting for.</summary>
		public IReadOnlyList<string>? PendingEvents { get; init; }

		/// <summary>Gets what the new execution's first turn logged, or <see langword="null"/> when nothing is kept.</summary>
		public WorkflowTurnLogBuffer? Logs { get; init; }

		/// <summary>Gets the steps to queue.</summary>
		public List<WorkflowMessage> StepMessages { get; } = [];

		/// <summary>Gets the timers to queue.</summary>
		public List<WorkflowMessage> TimerMessages { get; } = [];

		/// <summary>Gets the messages for other instances.</summary>
		public List<WorkflowMessage> WorkflowMessages { get; } = [];

		/// <summary>Gets the approvals to open and close.</summary>
		public ApprovalChanges Approvals { get; } = new();

		/// <summary>Builds a refusal.</summary>
		/// <param name="refusal">Why the request is refused.</param>
		/// <param name="detail">The refusal in words.</param>
		/// <returns>The refusal.</returns>
		public static RerunTurn Refused(WorkflowRerunRefusal refusal, string detail) => new() { Refusal = refusal, Detail = detail };
	}

	/// <summary>The approvals one batch opens and closes.</summary>
	private sealed class ApprovalChanges
	{
		/// <summary>Gets the approvals to open.</summary>
		public List<WorkflowApprovalRequest> Opened { get; } = [];

		/// <summary>Gets the ids of the approvals to close without a decision.</summary>
		public List<string> Closed { get; } = [];
	}
}

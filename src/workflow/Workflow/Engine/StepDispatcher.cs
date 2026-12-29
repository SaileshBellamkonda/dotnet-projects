// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Dispatches step work items: resolves the registered <see cref="StepDefinition"/>, runs it through the
/// middleware pipeline, and turns whatever happens into the single response event the workflow will observe.
/// </summary>
/// <remarks>
/// A thin façade over <see cref="WorkItemPump{T}"/>, mirroring
/// <see cref="WorkflowDispatcher"/>'s own layering.
/// <para>
/// <strong>The exception taxonomy is an ordering, not just a set of branches</strong>, and the ordering is
/// observable to user middleware:
/// </para>
/// <list type="number">
/// <item>A generic step exception is caught <em>inside</em> <see cref="RunStepAsync"/>, the pipeline's terminal
/// stage. Middleware therefore sees a normal return, with a <see cref="StepFailedRecord"/> already stashed on the
/// context — it never observes the exception.</item>
/// <item><see cref="StepFailureException"/> propagates <em>out</em> through the whole middleware chain and is
/// caught here, so middleware can observe and even suppress it. This is the one failure a step can deliberately
/// surface to middleware.</item>
/// <item>Any other exception escaping the pipeline propagates to the caller, which abandons the work item so it
/// is retried. No response is recorded.</item>
/// <item><see cref="WorkAbortedException"/> also propagates, but means "this work was not performed" rather than
/// "this work failed" — it is logged as routine rather than as an error.</item>
/// </list>
/// <para>
/// Step resolution deliberately happens inside the terminal stage too, so an unregistered step name becomes a
/// failure the workflow can observe and handle, rather than a work item that abandons and retries forever. A published step name
/// (see <see cref="WorkflowPublishedSteps"/>) that nothing resolves is the exception: it is abandoned, for another worker to run.
/// </para>
/// </remarks>
public sealed partial class StepDispatcher : IDisposable
{
	private const int DEFAULT_MAX_CONCURRENT_WORK_ITEMS = 20;
	private const int DEFAULT_MAX_DELIVERY_ATTEMPTS = 10;

	// About a day of redeliveries with the default backoff: a rolling upgrade, during which only some workers resolve a published step, fails no run.
	private const int PUBLISHED_STEP_DELIVERY_ATTEMPTS = 300;

	private readonly string _name;
	private readonly Func<TimeSpan, CancellationToken, Task<StepWorkItem?>> _fetch;
	private readonly Func<StepWorkItem, WorkflowEvent, Task> _respond;
	private readonly RegisteredInstanceCatalog<StepDefinition> _catalog;
	private readonly DispatchPipeline _pipeline = new();
	private WorkItemPump<StepWorkItem>? _pump;
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="StepDispatcher"/> class.</summary>
	/// <param name="name">A short name identifying this dispatcher in logs.</param>
	/// <param name="fetch">Claims the next available step work item, or returns <see langword="null"/> if none is ready.</param>
	/// <param name="respond">Persists the response event produced for a dispatched work item and releases it.</param>
	/// <param name="catalog">The registered step definitions this dispatcher can resolve.</param>
	public StepDispatcher(
		string name,
		Func<TimeSpan, CancellationToken, Task<StepWorkItem?>> fetch,
		Func<StepWorkItem, WorkflowEvent, Task> respond,
		RegisteredInstanceCatalog<StepDefinition> catalog)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(fetch);
		ArgumentNullException.ThrowIfNull(respond);
		ArgumentNullException.ThrowIfNull(catalog);

		this._name = name;
		this._fetch = fetch;
		this._respond = respond;
		this._catalog = catalog;
	}

	/// <summary>Adds a middleware component every dispatch runs through.</summary>
	/// <param name="middleware">The middleware; its second parameter continues to the next component, ending in the engine's own step invocation.</param>
	/// <remarks>
	/// The first component added is the <em>outermost</em>: it runs first on the way in and last on the way out,
	/// with each later component nested inside it. Registration order is therefore also execution order.
	/// <para>
	/// User middleware only — the engine's own work happens in the terminal stage, which always runs last. The
	/// pipeline object itself stays internal: callers compose behaviour through this method, exactly as the
	/// reference exposes middleware registration on the worker rather than handing out the pipeline.
	/// </para>
	/// </remarks>
	public void Use(Func<DispatchContext, Func<Task>, Task> middleware)
	{
		ArgumentNullException.ThrowIfNull(middleware);
		_pipeline.Use(middleware);
	}

	/// <summary>Gets the maximum number of step work items processed concurrently.</summary>
	public int MaxConcurrentWorkItems { get; init; } = DEFAULT_MAX_CONCURRENT_WORK_ITEMS;

	/// <summary>Gets the number of concurrent fetch loops.</summary>
	public int DispatcherCount { get; init; } = 1;

	/// <summary>Gets the hook that renews a work item's lease, if the store supports renewal.</summary>
	public Func<StepWorkItem, CancellationToken, Task>? RenewWorkItem { get; init; }

	/// <summary>Gets the hook that abandons a work item so it can be retried.</summary>
	public Func<StepWorkItem, Task>? AbandonWorkItem { get; init; }

	/// <summary>Gets the maximum number of times a work item may be claimed before it is failed outright instead of being run again. Defaults to ten; zero disables poisoning entirely.</summary>
	/// <remarks>
	/// Read from <see cref="StepWorkItem.DequeueCount"/>; see <see cref="WorkflowDispatcher.MaxDeliveryAttempts"/> for why this is a consecutive-failure streak, not a lifetime total.
	/// A step under a published step name (see <see cref="WorkflowPublishedSteps"/>) is failed only after the larger of this and 300 claims.
	/// </remarks>
	public int MaxDeliveryAttempts { get; init; } = DEFAULT_MAX_DELIVERY_ATTEMPTS;

	/// <summary>Gets the shortest delay between lease renewals.</summary>
	public TimeSpan MinRenewalInterval { get; init; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets the longest delay between lease renewals.</summary>
	public TimeSpan MaxRenewalInterval { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets how far ahead of lease expiry a renewal is attempted.</summary>
	public TimeSpan RenewalSafetyMargin { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the scope factory used to resolve DI-scoped step instances, if any.</summary>
	/// <remarks>
	/// One scope per work item, disposed when it completes. The engine owns scope lifetime natively, which is why
	/// no deferred-instance wrapper or scoping middleware is needed.
	/// </remarks>
	public IServiceScopeFactory? ServiceScopeFactory { get; init; }

	/// <summary>Gets the serializer handed to every step through <see cref="StepRunContext.PayloadSerializer"/>. Defaults to <see cref="JsonPayloadSerializer.Default"/>.</summary>
	/// <remarks>
	/// The step's own input and result are already text by the time they reach this dispatcher, so it never
	/// serializes anything itself; it only makes the engine's configured serializer reachable from authored step code.
	/// </remarks>
	public IPayloadSerializer PayloadSerializer { get; init; } = JsonPayloadSerializer.Default;

	/// <summary>Gets the function computing how many seconds to back off after a fetch failure.</summary>
	/// <remarks>
	/// Defaults to no delay, which is only right when claiming cannot fail. Against a real store it must be
	/// wired, or a store that is down turns the fetch loop into a hot loop hammering it.
	/// </remarks>
	public Func<Exception, int> GetFetchBackoffSeconds { get; init; } = static _ => 0;

	/// <summary>Gets the function computing how many seconds to back off after a processing failure.</summary>
	/// <remarks>Defaults to no delay, for the reason given on <see cref="GetFetchBackoffSeconds"/>.</remarks>
	public Func<Exception, int> GetProcessBackoffSeconds { get; init; } = static _ => 0;

	/// <summary>Gets the longest a single dispatch loop's own backoff delay is allowed to grow to. Defaults to one minute.</summary>
	public TimeSpan MaxBackoff { get; init; } = TimeSpan.FromMinutes(1);

	/// <summary>Gets the timeout passed to the fetch delegate on every call.</summary>
	public TimeSpan FetchTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the maximum time a graceful stop waits for in-flight steps to finish.</summary>
	public TimeSpan GracefulStopTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the time provider driving renewal and backoff delays.</summary>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>Gets the logger this dispatcher writes to.</summary>
	public ILogger Logger { get; init; } = NullLogger.Instance;

	/// <summary>Gets what keeps the entries logged while a step runs, or <see langword="null"/> to keep none.</summary>
	internal WorkflowLogWriter? LogWriter { get; init; }

	/// <summary>Gets the meter this dispatcher and its pump publish metrics to. Defaults to the shared core meter.</summary>
	public Meter Meter { get; init; } = WorkflowEngineMeter.Instance;

	/// <summary>Gets the source this dispatcher's per-step spans are started from. Defaults to the engine's shared source.</summary>
	public ActivitySource ActivitySource { get; init; } = EngineTracing.Source;

	/// <summary>Gets the instrument set for <see cref="Meter"/>, materialized on first use.</summary>
	/// <remarks><see cref="Meter"/> is <see langword="init"/>-only and therefore set after the constructor runs, so this must never be built eagerly — the same constraint that makes <see cref="BuildPump"/> lazy.</remarks>
	private EngineMetrics Metrics => field ??= EngineMetrics.For(Meter);

	/// <summary>Gets a value indicating whether this dispatcher's fetch/dispatch loops are currently running.</summary>
	internal bool IsRunning => _pump?.IsRunning ?? false;

	/// <summary>Starts fetching and dispatching step work items.</summary>
	/// <param name="cancellationToken">A token observed while starting.</param>
	/// <returns>A task that completes once the dispatch loops are running.</returns>
	/// <remarks>
	/// The pump is built once and reused across a stop/start cycle. Building a fresh one per start would orphan
	/// the previous pump: its dispatch loops would keep running against a semaphore and shutdown token nothing
	/// held a reference to any more, and <see cref="Dispose"/> would only ever reach the newest one.
	/// </remarks>
	public async Task StartAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		_pump ??= BuildPump();
		await _pump.StartAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Stops dispatching.</summary>
	/// <param name="forced">When <see langword="true"/>, stops without waiting for in-flight work to drain.</param>
	/// <param name="cancellationToken">A token observed while stopping.</param>
	/// <returns>A task that completes once dispatching has stopped.</returns>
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

	private WorkItemPump<StepWorkItem> BuildPump() => new(_name, static item => item.Id, _fetch, ProcessAsync)
	{
		MaxConcurrentWorkItems = MaxConcurrentWorkItems,
		DispatcherCount = DispatcherCount,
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
}

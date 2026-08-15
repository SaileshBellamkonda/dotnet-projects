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
/// failure the workflow can observe and handle, rather than a work item that abandons and retries forever.
/// </para>
/// </remarks>
public sealed class StepDispatcher : IDisposable
{
	private const int DEFAULT_MAX_CONCURRENT_WORK_ITEMS = 20;
	private const int DEFAULT_MAX_DELIVERY_ATTEMPTS = 10;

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
	/// <remarks>Read from <see cref="StepWorkItem.DequeueCount"/> — see <see cref="WorkflowDispatcher.MaxDeliveryAttempts"/> for why this is a consecutive-failure streak, not a lifetime total.</remarks>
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

	/// <summary>
	/// Dispatches one work item and returns the response event the workflow will observe.
	/// </summary>
	/// <param name="workItem">The claimed step work item.</param>
	/// <param name="cancellationToken">
	/// Observed by <see cref="StepRunContext.CancellationToken"/>, cancelled on a lost lease or a pump abort when
	/// dispatched through the pump; defaults to <see cref="CancellationToken.None"/> for a direct call, e.g. a test.
	/// </param>
	/// <returns>A task completing with the response event — a <see cref="StepCompletedRecord"/> or a <see cref="StepFailedRecord"/>.</returns>
	/// <remarks>
	/// Internal rather than private so the exception taxonomy can be proven directly, without standing up a pump
	/// and racing its fetch loop.
	/// </remarks>
	internal async Task<WorkflowEvent> DispatchAsync(StepWorkItem workItem, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(workItem);

		StepScheduledRecord scheduled = workItem.Message.Event as StepScheduledRecord
			?? throw new InvalidOperationException(
				$"Step work item '{workItem.Id}' carries a '{workItem.Message.Event.GetType().Name}' rather than a {nameof(StepScheduledRecord)}.");

		using IServiceScope? scope = ServiceScopeFactory?.CreateScope();

		// Declared after the scope, so it closes first: what disposing the step's services logs is not the step's.
		using WorkflowLogScope? capture = OpenCapture(workItem.Message.Instance, scheduled);
		DispatchContext context = new();
		context.SetProperty(workItem);
		context.SetProperty(scheduled);
		if (scope?.ServiceProvider is { } scopedProvider)
		{
			// The explicit type argument matters: DispatchContext keys properties by typeof(T).FullName, so letting
			// it infer the concrete DI container type would store this under the wrong key -- middleware reads it
			// back as IServiceProvider (see IWorkflowWorkerBuilder's remarks on DispatchContext).
			context.SetProperty<IServiceProvider>(scopedProvider);
		}

		// Threaded into the terminal stage rather than inferred from the returned event, because the return alone
		// cannot tell an unregistered step from a step that threw (both are a StepFailedRecord) nor a middleware
		// short-circuit from a genuine empty completion. Seeded pessimistically: every path that leaves without a
		// response — an aborted work item, an exception escaping the pipeline — is an abort, and the finally below
		// is the only code guaranteed to run on those paths.
		StepDispatchOutcome outcome = new(scheduled.Name);
		long startedAt = TimeProvider.GetTimestamp();

		// Server: this is the worker side of a scheduling request made in another process, and the workflow that
		// scheduled it does not block on it. Parented from what the scheduling turn persisted, never from the
		// ambient activity — see EngineTracing.StartRooted for why that distinction is not academic here.
		using Activity? activity = EngineTracing.StartRooted(
			ActivitySource,
			EngineTracing.SpanName(EngineTracing.STEP_SPAN, scheduled.Name),
			ActivityKind.Server,
			EngineTracing.ParseContext(scheduled.TraceParent, scheduled.TraceState));

		activity?.SetTag(EngineMetrics.STEP_NAME_TAG, scheduled.Name);
		activity?.SetTag(EngineTracing.INSTANCE_ID_ATTRIBUTE, workItem.Message.Instance.InstanceId);
		activity?.SetTag(EngineTracing.EXECUTION_ID_ATTRIBUTE, workItem.Message.Instance.ExecutionId);
		activity?.SetTag(EngineTracing.TASK_ID_ATTRIBUTE, scheduled.EventId);

		try
		{
			try
			{
				await _pipeline.RunAsync(context, ctx => RunStepAsync(ctx, workItem, scheduled, scope?.ServiceProvider, outcome, activity, cancellationToken)).ConfigureAwait(false);
			}
			catch (StepFailureException exception)
			{
				// Branch 2: the only step failure that travels through the middleware chain. Its own FailureDetails
				// are reported verbatim — deriving them again would flatten what the step deliberately described.
				outcome.Result = EngineMetrics.STEP_DECLARED_FAILURE;
				EngineLog.StepDeclaredFailure(Logger, _name, scheduled.Name, exception);
				activity?.AddException(exception);
				FailureDetails declaredFailure = exception.FailureDetails ?? FailureDetails.FromException(exception);
				activity?.SetTag(EngineTracing.FAILURE_CATEGORY_ATTRIBUTE, declaredFailure.Category.ToString());
				return new StepFailedRecord
				{
					EventId = -1,
					TaskScheduledId = scheduled.EventId,
					Reason = exception.Message,
					FailureDetails = declaredFailure,
				};
			}
			catch (Exception exception) when (!exception.IsFatal())
			{
				// Everything RunStepAsync's own catches deliberately leave uncaught (WorkAbortedException — a
				// non-failure abort, not a failure — and anything a user middleware component itself throws): the
				// finally below already flips this span to Error status for any of these, but without this the span
				// would carry no record of WHICH exception caused it. Rethrown unchanged — this only adds a diagnostic
				// event, it must never change what the caller observes.
				activity?.AddException(exception);
				throw;
			}

			// A middleware component may short-circuit without calling through, leaving no response at all. The
			// reference defaults that to a successful, empty completion rather than treating it as an error — but
			// it is counted separately, since a middleware silently swallowing every step in a deployment must not
			// look like a deployment where every step succeeds.
			WorkflowEvent? response = context.GetProperty<WorkflowEvent>();
			if (response is null)
			{
				outcome.Result = EngineMetrics.STEP_SHORT_CIRCUITED;
				return new StepCompletedRecord { EventId = -1, TaskScheduledId = scheduled.EventId, Result = null };
			}

			return response;
		}
		finally
		{
			// The span was named before resolution could be attempted, so an unregistered step would otherwise
			// carry a free-form caller string as its name. Rewriting the display name is the only correction
			// available once a span has started, and it keeps the same bound the metric name tag has.
			if (activity is not null && string.Equals(outcome.Name, EngineMetrics.UNRESOLVED_NAME, StringComparison.Ordinal))
			{
				activity.DisplayName = EngineTracing.SpanName(EngineTracing.STEP_SPAN, EngineMetrics.UNRESOLVED_NAME);
			}

			activity?.SetTag(EngineMetrics.OUTCOME_TAG, outcome.Result);
			if (outcome.Result is not EngineMetrics.STEP_COMPLETED and not EngineMetrics.STEP_SHORT_CIRCUITED)
			{
				activity?.SetStatus(ActivityStatusCode.Error, outcome.Result);
			}

			Metrics.RecordStep(outcome.Name, outcome.Result, TimeProvider.GetElapsedTime(startedAt));
		}
	}

	/// <summary>Keeps what is logged while a step runs, its middleware and the engine's own report of a failure included.</summary>
	/// <returns>The open capture, or <see langword="null"/> when nothing is kept.</returns>
	private WorkflowLogScope? OpenCapture(WorkflowInstanceId instance, StepScheduledRecord scheduled)
	{
		if (LogWriter is not { } writer || instance.ExecutionId is not { } executionId)
		{
			return null;
		}

		string instanceId = instance.InstanceId;
		return WorkflowLogScope.Open(
			entry => writer.Write(instanceId, executionId, entry),
			writer.MaxEntryBytes,
			TimeProvider,
			scheduled.EventId,
			scheduled.Name);
	}

	/// <summary>The pipeline's terminal stage: resolve the step, run it, and stash the response.</summary>
	/// <remarks>
	/// Takes <paramref name="activity"/> as an explicit parameter rather than reading <see cref="Activity.Current"/>:
	/// this codebase deliberately threads span references through rather than relying on ambient flow surviving
	/// wherever a future change might introduce a detached continuation.
	/// </remarks>
	private async Task RunStepAsync(DispatchContext context, StepWorkItem workItem, StepScheduledRecord scheduled, IServiceProvider? serviceProvider, StepDispatchOutcome outcome, Activity? activity, CancellationToken cancellationToken)
	{
		StepDefinition step;
		try
		{
			// Resolution lives here, inside the pipeline, so an unregistered name is a failure the workflow can
			// observe and handle rather than a work item that abandons and retries forever.
			step = _catalog.CreateInstance(scheduled.Name, scheduled.Version, serviceProvider);
		}
		catch (Exception exception) when (exception is not StepFailureException and not WorkAbortedException && !exception.IsFatal())
		{
			// The name is dropped from the metric here, and only here: an unresolvable name is whatever string the
			// workflow asked for, and this is the one branch whose work item is retried forever — so tagging it
			// verbatim would mint a permanent new time series that never stops receiving points.
			outcome.Name = EngineMetrics.UNRESOLVED_NAME;
			outcome.Result = EngineMetrics.STEP_UNRESOLVED;
			EngineLog.StepUnresolved(Logger, _name, scheduled.Name, workItem.Id, exception);
			activity?.AddException(exception);
			FailureDetails unresolvedFailure = FailureDetails.FromException(exception);
			activity?.SetTag(EngineTracing.FAILURE_CATEGORY_ATTRIBUTE, unresolvedFailure.Category.ToString());
			context.SetProperty<WorkflowEvent>(new StepFailedRecord
			{
				EventId = -1,
				TaskScheduledId = scheduled.EventId,
				Reason = $"Step '{scheduled.Name}' (version '{scheduled.Version ?? string.Empty}') is not registered with dispatcher '{_name}'.",
				FailureDetails = unresolvedFailure,
			});
			return;
		}

		// A timeout is layered ON the abort token, never in place of it: whichever fires first still wins its own
		// branch below, since the abort token itself is untouched by the timeout source's own cancellation.
		using CancellationTokenSource? timeoutSource = scheduled.AttemptTimeout is { } attemptTimeout
			? new CancellationTokenSource(attemptTimeout, TimeProvider)
			: null;
		using CancellationTokenSource? combined = timeoutSource is not null
			? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token)
			: null;

		StepRunContext runContext = new() { Instance = workItem.Message.Instance, CancellationToken = combined?.Token ?? cancellationToken, PayloadSerializer = PayloadSerializer };

		try
		{
			string? result = await step.Run(runContext, scheduled.Input).ConfigureAwait(false);
			outcome.Result = EngineMetrics.STEP_COMPLETED;
			context.SetProperty<WorkflowEvent>(new StepCompletedRecord
			{
				EventId = -1,
				TaskScheduledId = scheduled.EventId,
				Result = result,
			});
		}
		catch (OperationCanceledException exception) when (timeoutSource is not null && timeoutSource.IsCancellationRequested)
		{
			// The attempt timeout fired -- unlike an abort, this is a genuine, retriable step failure the workflow
			// can observe (StepFailedRecord), not a silent abandon-and-retry with no record at all.
			outcome.Result = EngineMetrics.STEP_TIMED_OUT;
			EngineLog.StepTimedOut(Logger, _name, scheduled.Name, workItem.Id, scheduled.AttemptTimeout!.Value);
			StepTimeoutException timeoutException = new($"Step '{scheduled.Name}' exceeded its {scheduled.AttemptTimeout} attempt timeout.", exception);
			activity?.AddException(timeoutException);
			FailureDetails timeoutFailure = FailureDetails.FromException(timeoutException);
			activity?.SetTag(EngineTracing.FAILURE_CATEGORY_ATTRIBUTE, timeoutFailure.Category.ToString());
			context.SetProperty<WorkflowEvent>(new StepFailedRecord
			{
				EventId = -1,
				TaskScheduledId = scheduled.EventId,
				Reason = timeoutException.Message,
				FailureDetails = timeoutFailure,
			});
		}
		catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
		{
			// Told to stop (a lost lease or a pump abort), not a step failure: rethrown as WorkAbortedException so
			// DispatchAsync's own catch lets it propagate rather than recording a fabricated StepFailedRecord the
			// workflow would otherwise observe as a genuine failure for work that was never actually finished.
			throw new WorkAbortedException($"Step '{scheduled.Name}' was aborted before it finished.", exception);
		}
		catch (Exception exception) when (exception is not StepFailureException and not WorkAbortedException && !exception.IsFatal())
		{
			// Branch 1: caught INSIDE the terminal stage, so middleware sees a normal return with the failure
			// already recorded. Moving this catch outside the pipeline would silently change what every
			// middleware component observes.
			outcome.Result = EngineMetrics.STEP_FAILED;
			EngineLog.StepUnhandledException(Logger, _name, scheduled.Name, exception);
			activity?.AddException(exception);
			FailureDetails unhandledFailure = FailureDetails.FromException(exception);
			activity?.SetTag(EngineTracing.FAILURE_CATEGORY_ATTRIBUTE, unhandledFailure.Category.ToString());
			context.SetProperty<WorkflowEvent>(new StepFailedRecord
			{
				EventId = -1,
				TaskScheduledId = scheduled.EventId,
				Reason = exception.Message,
				FailureDetails = unhandledFailure,
			});
		}
	}

	/// <summary>Carries what a dispatch turned out to be, from wherever that becomes known back to the one place it is recorded.</summary>
	/// <remarks>A mutable holder rather than a return value: the terminal stage's signature is fixed by the pipeline, which awaits a plain <see cref="Task"/>.</remarks>
	private sealed class StepDispatchOutcome(string name)
	{
		/// <summary>Gets or sets the step name to tag with — the scheduled name, replaced by a sentinel if it turns out not to be registered.</summary>
		public string Name { get; set; } = name;

		/// <summary>Gets or sets how the dispatch ended, defaulting to "no response was produced".</summary>
		public string Result { get; set; } = EngineMetrics.STEP_ABORTED;
	}

	/// <summary>Builds a non-retriable <see cref="StepFailedRecord"/> for a step that exceeded <see cref="MaxDeliveryAttempts"/>, without ever running it.</summary>
	private StepFailedRecord BuildPoisonResponse(StepWorkItem workItem)
	{
		StepScheduledRecord? scheduled = workItem.Message.Event as StepScheduledRecord;
		string stepName = scheduled?.Name ?? EngineMetrics.UNRESOLVED_NAME;

		PoisonedWorkItemException poisonException = new(
			$"Step '{stepName}' exceeded its maximum of {MaxDeliveryAttempts} delivery attempts and was failed outright rather than run again.");

		FailureDetails failureDetails = new(
			errorType: poisonException.GetType().FullName!,
			errorMessage: poisonException.Message,
			isNonRetriable: true,
			properties: new Dictionary<string, string>(StringComparer.Ordinal)
			{
				["attempts"] = workItem.DequeueCount.ToString(CultureInfo.InvariantCulture),
			});

		Metrics.WorkItemPoisoned(_name);
		EngineLog.StepPoisoned(Logger, _name, stepName, workItem.Id, workItem.DequeueCount);

		return new StepFailedRecord
		{
			EventId = -1,
			TaskScheduledId = scheduled?.EventId ?? -1,
			Reason = poisonException.Message,
			FailureDetails = failureDetails,
		};
	}

	private async Task ProcessAsync(StepWorkItem workItem, CancellationToken abortToken)
	{
		StepScheduledRecord? step = workItem.Message.Event as StepScheduledRecord;
		using IDisposable? dispatchScope = Logger.DispatchScope(workItem.Message.Instance.InstanceId, workItem.Message.Instance.ExecutionId, step?.EventId, step?.Name);

		// Checked before DispatchAsync ever runs the pipeline — a step that has already been claimed this many
		// times is failed outright instead of being given one more attempt, mirroring WorkflowDispatcher's own
		// crash-loop gate. No lease renewal is started for this path: the response below completes immediately.
		if (MaxDeliveryAttempts > 0 && workItem.DequeueCount > MaxDeliveryAttempts)
		{
			await _respond(workItem, BuildPoisonResponse(workItem)).ConfigureAwait(false);
			return;
		}

		using CancellationTokenSource renewCancellation = new();

		// Unlike WorkflowDispatcher, a lease lost here does not need to be distinguished from a pump abort by the
		// exception type that comes back out: both simply mean "this step was not performed," which is exactly
		// what WorkAbortedException (RunStepAsync's own catch, below) already models — so one combined token is
		// enough, with no separate lease-lost source to tell the two apart afterward.
		using CancellationTokenSource leaseLostSource = new();
		using CancellationTokenSource combined = CancellationTokenSource.CreateLinkedTokenSource(abortToken, leaseLostSource.Token);

		LockRenewalLoop renewalLoop = new(_name, TimeProvider, Logger)
		{
			MinInterval = MinRenewalInterval,
			MaxInterval = MaxRenewalInterval,
			SafetyMargin = RenewalSafetyMargin,
			Metrics = Metrics,
		};

		Task? renewTask = renewalLoop.StartIfNeeded(
			() => workItem.LockedUntilUtc,
			workItem.Id,
			RenewWorkItem is null ? null : ct => RenewWorkItem(workItem, ct),
			renewCancellation.Token,
			onLeaseLost: leaseLostSource.Cancel);

		try
		{
			WorkflowEvent response = await DispatchAsync(workItem, combined.Token).ConfigureAwait(false);
			await _respond(workItem, response).ConfigureAwait(false);
		}
		catch (WorkAbortedException exception)
		{
			// Branch 4: the work was not performed, so no response is recorded and the lease simply lapses.
			// Counted here rather than in the pump: swallowing the exception is what makes the pump take its
			// success path, so a pump-side counter alone would never see a single WorkAborted step abandon. The two
			// sites are mutually exclusive by construction — the pump only abandons what this catch let escape.
			Metrics.WorkItemAbandoned(_name);
			EngineLog.StepWorkAbandoned(Logger, _name, workItem.Id, exception.Message);
			if (AbandonWorkItem is not null)
			{
				await AbandonWorkItem(workItem).ConfigureAwait(false);
			}
		}
		finally
		{
			if (renewTask is not null)
			{
				await renewCancellation.CancelAsync().ConfigureAwait(false);
				try
				{
					await renewTask.ConfigureAwait(false);
				}
				catch (Exception exception) when (!exception.IsFatal())
				{
					EngineLog.StepRenewalStopFailed(Logger, _name, workItem.Id, exception);
				}
			}
		}
	}
}

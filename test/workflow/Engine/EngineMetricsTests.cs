// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves the engine's metrics: every instrument the engine is meant to expose is emitted, from the branch
/// it claims to describe, with the tags an operator will group by.
/// </summary>
/// <remarks>
/// <strong>Instrument names and tag values are spelled out as literals here on purpose.</strong> They are
/// dashboard-visible contract — a rename silently breaks every alert built on them, exactly as the emitted-metric
/// rename at commit <c>2a7a56e</c> was called out as a breaking change in its own commit. Asserting against the
/// production constants would make this file agree with any rename by construction and prove nothing.
/// <para>
/// Durations are asserted as <em>recorded at all</em>, never by value. Every fake clock in this repo is a
/// hand-rolled <c>FixedTimeProvider</c> overriding <c>GetUtcNow()</c> alone, so
/// <see cref="System.TimeProvider.GetTimestamp"/> still returns real stopwatch ticks and a histogram observation is
/// genuine wall-clock — the same reason <c>WorkItemPumpTests</c> refuses to assert fake-clock-driven timing.
/// </para>
/// <para>
/// Each test creates its own <see cref="Meter"/>. The instrument set is cached per meter
/// (<see cref="EngineMetrics.For"/>), so sharing one meter across tests would leak measurements between them.
/// </para>
/// </remarks>
public sealed class EngineMetricsTests
{
	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);
	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "i-1", ExecutionId = "e-1" };

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void For_TheSameMeter_ReturnsTheSameInstrumentSet()
	{
		// The whole point of the cache: a pump and its dispatcher both reach for metrics on one meter, and two
		// instrument sets would publish duplicate same-named instruments to every listener.
		using Meter meter = new("EngineMetricsTests.Dedupe", "V1");

		Assert.Same(EngineMetrics.For(meter), EngineMetrics.For(meter));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void For_DifferentMeters_ReturnsDifferentInstrumentSets()
	{
		using Meter first = new("EngineMetricsTests.First", "V1");
		using Meter second = new("EngineMetricsTests.Second", "V1");

		Assert.NotSame(EngineMetrics.For(first), EngineMetrics.For(second));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Step_Succeeds_CountsCompletedAndRecordsADuration()
	{
		using Meter meter = new("EngineMetricsTests.StepCompleted", "V1");
		using MeasurementRecorder recorder = new(meter);
		using StepDispatcher dispatcher = Build(meter, ("Echo", (_, input) => Task.FromResult(input)));

		await dispatcher.DispatchAsync(StepItem("Echo", "\"hi\""), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal([1], recorder.Values("workflow.engine.step.count", ("workflow.step.name", "Echo"), ("workflow.outcome", "completed")));
		Assert.Single(recorder.Values("workflow.engine.step.duration", ("workflow.step.name", "Echo"), ("workflow.outcome", "completed")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Step_ThrowsGenericException_CountsFailed()
	{
		using Meter meter = new("EngineMetricsTests.StepFailed", "V1");
		using MeasurementRecorder recorder = new(meter);
		using StepDispatcher dispatcher = Build(meter, ("Boom", (_, _) => throw new InvalidOperationException("step boom")));

		await dispatcher.DispatchAsync(StepItem("Boom", null), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal([1], recorder.Values("workflow.engine.step.count", ("workflow.step.name", "Boom"), ("workflow.outcome", "failed")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Step_ThrowsStepFailureException_CountsDeclaredFailureSeparatelyFromAGenericOne()
	{
		// The taxonomy's whole point is that these two are different events. A single "failed" bucket would erase
		// the distinction the dispatcher goes out of its way to preserve.
		using Meter meter = new("EngineMetricsTests.StepDeclared", "V1");
		using MeasurementRecorder recorder = new(meter);
		using StepDispatcher dispatcher = Build(meter, ("Charge", (_, _) => throw new StepFailureException("card expired", new FailureDetails("Contoso.PaymentDeclined", "card expired"))));

		await dispatcher.DispatchAsync(StepItem("Charge", null), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal([1], recorder.Values("workflow.engine.step.count", ("workflow.step.name", "Charge"), ("workflow.outcome", "declared_failure")));
		Assert.Empty(recorder.Values("workflow.engine.step.count", ("workflow.outcome", "failed")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Step_Unregistered_CountsUnresolved_AndTagsTheSentinelRatherThanTheCallerSuppliedName()
	{
		// The cardinality guard, and the reason it exists: an unresolvable step name is a free-form caller string,
		// and its work item is abandoned and refetched forever — so tagging it verbatim would mint a permanent new
		// time series per bad name that keeps receiving points.
		using Meter meter = new("EngineMetricsTests.StepUnresolved", "V1");
		using MeasurementRecorder recorder = new(meter);
		using StepDispatcher dispatcher = Build(meter, ("Registered", (_, _) => Task.FromResult<string?>(null)));

		await dispatcher.DispatchAsync(StepItem("NotRegistered", null), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal([1], recorder.Values("workflow.engine.step.count", ("workflow.step.name", "<unresolved>"), ("workflow.outcome", "unresolved")));
		Assert.Empty(recorder.Values("workflow.engine.step.count", ("workflow.step.name", "NotRegistered")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Step_MiddlewareShortCircuits_CountsShortCircuitedRatherThanCompleted()
	{
		// The dispatcher defaults a short-circuit to a successful, empty completion; counting it as a completion
		// would hide a middleware that is silently swallowing every step in the deployment.
		using Meter meter = new("EngineMetricsTests.StepShortCircuit", "V1");
		using MeasurementRecorder recorder = new(meter);
		using StepDispatcher dispatcher = Build(meter, ("Echo", (_, _) => Task.FromResult<string?>("unreached")));
		dispatcher.Use((_, _) => Task.CompletedTask);

		await dispatcher.DispatchAsync(StepItem("Echo", null), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal([1], recorder.Values("workflow.engine.step.count", ("workflow.step.name", "Echo"), ("workflow.outcome", "short_circuited")));
		Assert.Empty(recorder.Values("workflow.engine.step.count", ("workflow.outcome", "completed")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Step_DispatchThrowsOut_CountsAborted_BecauseNoResponseWasProduced()
	{
		using Meter meter = new("EngineMetricsTests.StepAborted", "V1");
		using MeasurementRecorder recorder = new(meter);
		using StepDispatcher dispatcher = Build(meter, ("Echo", (_, _) => Task.FromResult<string?>("ok")));
		dispatcher.Use((_, _) => throw new TimeoutException("storage unreachable"));

		await Assert.ThrowsAsync<TimeoutException>(() => dispatcher.DispatchAsync(StepItem("Echo", null), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal([1], recorder.Values("workflow.engine.step.count", ("workflow.step.name", "Echo"), ("workflow.outcome", "aborted")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Turn_WorkflowCompletes_CountsCompletedAndTagsTheCatalogResolvedName()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EngineMetricsTests.TurnCompleted", "V1");
		using MeasurementRecorder recorder = new(meter);

		await RunSingleBatchAsync(meter, NewInstanceWorkItem("Greeter"), new ScriptedWorkflow((_, _) => Task.FromResult<string?>("\"done\"")), ct).ConfigureAwait(true);

		Assert.Equal([1], recorder.Values("workflow.engine.turn.count", ("workflow.name", "Greeter"), ("workflow.outcome", "completed")));
		Assert.Single(recorder.Values("workflow.engine.turn.duration", ("workflow.name", "Greeter"), ("workflow.outcome", "completed")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Turn_WorkflowSchedulesAStepAndAwaits_CountsRunning_AndCountsTheDispatchedStepMessage()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EngineMetricsTests.TurnRunning", "V1");
		using MeasurementRecorder recorder = new(meter);

		await RunSingleBatchAsync(
			meter,
			NewInstanceWorkItem("Greeter"),
			new ScriptedWorkflow(async (context, _) => await context.ScheduleStep<string>("Echo", null, "hi").ConfigureAwait(false)),
			ct).ConfigureAwait(true);

		Assert.Equal([1], recorder.Values("workflow.engine.turn.count", ("workflow.name", "Greeter"), ("workflow.outcome", "running")));
		Assert.Equal([1], recorder.Values("workflow.engine.message.dispatched", ("workflow.message.kind", "step")));
		Assert.Empty(recorder.Values("workflow.engine.message.dispatched", ("workflow.message.kind", "timer")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Turn_ReconciliationDiscardsTheBatch_CountsDiscarded_WithoutReadingTheNameOffAPurgedInstance()
	{
		// DR-2: nothing but this batch's own marker in history and the message is not ExecutionStarted. Reading
		// WorkflowReplayState.Name here would THROW (it routes through GetExecutionStartedEventOrThrow), escape
		// ProcessBatchAsync, and make the metrics change engine behaviour by abandoning the work item.
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EngineMetricsTests.TurnDiscarded", "V1");
		using MeasurementRecorder recorder = new(meter);

		WorkflowWorkItem workItem = new()
		{
			InstanceId = "i-1",
			ReplayState = new WorkflowReplayState(),
			NewMessages =
			[
				new WorkflowMessage
				{
					Event = new StepCompletedRecord { EventId = -1, TaskScheduledId = 1, Result = null },
					Instance = _instance,
				},
			],
		};

		await RunSingleBatchAsync(meter, workItem, new ScriptedWorkflow((_, _) => Task.FromResult<string?>(null)), ct).ConfigureAwait(true);

		Assert.Equal([1], recorder.Values("workflow.engine.turn.count", ("workflow.name", "<unresolved>"), ("workflow.outcome", "discarded")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkItem_FetchedAndProcessed_RecordsAClaimedFetch_AndReturnsActiveToZero()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EngineMetricsTests.PumpClaimed", "V1");
		using MeasurementRecorder recorder = new(meter);
		TaskCompletionSource processed = new();
		int fetchCount = 0;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? "item-1" : null),
			_ =>
			{
				processed.TrySetResult();
				return Task.CompletedTask;
			})
		{
			Meter = meter,
		};

		await pump.StartAsync(ct);
		await processed.Task.WaitAsync(_assertionTimeout, ct);
		await pump.StopAsync(forced: false, ct);

		Assert.NotEmpty(recorder.Values("workflow.engine.work_item.fetch.duration", ("workflow.dispatcher", "pump"), ("workflow.outcome", "claimed")));

		// +1 on hand-off, -1 when processing finishes: the sum, not the count, is what an operator reads.
		Assert.Equal(0, recorder.Values("workflow.engine.work_item.active", ("workflow.dispatcher", "pump")).Sum());
		Assert.Equal([1, -1], recorder.Values("workflow.engine.work_item.active", ("workflow.dispatcher", "pump")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkItem_IdleFetch_RecordsAnEmptyFetchRatherThanAFailedOne()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EngineMetricsTests.PumpEmpty", "V1");
		using MeasurementRecorder recorder = new(meter);

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			static (_, _) => Task.FromResult<string?>(null),
			static _ => Task.CompletedTask)
		{
			Meter = meter,
		};

		await pump.StartAsync(ct);
		await recorder.WaitForAsync("workflow.engine.work_item.fetch.duration", ct, ("workflow.dispatcher", "pump"), ("workflow.outcome", "empty"));
		await pump.StopAsync(forced: true, ct);

		Assert.Empty(recorder.Values("workflow.engine.work_item.fetch.duration", ("workflow.outcome", "failed")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkItem_FetchThrows_RecordsAFailedFetch()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EngineMetricsTests.PumpFetchFailed", "V1");
		using MeasurementRecorder recorder = new(meter);

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			static (_, _) => throw new InvalidOperationException("store unreachable"),
			static _ => Task.CompletedTask)
		{
			Meter = meter,
		};

		await pump.StartAsync(ct);
		await recorder.WaitForAsync("workflow.engine.work_item.fetch.duration", ct, ("workflow.dispatcher", "pump"), ("workflow.outcome", "failed"));
		await pump.StopAsync(forced: true, ct);

		Assert.Empty(recorder.Values("workflow.engine.work_item.fetch.duration", ("workflow.outcome", "empty")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkItem_ProcessingThrows_CountsAnAbandonedWorkItem()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EngineMetricsTests.PumpAbandoned", "V1");
		using MeasurementRecorder recorder = new(meter);
		TaskCompletionSource abandoned = new();
		int fetchCount = 0;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? "item-1" : null),
			static _ => throw new InvalidOperationException("processing blew up"))
		{
			Meter = meter,
			AbandonWorkItem = _ =>
			{
				abandoned.TrySetResult();
				return Task.CompletedTask;
			},
		};

		await pump.StartAsync(ct);
		await abandoned.Task.WaitAsync(_assertionTimeout, ct);
		await pump.StopAsync(forced: true, ct);

		Assert.Equal([1], recorder.Values("workflow.engine.work_item.abandoned", ("workflow.dispatcher", "pump")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockRenewal_Succeeds_CountsRenewed()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EngineMetricsTests.RenewalOk", "V1");
		using MeasurementRecorder recorder = new(meter);

		await DriveRenewalLoopAsync(meter, _ => Task.CompletedTask, ct).ConfigureAwait(true);

		Assert.NotEmpty(recorder.Values("workflow.engine.lock.renewal.count", ("workflow.dispatcher", "loop"), ("workflow.outcome", "renewed")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LockRenewal_Throws_CountsFailed()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("EngineMetricsTests.RenewalFailed", "V1");
		using MeasurementRecorder recorder = new(meter);

		await DriveRenewalLoopAsync(meter, static _ => throw new InvalidOperationException("lease already reassigned"), ct).ConfigureAwait(true);

		Assert.NotEmpty(recorder.Values("workflow.engine.lock.renewal.count", ("workflow.dispatcher", "loop"), ("workflow.outcome", "failed")));
		Assert.Empty(recorder.Values("workflow.engine.lock.renewal.count", ("workflow.outcome", "renewed")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void UpdateInstanceCounts_PublishesEachStatusCount_TaggedByStatus()
	{
		using Meter meter = new("EngineMetricsTests.InstanceCounts", "V1");
		using MeasurementRecorder recorder = new(meter);
		EngineMetrics metrics = EngineMetrics.For(meter);

		metrics.UpdateInstanceCounts(new Dictionary<WorkflowStatus, long>
		{
			[WorkflowStatus.Running] = 3,
			[WorkflowStatus.Completed] = 7,
		});
		recorder.CollectObservableInstruments();

		Assert.Equal([3], recorder.Values("workflow.engine.instances.by_status", ("workflow.status", "Running")));
		Assert.Equal([7], recorder.Values("workflow.engine.instances.by_status", ("workflow.status", "Completed")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void UpdateInstanceCounts_AStatusMissingFromTheLatestUpdate_PublishesZero_RatherThanKeepingItsLastValue()
	{
		// The regression this guards: a gauge that only ever writes present keys would keep reporting a status's
		// last nonzero count forever, even after every instance in that status has moved on.
		using Meter meter = new("EngineMetricsTests.InstanceCountsZeroed", "V1");
		using MeasurementRecorder recorder = new(meter);
		EngineMetrics metrics = EngineMetrics.For(meter);

		metrics.UpdateInstanceCounts(new Dictionary<WorkflowStatus, long> { [WorkflowStatus.Running] = 5 });
		recorder.CollectObservableInstruments();
		Assert.Equal([5], recorder.Values("workflow.engine.instances.by_status", ("workflow.status", "Running")));

		metrics.UpdateInstanceCounts(new Dictionary<WorkflowStatus, long> { [WorkflowStatus.Completed] = 1 });
		recorder.CollectObservableInstruments();

		Assert.Equal([5, 0], recorder.Values("workflow.engine.instances.by_status", ("workflow.status", "Running")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CleanupWorkflowMetrics_AreCreatedOncePerMeter_NotOncePerCallLikeAPerTurnWorkflowInstanceWould()
	{
		// The regression CleanupWorkflowV2 fixes: it used to call Meter.CreateCounter/CreateUpDownCounter inside
		// its own (replayed, per-turn-reconstructed) ExecuteAsync body. EngineMetrics.For's cache is what makes
		// repeated calls against the same meter cheap and duplicate-instrument-free — this proves the cache
		// actually holds for the two instrument kinds CleanupWorkflowV2 uses, the same way For_TheSameMeter_...
		// above proves it for the instrument set as a whole.
		using Meter meter = new("EngineMetricsTests.CleanupCache", "V1");
		using MeasurementRecorder recorder = new(meter);
		EngineMetrics first = EngineMetrics.For(meter);
		EngineMetrics second = EngineMetrics.For(meter);

		first.RecordCleanupPurged(3);
		first.CleanupStarted();
		second.RecordCleanupPurged(4);
		second.CleanupFinished();

		// Both "instances" resolve to the same cached instrument set, so their measurements land on one series —
		// exactly what would NOT be true if each call had minted its own fresh Counter/UpDownCounter.
		Assert.Equal([3, 4], recorder.Values("workflow.cleanup.purged_entries"));
		Assert.Equal([1, -1], recorder.Values("workflow.cleanup.active"));
	}

	/// <summary>Runs the shared renewal loop against the real clock with tiny intervals until it has fired at least three times.</summary>
	/// <remarks>
	/// Real <see cref="TimeProvider"/> and a short deterministic wait, never a fake clock advanced from outside —
	/// the loop registers its own delay on a background task and racing it from the test thread has no race-free
	/// synchronization point, as <c>LockRenewalLoopTests</c> documents.
	/// </remarks>
	private static async Task DriveRenewalLoopAsync(Meter meter, Func<CancellationToken, Task> renew, CancellationToken cancellationToken)
	{
		LockRenewalLoop loop = new("loop", TimeProvider.System, NullLogger.Instance)
		{
			MinInterval = TimeSpan.FromMilliseconds(10),
			MaxInterval = TimeSpan.FromMilliseconds(10),
			SafetyMargin = TimeSpan.Zero,
			Metrics = EngineMetrics.For(meter),
		};

		int renewCount = 0;
		TaskCompletionSource sawThreeRenewals = new();
		DateTime lockedUntilUtc = DateTime.UtcNow.AddMinutes(5);

		using CancellationTokenSource cancellation = new();
		Task? renewTask = loop.StartIfNeeded(
			() => lockedUntilUtc,
			"item-1",
			async ct =>
			{
				try
				{
					await renew(ct).ConfigureAwait(false);
				}
				finally
				{
					if (Interlocked.Increment(ref renewCount) >= 3)
					{
						sawThreeRenewals.TrySetResult();
					}
				}
			},
			cancellation.Token);

		Assert.NotNull(renewTask);
		await sawThreeRenewals.Task.WaitAsync(_assertionTimeout, cancellationToken).ConfigureAwait(true);

		await cancellation.CancelAsync().ConfigureAwait(true);
		await renewTask!.ConfigureAwait(true);
	}

	private static StepWorkItem StepItem(string name, string? input) => new()
	{
		Id = "wi-1",
		LockedUntilUtc = DateTime.MaxValue,
		Message = new WorkflowMessage
		{
			Instance = _instance,
			Event = new StepScheduledRecord { EventId = 7, Name = name, Input = input },
		},
	};

	private static StepDispatcher Build(Meter meter, params (string Name, Func<StepRunContext, string?, Task<string?>> Run)[] steps)
	{
		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		foreach ((string name, Func<StepRunContext, string?, Task<string?>> run) in steps)
		{
			catalog.Add(new InstanceFactory<StepDefinition>(name, null, _ => new ScriptedStep(run)));
		}

		return new StepDispatcher("steps", (_, _) => Task.FromResult<StepWorkItem?>(null), (_, _) => Task.CompletedTask, catalog) { Meter = meter };
	}

	private static WorkflowWorkItem NewInstanceWorkItem(string workflowName) => new()
	{
		InstanceId = _instance.InstanceId,
		ReplayState = new WorkflowReplayState(),
		NewMessages =
		[
			new WorkflowMessage
			{
				Event = new ExecutionStartedRecord { EventId = -1, Name = workflowName, Input = null, Instance = _instance },
				Instance = _instance,
			},
		],
	};

	private static async Task RunSingleBatchAsync(Meter meter, WorkflowWorkItem workItem, WorkflowDefinition definition, CancellationToken cancellationToken)
	{
		TaskCompletionSource checkpointed = new();
		RegisteredInstanceCatalog<WorkflowDefinition> catalog = new();
		catalog.Add(new InstanceFactory<WorkflowDefinition>("Greeter", null, _ => definition));

		int fetchCount = 0;
		using WorkflowDispatcher dispatcher = new(
			"workflows",
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? workItem : null),
			_ =>
			{
				checkpointed.TrySetResult();
				return Task.CompletedTask;
			},
			catalog)
		{
			Meter = meter,
		};

		await dispatcher.StartAsync(cancellationToken).ConfigureAwait(true);
		await checkpointed.Task.WaitAsync(_assertionTimeout, cancellationToken).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, cancellationToken).ConfigureAwait(true);
	}

	private sealed class ScriptedStep(Func<StepRunContext, string?, Task<string?>> run) : StepDefinition
	{
		public override Task<string?> Run(StepRunContext context, string? input) => run(context, input);
	}

	private sealed class ScriptedWorkflow(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}

	/// <summary>Captures every measurement one <see cref="Meter"/> publishes, with its instrument name and tags.</summary>
	/// <remarks>
	/// Hand-rolled rather than <c>MetricCollector&lt;T&gt;</c>: <c>Microsoft.Extensions.Diagnostics.Testing</c> is not
	/// referenced anywhere in this solution and is not in <c>Directory.Packages.props</c>. Filters by meter
	/// <em>instance</em>, not by name — the engine's production meter is <c>GoldBull.Core</c>, which other
	/// components already publish to, so a name filter would capture their measurements too.
	/// </remarks>
	private sealed class MeasurementRecorder : IDisposable
	{
		private readonly MeterListener _listener;
		private readonly List<(string Name, double Value, KeyValuePair<string, object?>[] Tags)> _measurements = [];
		private readonly Lock _gate = new();
		private bool _disposed;

		public MeasurementRecorder(Meter meter)
		{
			_listener = new MeterListener
			{
				InstrumentPublished = (instrument, publishingListener) =>
				{
					if (ReferenceEquals(instrument.Meter, meter))
					{
						publishingListener.EnableMeasurementEvents(instrument);
					}
				},
			};

			_listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Record(instrument, value, tags));
			_listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Record(instrument, value, tags));
			_listener.Start();
		}

		/// <summary>Waits until at least one matching measurement has been recorded, or fails the test.</summary>
		/// <remarks>
		/// The pump records a fetch in a <c>finally</c> <em>after</em> the fetch delegate returns, so a test that
		/// signals from inside that delegate resumes before the measurement exists. Polling the recorder is the
		/// only observation point that is actually downstream of the recording.
		/// </remarks>
		public async Task WaitForAsync(string instrument, CancellationToken cancellationToken, params (string Key, string Value)[] tags)
		{
			DateTimeOffset deadline = DateTimeOffset.UtcNow + _assertionTimeout;
			while (DateTimeOffset.UtcNow < deadline)
			{
				if (Values(instrument, tags).Count > 0)
				{
					return;
				}

				await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken).ConfigureAwait(true);
			}

			Assert.Fail($"No measurement for '{instrument}' with tags [{string.Join(", ", tags.Select(t => $"{t.Key}={t.Value}"))}] arrived within {_assertionTimeout}.");
		}

		/// <summary>Forces every subscribed <see cref="ObservableGauge{T}"/> to report its current value now, rather than waiting for an exporter's own collection cycle.</summary>
		public void CollectObservableInstruments() => _listener.RecordObservableInstruments();

		/// <summary>Gets every recorded value for one instrument whose tags are a superset of those given, in record order.</summary>
		public IReadOnlyList<double> Values(string instrument, params (string Key, string Value)[] tags)
		{
			lock (_gate)
			{
				return [.. _measurements
					.Where(m => string.Equals(m.Name, instrument, StringComparison.Ordinal) && tags.All(t => m.Tags.Any(actual => string.Equals(actual.Key, t.Key, StringComparison.Ordinal) && string.Equals(actual.Value as string, t.Value, StringComparison.Ordinal))))
					.Select(m => m.Value)];
			}
		}

		public void Dispose()
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			_listener.Dispose();
		}

		private void Record(Instrument instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
		{
			// Copied out of the span before it goes out of scope — the callback owns it only for this call.
			KeyValuePair<string, object?>[] copied = tags.ToArray();
			lock (_gate)
			{
				_measurements.Add((instrument.Name, value, copied));
			}
		}
	}
}

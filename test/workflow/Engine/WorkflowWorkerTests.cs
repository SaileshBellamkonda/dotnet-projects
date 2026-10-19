// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="WorkflowWorker"/>'s registration, middleware forwarding and lifecycle.
/// </summary>
/// <remarks>
/// The worker owns no dispatch logic of its own, so what is worth pinning is the seams it sits on: registrations
/// close exactly once and stay closed; user middleware reaches each dispatcher in the order it was registered (a
/// reversal here would silently invert every middleware's nesting, with nothing failing); and
/// a start that fails partway unwinds rather than leaving one dispatcher pumping.
/// <para>
/// The relative start/stop <em>order</em> of the two dispatchers is deliberately not asserted. A dispatcher's
/// <c>StartAsync</c> completes once its loops are launched, not once they have fetched, so the only externally
/// visible signal — the first fetch call — races thread scheduling. Asserting it would produce a flaky test that
/// pins nothing; the ordering and its rationale are documented on <see cref="WorkflowWorker.StartAsync"/> instead.
/// </para>
/// </remarks>
public sealed class WorkflowWorkerTests
{
	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "i-1", ExecutionId = "e-1" };

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_NullWorkflowDispatcherFactory_Throws()
		=> Assert.Throws<ArgumentNullException>(() => new WorkflowWorker(null!, IdleStepDispatcher));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_NullStepDispatcherFactory_Throws()
		=> Assert.Throws<ArgumentNullException>(() => new WorkflowWorker(IdleWorkflowDispatcher, null!));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartAsync_HandsEveryRegistrationToTheDispatcherFactories()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RegisteredInstanceCatalog<WorkflowDefinition>? workflows = null;
		RegisteredInstanceCatalog<StepDefinition>? steps = null;

		using WorkflowWorker worker = new(
			catalog => { workflows = catalog; return IdleWorkflowDispatcher(catalog); },
			catalog => { steps = catalog; return IdleStepDispatcher(catalog); });

		worker.AddWorkflows(Workflow("Alpha"), Workflow("Beta"));
		worker.AddStep(Step("Echo"));

		await worker.StartAsync(ct).ConfigureAwait(true);
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.NotNull(workflows);
		Assert.NotNull(steps);
		Assert.True(workflows.TryGet("Alpha", version: null, out _));
		Assert.True(workflows.TryGet("Beta", version: null, out _));
		Assert.True(steps.TryGet("Echo", version: null, out _));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartAsync_RunsBothDispatchers_AndStopAsyncStopsBoth()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using WorkflowWorker worker = NewWorker();

		await worker.StartAsync(ct).ConfigureAwait(true);

		Assert.True(worker.CurrentWorkflowDispatcher!.IsRunning);
		Assert.True(worker.CurrentStepDispatcher!.IsRunning);

		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.False(worker.CurrentWorkflowDispatcher.IsRunning);
		Assert.False(worker.CurrentStepDispatcher.IsRunning);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task IsRunning_ReflectsStartAndStop()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using WorkflowWorker worker = NewWorker();

		Assert.False(worker.IsRunning);

		await worker.StartAsync(ct).ConfigureAwait(true);
		Assert.True(worker.IsRunning);

		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);
		Assert.False(worker.IsRunning);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegisteredWorkflowAndStepNames_ReflectEveryRegistrationEvenBeforeTheFirstDispatch()
	{
		// The gap this closes: the engine's own metrics only tag a name once the catalog has resolved a dispatched
		// instance, so a registered-but-idle workflow or step is otherwise invisible until something runs it.
		using WorkflowWorker worker = NewWorker();

		worker.AddWorkflows(Workflow("Alpha"), Workflow("Beta"));
		worker.AddStep(Step("Echo"));

		Assert.Equal(["Alpha", "Beta"], worker.RegisteredWorkflowNames.Order(StringComparer.Ordinal));
		Assert.Equal(["Echo"], worker.RegisteredStepNames);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RegisteredEntityNames_EmptyByDefault_ReflectsAddedRegistrations()
	{
		using WorkflowWorker worker = NewWorker();
		Assert.Empty(worker.RegisteredEntityNames);

		worker.AddEntity(Entity("counter"));

		Assert.Equal(["counter"], worker.RegisteredEntityNames);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AddWorkflow_AfterStart_Throws()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using WorkflowWorker worker = NewWorker();

		await worker.StartAsync(ct).ConfigureAwait(true);

		Assert.Throws<InvalidOperationException>(() => worker.AddWorkflow(Workflow("TooLate")));

		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AddStep_AfterStartThenStop_StillThrows()
	{
		// Registrations close permanently at the first start, not merely for the duration of a run: the dispatchers
		// hold the same catalog across a restart, so re-opening registration would race the next start.
		CancellationToken ct = TestContext.Current.CancellationToken;
		using WorkflowWorker worker = NewWorker();

		await worker.StartAsync(ct).ConfigureAwait(true);
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Throws<InvalidOperationException>(() => worker.AddStep(Step("TooLate")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UseWorkflowMiddleware_AfterStart_Throws()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using WorkflowWorker worker = NewWorker();

		await worker.StartAsync(ct).ConfigureAwait(true);

		Assert.Throws<InvalidOperationException>(() => worker.UseWorkflowMiddleware((_, next) => next()));

		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UseStepMiddleware_AfterStart_Throws()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using WorkflowWorker worker = NewWorker();

		await worker.StartAsync(ct).ConfigureAwait(true);

		Assert.Throws<InvalidOperationException>(() => worker.UseStepMiddleware((_, next) => next()));

		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UseEntityMiddleware_AfterStart_Throws()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using WorkflowWorker worker = NewWorker();

		await worker.StartAsync(ct).ConfigureAwait(true);

		Assert.Throws<InvalidOperationException>(() => worker.UseEntityMiddleware((_, next) => next()));

		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartAsync_Twice_Throws()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using WorkflowWorker worker = NewWorker();

		await worker.StartAsync(ct).ConfigureAwait(true);

		await Assert.ThrowsAsync<InvalidOperationException>(() => worker.StartAsync(ct)).ConfigureAwait(true);

		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StopAsync_BeforeStart_IsANoOp()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		bool workflowDispatcherBuilt = false;
		using WorkflowWorker worker = new(
			catalog => { workflowDispatcherBuilt = true; return IdleWorkflowDispatcher(catalog); },
			IdleStepDispatcher);

		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		// A no-op stop must not construct the dispatchers it never started.
		Assert.False(workflowDispatcherBuilt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartAsync_AfterStop_RestartsTheSameDispatchers()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		int workflowFactoryCalls = 0;
		using WorkflowWorker worker = new(
			catalog => { workflowFactoryCalls++; return IdleWorkflowDispatcher(catalog); },
			IdleStepDispatcher);

		await worker.StartAsync(ct).ConfigureAwait(true);
		StepDispatcher? firstStepDispatcher = worker.CurrentStepDispatcher;
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);
		await worker.StartAsync(ct).ConfigureAwait(true);

		Assert.Equal(1, workflowFactoryCalls);
		Assert.Same(firstStepDispatcher, worker.CurrentStepDispatcher);
		Assert.True(worker.CurrentStepDispatcher!.IsRunning);

		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartAsync_WorkflowDispatcherFailsToStart_StopsTheStepDispatcherAndRollsBack()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		using WorkflowWorker worker = new(
			catalog =>
			{
				// A disposed dispatcher throws from StartAsync, standing in for any store-side start failure.
				WorkflowDispatcher dispatcher = IdleWorkflowDispatcher(catalog);
				dispatcher.Dispose();
				return dispatcher;
			},
			IdleStepDispatcher);

		await Assert.ThrowsAsync<ObjectDisposedException>(() => worker.StartAsync(ct)).ConfigureAwait(true);

		// The step dispatcher came up first, so the failure has to take it back down — otherwise the worker would
		// keep claiming and running step work for a workflow dispatcher that never started.
		Assert.False(worker.CurrentStepDispatcher!.IsRunning);

		// And the worker rolled back rather than latching as started: a retry reaches the dispatcher again instead
		// of being rejected as "already started".
		await Assert.ThrowsAsync<ObjectDisposedException>(() => worker.StartAsync(ct)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StopAsync_Throws_LeavesTheWorkerStartedRatherThanDesynchronizing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using WorkflowWorker worker = NewWorker();
		await worker.StartAsync(ct).ConfigureAwait(true);

		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker.StopAsync(forced: true, cancelled.Token)).ConfigureAwait(true);

		// The pumps never stopped, so the worker must still report started. If it reported stopped instead, the
		// next StartAsync would pass the worker's own guard and then hit WorkItemPump's silent already-started
		// no-op — leaving the worker convinced it had restarted something that never stopped.
		Assert.True(worker.CurrentWorkflowDispatcher!.IsRunning);
		await Assert.ThrowsAsync<InvalidOperationException>(() => worker.StartAsync(ct)).ConfigureAwait(true);

		// Retrying the stop is the correct next move, and it works.
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.False(worker.CurrentWorkflowDispatcher.IsRunning);
		Assert.False(worker.CurrentStepDispatcher!.IsRunning);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UseStepMiddleware_ReachesTheStepDispatcherInRegistrationOrder()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		List<string> order = [];

		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		catalog.Add(new InstanceFactory<StepDefinition>("Echo", null, _ => new ScriptedStep((_, input) =>
		{
			order.Add("step");
			return Task.FromResult(input);
		})));

		using WorkflowWorker worker = new(IdleWorkflowDispatcher, _ => IdleStepDispatcher(catalog));
		worker.UseStepMiddleware(async (_, next) =>
		{
			order.Add("before-1");
			await next().ConfigureAwait(false);
			order.Add("after-1");
		});
		worker.UseStepMiddleware(async (_, next) =>
		{
			order.Add("before-2");
			await next().ConfigureAwait(false);
			order.Add("after-2");
		});

		await worker.StartAsync(ct).ConfigureAwait(true);
		WorkflowEvent response = await worker.CurrentStepDispatcher!.DispatchAsync(StepWorkItem("Echo"), ct).ConfigureAwait(true);
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.IsType<StepCompletedRecord>(response);
		Assert.Equal(["before-1", "before-2", "step", "after-2", "after-1"], order);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UseWorkflowMiddleware_ReachesTheWorkflowDispatcherInRegistrationOrder()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		List<string> order = [];

		RegisteredInstanceCatalog<WorkflowDefinition> catalog = new();
		catalog.Add(new InstanceFactory<WorkflowDefinition>("Alpha", null, _ => new ScriptedWorkflow((_, _) =>
		{
			order.Add("body");
			return Task.FromResult<string?>("done");
		})));

		TaskCompletionSource checkpointed = new();
		using WorkflowWorker worker = new(
			_ => new WorkflowDispatcher(
				"workflows",
				FetchOnce(NewInstanceWorkItem("i-1", "e-1", "Alpha")),
				_ => { checkpointed.TrySetResult(); return Task.CompletedTask; },
				catalog),
			IdleStepDispatcher);

		worker.UseWorkflowMiddleware(async (_, next) =>
		{
			order.Add("before-1");
			await next().ConfigureAwait(false);
			order.Add("after-1");
		});
		worker.UseWorkflowMiddleware(async (_, next) =>
		{
			order.Add("before-2");
			await next().ConfigureAwait(false);
			order.Add("after-2");
		});

		await worker.StartAsync(ct).ConfigureAwait(true);
		await checkpointed.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		// The checkpoint happens after the pipeline has fully unwound, so every entry is recorded by now.
		Assert.Equal(["before-1", "before-2", "body", "after-2", "after-1"], order);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UseEntityMiddleware_ReachesTheEntityDispatcherInRegistrationOrder()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		List<string> order = [];

		RegisteredInstanceCatalog<EntityDefinition> catalog = new();
		catalog.Add(new InstanceFactory<EntityDefinition>("counter", null, _ => new NoOpEntity()));

		TaskCompletionSource<WorkflowCheckpointRequest> checkpointed = new();
		using WorkflowWorker worker = new(
			IdleWorkflowDispatcher,
			IdleStepDispatcher,
			c => new EntityDispatcher(
				"entities",
				FetchOnce(EntityWorkItem("@counter@k")),
				request => { checkpointed.TrySetResult(request); return Task.CompletedTask; },
				c));

		// BuildEntityDispatcher's own "no registrations means no dispatcher" rule applies regardless of the
		// custom factory above - without this, the worker never calls it at all.
		worker.AddEntity(Entity("counter"));

		worker.UseEntityMiddleware(async (_, next) =>
		{
			order.Add("before-1");
			await next().ConfigureAwait(false);
			order.Add("after-1");
		});
		worker.UseEntityMiddleware(async (_, next) =>
		{
			order.Add("before-2");
			await next().ConfigureAwait(false);
			order.Add("after-2");
		});

		await worker.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest request = await checkpointed.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.NotNull(request.NewExecution);
		Assert.Equal(["before-1", "before-2", "after-2", "after-1"], order);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The synchronous Dispose path is exactly what this test exercises; awaiting DisposeAsync instead would test the other one.")]
	public async Task Dispose_DisposesBothDispatchers()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorker worker = NewWorker();
		await worker.StartAsync(ct).ConfigureAwait(true);
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		WorkflowDispatcher workflows = worker.CurrentWorkflowDispatcher!;
		StepDispatcher steps = worker.CurrentStepDispatcher!;
		worker.Dispose();

		await Assert.ThrowsAsync<ObjectDisposedException>(() => workflows.StartAsync(ct)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => steps.StartAsync(ct)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DisposeAsync_StopsGracefullyBeforeDisposing()
	{
		// The disposal path to prefer: a synchronous Dispose has nowhere to await a graceful stop, so it abandons
		// in-flight work. This one drains first.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorker worker = NewWorker();
		await worker.StartAsync(ct).ConfigureAwait(true);

		WorkflowDispatcher workflows = worker.CurrentWorkflowDispatcher!;
		StepDispatcher steps = worker.CurrentStepDispatcher!;

		await worker.DisposeAsync().ConfigureAwait(true);

		await Assert.ThrowsAsync<ObjectDisposedException>(() => workflows.StartAsync(ct)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => steps.StartAsync(ct)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The synchronous Dispose path is exactly what this test exercises; awaiting DisposeAsync instead would test the other one.")]
	public async Task DisposeAsync_AfterDispose_IsANoOp()
	{
		WorkflowWorker worker = NewWorker();
		worker.Dispose();

		await worker.DisposeAsync().ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The synchronous Dispose path is exactly what this test exercises; awaiting DisposeAsync instead would test the other one.")]
	public async Task StartAsync_AfterDispose_Throws()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowWorker worker = NewWorker();
		worker.Dispose();

		await Assert.ThrowsAsync<ObjectDisposedException>(() => worker.StartAsync(ct)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CollectInstanceCountMetrics_CountsHiddenInstancesToo()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowStore store = new();
		WorkflowWorker worker = new(store)
		{
			CollectInstanceCountMetrics = true,
			InstanceCountRefreshInterval = TimeSpan.FromMilliseconds(10),
			CaptureLogs = false,
		};
		await using (worker.ConfigureAwait(true))
		{
			worker.AddWorkflows(Workflow("Order"));
			await worker.StartAsync(ct).ConfigureAwait(true);

			WorkflowQuery counted = await store.FirstCount.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);

			Assert.True(counted.IncludeHidden);
			await worker.StopAsync(forced: true, ct).ConfigureAwait(true);
		}
	}

	private static WorkflowWorker NewWorker() => new(IdleWorkflowDispatcher, IdleStepDispatcher);

	private static WorkflowDispatcher IdleWorkflowDispatcher(RegisteredInstanceCatalog<WorkflowDefinition> catalog)
		=> new("workflows", (_, _) => Task.FromResult<WorkflowWorkItem?>(null), _ => Task.CompletedTask, catalog);

	private static StepDispatcher IdleStepDispatcher(RegisteredInstanceCatalog<StepDefinition> catalog)
		=> new("steps", (_, _) => Task.FromResult<StepWorkItem?>(null), (_, _) => Task.CompletedTask, catalog);

	private static InstanceFactory<WorkflowDefinition> Workflow(string name)
		=> new(name, null, _ => new ScriptedWorkflow((_, _) => Task.FromResult<string?>(null)));

	private static InstanceFactory<StepDefinition> Step(string name)
		=> new(name, null, _ => new ScriptedStep((_, input) => Task.FromResult(input)));

	private static InstanceFactory<EntityDefinition> Entity(string name)
		=> new(name, null, _ => new NoOpEntity());

	private static StepWorkItem StepWorkItem(string name) => new()
	{
		Id = "wi-1",
		LockedUntilUtc = DateTime.MaxValue,
		Message = new WorkflowMessage
		{
			Instance = _instance,
			Event = new StepScheduledRecord { EventId = 7, Name = name, Input = null },
		},
	};

	private static WorkflowWorkItem EntityWorkItem(string instanceId)
	{
		WorkflowInstanceId instance = new() { InstanceId = instanceId, ExecutionId = "e-1" };
		return new WorkflowWorkItem
		{
			InstanceId = instanceId,
			ExecutionId = "e-1",
			LockedUntilUtc = DateTime.MaxValue,
			ReplayState = new WorkflowReplayState(),
			NewMessages = [new WorkflowMessage { Event = new EventRaisedRecord { EventId = -1, Name = "signal", Input = null }, Instance = instance }],
		};
	}

	private static WorkflowWorkItem NewInstanceWorkItem(string instanceId, string executionId, string workflowName)
	{
		WorkflowInstanceId instance = new() { InstanceId = instanceId, ExecutionId = executionId };
		return new WorkflowWorkItem
		{
			InstanceId = instanceId,
			ReplayState = new WorkflowReplayState(),
			NewMessages =
			[
				new WorkflowMessage
				{
					Event = new ExecutionStartedRecord { EventId = -1, Name = workflowName, Instance = instance },
					Instance = instance,
				},
			],
		};
	}

	private static Func<TimeSpan, CancellationToken, Task<WorkflowWorkItem?>> FetchOnce(WorkflowWorkItem item)
	{
		int served = 0;
		return (_, _) => Task.FromResult(Interlocked.Exchange(ref served, 1) == 0 ? item : null);
	}

	private sealed class ScriptedWorkflow(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}

	private sealed class ScriptedStep(Func<StepRunContext, string?, Task<string?>> run) : StepDefinition
	{
		public override Task<string?> Run(StepRunContext context, string? input) => run(context, input);
	}

	private sealed class NoOpEntity : EntityDefinition
	{
		public override Task<EntityOperationResult> RunOperation(EntityOperationContext context) => Task.FromResult(new EntityOperationResult());
	}
}

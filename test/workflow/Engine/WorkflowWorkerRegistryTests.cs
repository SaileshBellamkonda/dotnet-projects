// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves what a worker publishes to the worker registry: registering at start, a heartbeat each interval, registering
/// again when the registry forgot it, removing itself at stop, failures that never reach dispatch, and the input schemas
/// the builder works out.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowWorkerRegistryTests
{
	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan _interval = TimeSpan.FromSeconds(30);

	[Fact]
	public async Task StartedWorker_Registers_SendsHeartbeats_RegistersAgainWhenForgotten_AndRemovesItselfAtStop()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingRegistry registry = new();
		SteppingTimeProvider time = new();
		using WorkflowWorker worker = NewWorker(registry, time);

		await worker.StartAsync(ct).ConfigureAwait(true);

		Assert.Equal("register", await registry.NextCallAsync().ConfigureAwait(true));
		Assert.Equal(_interval, await time.ElapseAsync().ConfigureAwait(true));
		Assert.Equal("heartbeat", await registry.NextCallAsync().ConfigureAwait(true));

		registry.Known = false;
		await time.ElapseAsync().ConfigureAwait(true);
		Assert.Equal("heartbeat", await registry.NextCallAsync().ConfigureAwait(true));
		Assert.Equal("register", await registry.NextCallAsync().ConfigureAwait(true));

		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Equal("remove", await registry.NextCallAsync().ConfigureAwait(true));
		Assert.Equal("worker-1", registry.RemovedWorkerId);
	}

	[Fact]
	public async Task StartedWorker_PublishesItsWorkflowsAndEntities()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingRegistry registry = new();
		using WorkflowWorker worker = NewWorker(registry, new SteppingTimeProvider());
		worker.AddWorkflows(Workflow("Beta", "V2"), Workflow("Alpha", version: null));
		worker.AddEntity(new InstanceFactory<EntityDefinition>("Counter", null, _ => null!));

		await worker.StartAsync(ct).ConfigureAwait(true);
		Assert.Equal("register", await registry.NextCallAsync().ConfigureAwait(true));
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.True(registry.Registrations.TryPeek(out WorkflowWorkerRegistration? registration));
		Assert.Equal("worker-1", registration.WorkerId);
		Assert.Equal(_interval, registration.HeartbeatInterval);
		Assert.Equal(
			[
				new WorkflowDefinitionDescriptor { Kind = WorkflowDefinitionKind.Workflow, Name = "Alpha" },
				new WorkflowDefinitionDescriptor { Kind = WorkflowDefinitionKind.Workflow, Name = "Beta", Version = "V2" },
				new WorkflowDefinitionDescriptor { Kind = WorkflowDefinitionKind.Entity, Name = "Counter" },
			],
			registration.Definitions);
	}

	[Fact]
	public async Task RegistryFailures_NeverStopDispatch_AndAreTriedAgain()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingRegistry registry = new() { Failure = new InvalidOperationException("The registry is down.") };
		SteppingTimeProvider time = new();
		using WorkflowWorker worker = NewWorker(registry, time);

		await worker.StartAsync(ct).ConfigureAwait(true);

		Assert.Equal("register", await registry.NextCallAsync().ConfigureAwait(true));
		await time.ElapseAsync().ConfigureAwait(true);
		Assert.Equal("register", await registry.NextCallAsync().ConfigureAwait(true));
		Assert.True(worker.CurrentWorkflowDispatcher!.IsRunning);
		Assert.True(worker.CurrentStepDispatcher!.IsRunning);

		registry.Failure = null;
		await time.ElapseAsync().ConfigureAwait(true);
		Assert.Equal("register", await registry.NextCallAsync().ConfigureAwait(true));
		await time.ElapseAsync().ConfigureAwait(true);
		Assert.Equal("heartbeat", await registry.NextCallAsync().ConfigureAwait(true));

		registry.Failure = new InvalidOperationException("The registry is down again.");
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.False(worker.IsRunning);
		Assert.False(worker.CurrentWorkflowDispatcher.IsRunning);
	}

	[Fact]
	public async Task WorkerThatDoesNotPublish_NeverCallsTheRegistry()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RecordingRegistry registry = new();
		using WorkflowWorker worker = new(IdleWorkflowDispatcher, IdleStepDispatcher)
		{
			WorkerRegistry = registry,
			PublishRegistry = false,
		};

		await worker.StartAsync(ct).ConfigureAwait(true);
		await worker.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Equal(0, registry.CallCount);
	}

	[Fact]
	public void AnnotatedWorkflow_WithTheDefaultSerializer_GetsAnInputSchema()
	{
		using ServiceProvider provider = Build(builder => builder.AddAnnotatedWorkflowsFrom(typeof(DescribedWorkflow)));

		WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();

		string? schema = worker.InputSchemas[(WorkflowDefinitionKind.Workflow, "Described", "V1")];
		Assert.NotNull(schema);
		using JsonDocument document = JsonDocument.Parse(schema);
		Assert.Equal("object", document.RootElement.GetProperty("type").GetString());
		Assert.True(document.RootElement.GetProperty("properties").TryGetProperty("customerName", out _));
	}

	[Fact]
	public void AnnotatedWorkflow_WithACustomSerializer_GetsNoInputSchema()
	{
		using ServiceProvider provider = Build(
			builder => builder.AddAnnotatedWorkflowsFrom(typeof(DescribedWorkflow)),
			serializer: new RecordingPayloadSerializer());

		Assert.Empty(provider.GetRequiredService<WorkflowWorker>().InputSchemas);
	}

	[Fact]
	public void DescribedDefinitions_PublishTheirOwnSchema()
	{
		const string SCHEMA = """{"type":"string"}""";
		using ServiceProvider provider = Build(builder => builder
			.DescribeDefinition(new WorkflowDefinitionDescriptor { Kind = WorkflowDefinitionKind.Workflow, Name = "Described", Version = "V1", InputSchema = SCHEMA })
			.AddAnnotatedWorkflowsFrom(typeof(DescribedWorkflow)));

		Assert.Equal(SCHEMA, provider.GetRequiredService<WorkflowWorker>().InputSchemas[(WorkflowDefinitionKind.Workflow, "Described", "V1")]);
	}

	[Fact]
	public void DescribingWhatIsNotRegistered_FailsWhenTheWorkerIsBuilt()
	{
		using ServiceProvider provider = Build(builder => builder
			.DescribeDefinition(new WorkflowDefinitionDescriptor { Kind = WorkflowDefinitionKind.Workflow, Name = "Missing" }));

		Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<WorkflowWorker>());
	}

	[Fact]
	public void DescribingWithSomethingThatIsNoSchema_IsRefused()
	{
		WorkflowWorkerBuilder builder = new(new ServiceCollection());

		Assert.Throws<ArgumentException>(() => builder.DescribeDefinition(
			new WorkflowDefinitionDescriptor { Kind = WorkflowDefinitionKind.Workflow, Name = "Order", InputSchema = "[1]" }));
	}

	private static ServiceProvider Build(Action<IWorkflowWorkerBuilder> configure, IPayloadSerializer? serializer = null)
	{
		ServiceCollection services = new();
		services.AddSingleton<IWorkflowStore>(new ScriptedWorkflowStore());
		if (serializer is not null)
		{
			services.AddSingleton(serializer);
		}

		services.AddWorkflowWorker(configure);
		return services.BuildServiceProvider();
	}

	private static WorkflowWorker NewWorker(RecordingRegistry registry, TimeProvider timeProvider)
		=> new(IdleWorkflowDispatcher, IdleStepDispatcher)
		{
			WorkerRegistry = registry,
			TimeProvider = timeProvider,
			WorkerId = "worker-1",
			HeartbeatInterval = _interval,
		};

	private static WorkflowDispatcher IdleWorkflowDispatcher(RegisteredInstanceCatalog<WorkflowDefinition> catalog)
		=> new("workflows", (_, _) => Task.FromResult<WorkflowWorkItem?>(null), _ => Task.CompletedTask, catalog);

	private static StepDispatcher IdleStepDispatcher(RegisteredInstanceCatalog<StepDefinition> catalog)
		=> new("steps", (_, _) => Task.FromResult<StepWorkItem?>(null), (_, _) => Task.CompletedTask, catalog);

	private static InstanceFactory<WorkflowDefinition> Workflow(string name, string? version)
		=> new(name, version, _ => new NoopWorkflow());

	private sealed class NoopWorkflow : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => Task.FromResult<string?>(null);
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Only its type is read: the worker builder derives the input schema from it by reflection.")]
	private sealed record DescribedInput : BaseInput
	{
		public string CustomerName { get; init; } = string.Empty;
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Found by reflection over its attribute; the dispatcher instantiates it by reflection when a workflow runs.")]
	[Workflow(Name = "Described", Version = "V1")]
	private sealed class DescribedWorkflow : WorkflowBase<DescribedInput, EmptyResult>
	{
		protected override Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, DescribedInput input)
			=> Task.FromResult(new EmptyResult());
	}

	private sealed class RecordingRegistry : IWorkflowWorkerRegistry
	{
		private readonly Channel<string> _calls = Channel.CreateUnbounded<string>();
		private int _callCount;

		public ConcurrentQueue<WorkflowWorkerRegistration> Registrations { get; } = new();

		public string? RemovedWorkerId { get; private set; }

		public bool Known { get; set; } = true;

		public Exception? Failure { get; set; }

		public int CallCount => Volatile.Read(ref _callCount);

		public Task<string> NextCallAsync()
			=> _calls.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(_assertionTimeout, TestContext.Current.CancellationToken);

		public Task RegisterWorkerAsync(WorkflowWorkerRegistration registration, CancellationToken cancellationToken = default)
		{
			Registrations.Enqueue(registration);
			return Record("register");
		}

		public Task<bool> HeartbeatWorkerAsync(string workerId, CancellationToken cancellationToken = default)
		{
			// Read before the call is announced, so a test that changes it afterwards affects only the next one.
			bool known = Known;
			Task recorded = Record("heartbeat");
			return recorded.IsFaulted ? Task.FromException<bool>(recorded.Exception!.InnerException!) : Task.FromResult(known);
		}

		public Task RemoveWorkerAsync(string workerId, CancellationToken cancellationToken = default)
		{
			RemovedWorkerId = workerId;
			return Record("remove");
		}

		public Task<IReadOnlyList<WorkflowWorkerInfo>?> ListWorkersAsync(CancellationToken cancellationToken = default)
			=> Task.FromResult<IReadOnlyList<WorkflowWorkerInfo>?>([]);

		private Task Record(string call)
		{
			Exception? failure = Failure;
			Interlocked.Increment(ref _callCount);
			_calls.Writer.TryWrite(call);
			return failure is null ? Task.CompletedTask : Task.FromException(failure);
		}
	}

	/// <summary>A clock whose delays end only when the test says so.</summary>
	private sealed class SteppingTimeProvider : TimeProvider
	{
		private readonly Channel<SteppingTimer> _timers = Channel.CreateUnbounded<SteppingTimer>();

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			SteppingTimer timer = new(callback, state, dueTime);
			_timers.Writer.TryWrite(timer);
			return timer;
		}

		/// <summary>Waits until something is waiting on this clock, then ends that wait.</summary>
		/// <returns>A task completing with how long the wait was for.</returns>
		public async Task<TimeSpan> ElapseAsync()
		{
			SteppingTimer timer = await _timers.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask()
				.WaitAsync(_assertionTimeout, TestContext.Current.CancellationToken).ConfigureAwait(false);
			timer.Fire();
			return timer.DueTime;
		}
	}

	private sealed class SteppingTimer(TimerCallback callback, object? state, TimeSpan dueTime) : ITimer
	{
		private int _disposed;

		public TimeSpan DueTime => dueTime;

		public void Fire()
		{
			if (Volatile.Read(ref _disposed) == 0)
			{
				callback(state);
			}
		}

		public bool Change(TimeSpan dueTime, TimeSpan period) => Volatile.Read(ref _disposed) == 0;

		public void Dispose() => Volatile.Write(ref _disposed, 1);

		public ValueTask DisposeAsync()
		{
			Dispose();
			return ValueTask.CompletedTask;
		}
	}
}

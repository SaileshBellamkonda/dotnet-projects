// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves how a published step name travels between workers. A worker that cannot resolve it abandons the step, so
/// nothing enters history and another worker runs it. These names are poisoned only after the larger of the worker's
/// delivery limit and 300 deliveries, and a limit of zero stays unlimited. Also: each prefix and source factory gets the
/// service key of its own worker.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PublishedStepDeliveryTests
{
	private const string STEP = "RestPublished/crm/get";

	// How often a published step is delivered before it is failed, when the worker's own limit is lower.
	private const int PUBLISHED_LIMIT = 300;

	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "i-1", ExecutionId = "e-1" };

	[Fact]
	public async Task TwoWorkers_OnlyOneWithThePrefix_TheStepRunsOnceThere()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		int runs = 0;
		RegisteredInstanceCatalog<StepDefinition> capableCatalog = new();
		capableCatalog.AddPrefix(new InstanceFactory<StepDefinition>(WorkflowPublishedSteps.PREFIX, null, _ => new ScriptedStep((_, _) =>
		{
			Interlocked.Increment(ref runs);
			return Task.FromResult<string?>("\"done\"");
		})));
		Deliveries toIncapable = new();
		Deliveries toCapable = new();
		using StepDispatcher incapable = Dispatcher(new(), toIncapable, abandonedTo: toCapable);
		using StepDispatcher capable = Dispatcher(capableCatalog, toCapable, abandonedTo: toIncapable);
		await incapable.StartAsync(ct).ConfigureAwait(true);
		await capable.StartAsync(ct).ConfigureAwait(true);

		toIncapable.Deliver(STEP, dequeueCount: 1);
		(int delivery, WorkflowEvent response) = await toCapable.NextResponseAsync().ConfigureAwait(true);

		await incapable.StopAsync(forced: true, ct).ConfigureAwait(true);
		await capable.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Equal(2, delivery);
		Assert.Equal("\"done\"", Assert.IsType<StepCompletedRecord>(response).Result);
		Assert.Equal(1, Volatile.Read(ref runs));
		Assert.Equal([1], toIncapable.Abandoned);
		Assert.Empty(toCapable.Abandoned);

		// The abandon left nothing behind: a history of the schedule and the one response replays to the end.
		Assert.Equal("done", Replay(response));
	}

	[Theory]
	[InlineData(10, PUBLISHED_LIMIT)]
	[InlineData(PUBLISHED_LIMIT + 5, PUBLISHED_LIMIT + 5)]
	public async Task NoCapableWorker_IsAbandonedUpToTheBound_ThenFailsOnceWithTheReason(int maxDeliveryAttempts, int bound)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using Meter meter = new("PublishedStepDeliveryTests." + maxDeliveryAttempts.ToString(CultureInfo.InvariantCulture));
		using AbandonCounter abandoned = new(meter);
		RecordingLogger log = new();
		Deliveries deliveries = new();
		using StepDispatcher dispatcher = Dispatcher(new(), deliveries, abandonedTo: deliveries, maxDeliveryAttempts, log, meter);
		await dispatcher.StartAsync(ct).ConfigureAwait(true);

		deliveries.Deliver(STEP, dequeueCount: 1);
		(int delivery, WorkflowEvent response) = await deliveries.NextResponseAsync().ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Equal(bound + 1, delivery);
		Assert.Equal(Enumerable.Range(1, bound), deliveries.Abandoned);
		Assert.Equal(bound, abandoned.Total);

		StepFailedRecord failed = Assert.IsType<StepFailedRecord>(response);
		string expected = $"Step '{STEP}' exceeded its maximum of {bound} delivery attempts and was failed outright rather than run again: "
			+ $"Step '{STEP}' (version 'V1') is not registered with dispatcher 'steps'.";
		Assert.Equal(expected, failed.Reason);
		Assert.True(failed.FailureDetails?.IsNonRetriable);
		Assert.Equal(typeof(PoisonedWorkItemException).FullName, failed.FailureDetails?.ErrorType);

		string[] abandons = [.. log.Messages.Where(entry => entry.EventId == 1109).Select(static entry => entry.Message)];
		Assert.Equal(bound, abandons.Length);
		Assert.Equal(
			$"Step dispatcher 'steps' abandoned step '{STEP}' version 'V1' (work item 'wi-1', delivery 1) without recording a result: Step '{STEP}' (version 'V1') is not registered with dispatcher 'steps'.",
			abandons[0]);

		Assert.StartsWith("failed: ", Replay(response), StringComparison.Ordinal);
	}

	[Fact]
	public async Task LimitOfZero_StaysUnlimited()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		Deliveries deliveries = new();
		Deliveries after = new();
		using StepDispatcher dispatcher = Dispatcher(new(), deliveries, abandonedTo: after, maxDeliveryAttempts: 0);
		await dispatcher.StartAsync(ct).ConfigureAwait(true);

		deliveries.Deliver(STEP, dequeueCount: 100_000);
		await after.NextDeliveryAsync().ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Equal([100_000], deliveries.Abandoned);
	}

	[Theory]
	[InlineData(STEP)]
	[InlineData("orders/RestPublished/crm/get")]
	public async Task AbortWhileAPublishedStepRuns_IsRedeliveredUpToTheSameBound(string name)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string prefix = name[..^"crm/get".Length];
		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		catalog.AddPrefix(new InstanceFactory<StepDefinition>(prefix, null, _ => new ScriptedStep((_, _) => throw new WorkAbortedException("The store is busy."))));
		Deliveries deliveries = new();
		Deliveries after = new();
		using StepDispatcher dispatcher = Dispatcher(catalog, deliveries, abandonedTo: after);
		await dispatcher.StartAsync(ct).ConfigureAwait(true);

		deliveries.Deliver(name, dequeueCount: PUBLISHED_LIMIT);
		await after.NextDeliveryAsync().ConfigureAwait(true);
		Assert.Equal([PUBLISHED_LIMIT], deliveries.Abandoned);

		deliveries.Deliver(name, dequeueCount: PUBLISHED_LIMIT + 1);
		(_, WorkflowEvent response) = await deliveries.NextResponseAsync().ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Equal(
			$"Step '{name}' exceeded its maximum of {PUBLISHED_LIMIT} delivery attempts and was failed outright rather than run again: it was left for redelivery each time.",
			Assert.IsType<StepFailedRecord>(response).Reason);
	}

	// A rolling upgrade: the worker that can run the step gets it after others abandoned it past its own limit. The step
	// runs, and is told the count so that it can refuse what must not be sent twice.
	[Fact]
	public async Task AResolvedPublishedStepPastTheWorkersLimit_RunsAndIsToldTheDeliveryCount()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		RegisteredInstanceCatalog<StepDefinition> catalog = new();
		catalog.AddPrefix(new InstanceFactory<StepDefinition>(WorkflowPublishedSteps.PREFIX, null, _ => new ScriptedStep(
			(context, _) => Task.FromResult<string?>($"{context.DeliveryCount}/{context.MaxDeliveryAttempts}"))));
		Deliveries deliveries = new();
		using StepDispatcher dispatcher = Dispatcher(catalog, deliveries, abandonedTo: deliveries);
		await dispatcher.StartAsync(ct).ConfigureAwait(true);

		deliveries.Deliver(STEP, dequeueCount: 50);
		(_, WorkflowEvent response) = await deliveries.NextResponseAsync().ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Equal("50/10", Assert.IsType<StepCompletedRecord>(response).Result);
	}

	[Fact]
	public async Task AnyOtherName_KeepsTheWorkersOwnLimit()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		Deliveries deliveries = new();
		using StepDispatcher dispatcher = Dispatcher(new(), deliveries, abandonedTo: deliveries);
		await dispatcher.StartAsync(ct).ConfigureAwait(true);

		deliveries.Deliver("Rest/crm/get", dequeueCount: 11);
		(_, WorkflowEvent response) = await deliveries.NextResponseAsync().ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Equal(
			"Step 'Rest/crm/get' exceeded its maximum of 10 delivery attempts and was failed outright rather than run again.",
			Assert.IsType<StepFailedRecord>(response).Reason);
		Assert.Empty(deliveries.Abandoned);
	}

	[Fact]
	public async Task KeyedWorkersOfTwoHubs_GiveTheirFactoriesTheirOwnKey()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string[] keys = ["orders", "billing"];
		ServiceCollection services = new();
		foreach (string key in keys)
		{
			services.AddKeyedSingleton<IWorkflowStore>(key, new HubStore(key + "-hub"));
			services.AddWorkflowWorker(
				builder => builder
					.AddStepPrefix($"{key}/{WorkflowPublishedSteps.PREFIX}", static (provider, serviceKey) =>
					{
						string hub = HubOf(provider, serviceKey);
						return new ScriptedStep((_, _) => Task.FromResult<string?>($"{serviceKey}|{hub}"));
					})
					.AddStepCatalogSource(static (provider, serviceKey) => new HubSource(serviceKey, HubOf(provider, serviceKey))),
				serviceKey: key);
		}

		await using ServiceProvider provider = services.BuildServiceProvider();
		foreach (string key in keys)
		{
			WorkflowWorker worker = provider.GetRequiredKeyedService<WorkflowWorker>(key);
			await worker.StartAsync(ct).ConfigureAwait(true);

			WorkflowEvent response = await worker.CurrentStepDispatcher!
				.DispatchAsync(Item($"{key}/{STEP}", dequeueCount: 1), ct)
				.ConfigureAwait(true);
			Assert.Equal($"{key}|{key}-hub", Assert.IsType<StepCompletedRecord>(response).Result);

			HubStore store = (HubStore)provider.GetRequiredKeyedService<IWorkflowStore>(key);
			WorkflowWorkerRegistration registration = await store.FirstRegistration.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
			Assert.Equal($"{key}/{key}-hub", Assert.Single(registration.Steps).Name);

			await worker.StopAsync(forced: true, ct).ConfigureAwait(true);
		}
	}

	private static string HubOf(IServiceProvider provider, string? serviceKey)
		=> ((HubStore)provider.GetRequiredKeyedService<IWorkflowStore>(serviceKey)).Hub;

	private static StepWorkItem Item(string name, int dequeueCount) => new()
	{
		Id = "wi-1",
		DequeueCount = dequeueCount,
		LockedUntilUtc = DateTime.MaxValue,
		Message = new WorkflowMessage
		{
			Instance = _instance,
			Event = new StepScheduledRecord { EventId = 0, Name = name, Version = "V1" },
		},
	};

	private static StepDispatcher Dispatcher(
		RegisteredInstanceCatalog<StepDefinition> catalog,
		Deliveries deliveries,
		Deliveries abandonedTo,
		int maxDeliveryAttempts = 10,
		ILogger? logger = null,
		Meter? meter = null)
		=> new("steps", deliveries.FetchAsync, deliveries.RespondAsync, catalog)
		{
			MaxDeliveryAttempts = maxDeliveryAttempts,
			Logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
			Meter = meter ?? WorkflowEngineMeter.Instance,
			AbandonWorkItem = item =>
			{
				deliveries.Abandoned.Enqueue(item.DequeueCount);
				abandonedTo.Deliver(Item(((StepScheduledRecord)item.Message.Event).Name, item.DequeueCount + 1));
				return Task.CompletedTask;
			},
		};

	// Replays a workflow that scheduled the step over the history the response completes, and returns what it ends with.
	private static string? Replay(WorkflowEvent response)
	{
		WorkflowReplayState history = new(
		[
			new TurnStartedRecord { EventId = -1 },
			new ExecutionStartedRecord { EventId = -1, Instance = _instance },
			new StepScheduledRecord { EventId = 0, Name = STEP, Version = "V1" },
			response,
		]);
		WorkflowReplayExecutor executor = new(history, new CallingWorkflow());

		CompleteWorkflowAction completion = Assert.IsType<CompleteWorkflowAction>(Assert.Single(executor.Execute()));
		Assert.Equal(WorkflowStatus.Completed, completion.Status);
		return completion.Result;
	}

	private sealed class CallingWorkflow : WorkflowDefinition
	{
		public override async Task<string?> Execute(WorkflowRunContext context, string? input)
		{
			try
			{
				return await context.ScheduleStep<string>(STEP, "V1").ConfigureAwait(true);
			}
			catch (StepFailedException exception)
			{
				return "failed: " + exception.Message;
			}
		}
	}

	private sealed class ScriptedStep(Func<StepRunContext, string?, Task<string?>> run) : StepDefinition
	{
		public override Task<string?> Run(StepRunContext context, string? input) => run(context, input);
	}

	/// <summary>The step messages one dispatcher is served, and what it did with them.</summary>
	private sealed class Deliveries
	{
		private readonly Channel<StepWorkItem> _messages = Channel.CreateUnbounded<StepWorkItem>();
		private readonly Channel<(int Delivery, WorkflowEvent Response)> _responses = Channel.CreateUnbounded<(int Delivery, WorkflowEvent Response)>();

		public ConcurrentQueue<int> Abandoned { get; } = new();

		public void Deliver(string name, int dequeueCount) => Deliver(Item(name, dequeueCount));

		public void Deliver(StepWorkItem item) => _messages.Writer.TryWrite(item);

		public async Task<StepWorkItem?> FetchAsync(TimeSpan timeout, CancellationToken cancellationToken)
		{
			if (_messages.Reader.TryRead(out StepWorkItem? item))
			{
				return item;
			}

			try
			{
				await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				// The pump is stopping.
			}

			return null;
		}

		public Task RespondAsync(StepWorkItem item, WorkflowEvent response)
		{
			_responses.Writer.TryWrite((item.DequeueCount, response));
			return Task.CompletedTask;
		}

		public Task<(int Delivery, WorkflowEvent Response)> NextResponseAsync()
			=> _responses.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(_assertionTimeout, TestContext.Current.CancellationToken);

		/// <summary>Takes the next message of a queue that no dispatcher reads.</summary>
		public Task<StepWorkItem> NextDeliveryAsync()
			=> _messages.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(_assertionTimeout, TestContext.Current.CancellationToken);
	}

	/// <summary>Adds up the abandoned work items one meter counts.</summary>
	private sealed class AbandonCounter : IDisposable
	{
		private readonly MeterListener _listener;
		private long _total;

		public AbandonCounter(Meter meter)
		{
			_listener = new MeterListener
			{
				InstrumentPublished = (instrument, listener) =>
				{
					if (ReferenceEquals(instrument.Meter, meter) && string.Equals(instrument.Name, "workflow.engine.work_item.abandoned", StringComparison.Ordinal))
					{
						listener.EnableMeasurementEvents(instrument);
					}
				},
			};
			_listener.SetMeasurementEventCallback<long>((_, value, _, _) => Interlocked.Add(ref _total, value));
			_listener.Start();
		}

		public long Total => Interlocked.Read(ref _total);

		public void Dispose() => _listener.Dispose();
	}

	private sealed class RecordingLogger : ILogger
	{
		public ConcurrentQueue<(int EventId, string Message)> Messages { get; } = new();

		public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> Messages.Enqueue((eventId.Id, formatter(state, exception)));
	}

	private sealed class HubSource(string? serviceKey, string hub) : IWorkflowStepCatalogSource
	{
		public Task<IReadOnlyList<WorkflowStepDescriptor>> ListStepsAsync(CancellationToken cancellationToken = default)
			=> Task.FromResult<IReadOnlyList<WorkflowStepDescriptor>>([new WorkflowStepDescriptor { Name = $"{serviceKey}/{hub}", Version = "V1" }]);
	}

	private sealed class HubStore(string hub) : ScriptedWorkflowStore, IWorkflowWorkerRegistry
	{
		private readonly TaskCompletionSource<WorkflowWorkerRegistration> _registered = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public string Hub => hub;

		public Task<WorkflowWorkerRegistration> FirstRegistration => _registered.Task;

		public Task RegisterWorkerAsync(WorkflowWorkerRegistration registration, CancellationToken cancellationToken = default)
		{
			_registered.TrySetResult(registration);
			return Task.CompletedTask;
		}

		public Task<bool> HeartbeatWorkerAsync(string workerId, CancellationToken cancellationToken = default) => Task.FromResult(true);

		public Task RemoveWorkerAsync(string workerId, CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task<IReadOnlyList<WorkflowWorkerInfo>?> ListWorkersAsync(CancellationToken cancellationToken = default)
			=> Task.FromResult<IReadOnlyList<WorkflowWorkerInfo>?>([]);
	}
}

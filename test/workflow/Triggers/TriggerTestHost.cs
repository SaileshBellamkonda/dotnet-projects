// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Triggers;

/// <summary>
/// The subscription <c>orders</c> for the workflow <c>Orders</c>, over the real workflow client and the in-memory store.
/// </summary>
internal sealed class TriggerTestHost : IAsyncDisposable
{
	public const string SUBSCRIPTION = "orders";

	private readonly ServiceProvider _provider;
	private readonly WorkflowWorker? _worker;
	private readonly CancellationTokenSource _limit;

	private TriggerTestHost(ServiceProvider provider, StoreFaults faults, WorkflowWorker? worker, CancellationTokenSource limit)
	{
		_provider = provider;
		_worker = worker;
		_limit = limit;
		Faults = faults;
	}

	/// <summary>Gets the faults of the store. They act only in a host without a worker.</summary>
	public StoreFaults Faults { get; }

	/// <summary>Gets what the counters of the host counted.</summary>
	public MetricRecorder Metrics => _provider.GetRequiredService<MetricRecorder>();

	public IWorkflowTriggerProcessor Processor => _provider.GetRequiredService<IWorkflowTriggerProcessor>();

	/// <summary>Gets the token of the test, which also ends a test that hangs.</summary>
	public CancellationToken Token => _limit.Token;

	public WorkflowClient Client => _provider.GetRequiredService<WorkflowClient>();

	/// <summary>Builds the host.</summary>
	/// <param name="configure">Changes the options of the subscription.</param>
	/// <param name="withWorker">Whether a worker runs the test workflows and the event relay.</param>
	/// <param name="clientFault">What a call of the client throws, or <see langword="null"/> to make it.</param>
	/// <param name="time">The clock of the host, or <see langword="null"/> for the system clock.</param>
	/// <param name="bareStore">
	/// Whether a host without a worker gets the store itself: it takes no faults, but it has a worker registry, which then
	/// lists nobody.
	/// </param>
	/// <param name="logs">Where the log entries go, or <see langword="null"/> to drop them.</param>
	/// <returns>A task completing with the host.</returns>
	public static async Task<TriggerTestHost> CreateAsync(
		Action<WorkflowTriggerOptions>? configure = null,
		bool withWorker = false,
		Func<MethodInfo, object?[]?, Exception?>? clientFault = null,
		TimeProvider? time = null,
		bool bareStore = false,
		ILoggerProvider? logs = null)
	{
		StoreFaults faults = new();
		ServiceCollection services = new();
		services.AddLogging(builder =>
		{
			if (logs is not null)
			{
				builder.AddProvider(logs);
			}
		});
		services.AddSingleton<MetricRecorder>();
		services.AddSingleton<IMeterFactory>(static provider => provider.GetRequiredService<MetricRecorder>());
		if (time is not null)
		{
			services.AddSingleton(time);
		}

		if (withWorker)
		{
			// The worker uses more than IWorkflowStore, so it gets the store itself and no faults.
			services.AddInMemoryWorkflowStore(static store => store.HubName = "default");
			services.AddWorkflowWorker(static worker => worker
				.AddEventRelayWorkflow()
				.AddAnnotatedWorkflowsFrom(typeof(OrdersWorkflow))
				.AddAnnotatedWorkflowsFrom(typeof(LedgerWorkflow))
				.AddAnnotatedWorkflowsFrom(typeof(FailingWorkflow)));
		}
		else if (bareStore)
		{
			services.AddInMemoryWorkflowStore(static store => store.HubName = "default");
		}
		else
		{
			services.AddInMemoryWorkflowStore(static store => store.HubName = "default", "memory");
			services.AddSingleton(provider => faults.Wrap(provider.GetRequiredKeyedService<IWorkflowStore>("memory")));
		}

		services.AddWorkflowClient();
		if (clientFault is not null)
		{
			services.AddSingleton(provider => FaultProxy.Wrap<IWorkflowClient>(provider.GetRequiredService<WorkflowClient>(), clientFault));
		}

		services.AddWorkflowTrigger(SUBSCRIPTION, options =>
		{
			options.WorkflowName = "Orders";
			options.MissingTargetRetry = TimeSpan.FromMilliseconds(50);
			options.Backoff.InitialDelay = TimeSpan.FromMilliseconds(1);
			options.Backoff.MaxDelay = TimeSpan.FromMilliseconds(5);
			configure?.Invoke(options);
		});

		CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(60));

		ServiceProvider provider = services.BuildServiceProvider();
		WorkflowWorker? worker = null;
		if (withWorker)
		{
			worker = provider.GetRequiredService<WorkflowWorker>();
			await worker.StartAsync(limit.Token).ConfigureAwait(true);

			// The worker lists itself in the background, and the relay counts as unserved until it has.
			IWorkflowWorkerRegistry? registry = provider.GetRequiredService<IWorkflowStore>() as IWorkflowWorkerRegistry;
			while (!await EventRelay.IsServedAsync(registry, limit.Token).ConfigureAwait(true))
			{
				await Task.Delay(TimeSpan.FromMilliseconds(5), limit.Token).ConfigureAwait(true);
			}
		}

		return new TriggerTestHost(provider, faults, worker, limit);
	}

	public static WorkflowTriggerMessage Message(
		string body = """{"orderId":"order-1"}""",
		string? messageId = "m-1",
		Dictionary<string, string>? headers = null)
		=> new(messageId, "created", "application/json", Encoding.UTF8.GetBytes(body), headers ?? [], DateTimeOffset.UnixEpoch);

	/// <summary>
	/// Records the input of every start and lets the call through. The store holds no input before a worker has run the
	/// instance, so this is where a test sees what an instance was given.
	/// </summary>
	/// <param name="inputs">Where the JSON texts go.</param>
	/// <returns>A client fault that never throws.</returns>
	public static Func<MethodInfo, object?[]?, Exception?> Record(List<string?> inputs)
		=> (method, args) =>
		{
			if (method.Name == nameof(IWorkflowClient.StartWorkflowAsync))
			{
				inputs.Add(((PreSerializedPayload)args![3]!).Text);
			}

			return null;
		};

	/// <summary>Gets the instance id the design derives from a message key.</summary>
	/// <param name="key">The message key.</param>
	/// <returns><c>msg:orders:</c> and the lower case hexadecimal SHA-256 of the key in UTF-8.</returns>
	public static string DerivedId(string key)
		=> $"msg:{SUBSCRIPTION}:{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))}";

	public Task<WorkflowTriggerResult> DispatchAsync(WorkflowTriggerMessage message)
		=> DispatchUntilAsync(message, Token);

	public Task<WorkflowTriggerResult> DispatchUntilAsync(WorkflowTriggerMessage message, CancellationToken stop)
		=> _provider.GetRequiredService<IWorkflowTriggerDispatcher>().DispatchAsync(SUBSCRIPTION, message, stop);

	public Task<WorkflowTriggerResult> ProcessAsync(WorkflowTriggerMessage message)
		=> Processor.ProcessAsync(SUBSCRIPTION, message, Token);

	public Task<WorkflowSnapshot?> StateAsync(string instanceId)
		=> Client.GetStateAsync(instanceId, executionId: null, Token);

	public async Task<WorkflowSnapshot> FinishedAsync(string instanceId)
	{
		WorkflowSnapshot? state = await Client.WaitForCompletionAsync(instanceId, executionId: null, TimeSpan.FromSeconds(30), Token).ConfigureAwait(true);
		Assert.NotNull(state);
		return state;
	}

	/// <summary>Gets the names of the events the history of an instance records as received.</summary>
	/// <param name="instanceId">The instance.</param>
	/// <returns>A task completing with the names, in the order of the history.</returns>
	public async Task<IReadOnlyList<string>> EventsReceivedAsync(string instanceId)
	{
		WorkflowSnapshot? state = await StateAsync(instanceId).ConfigureAwait(true);
		string? executionId = state?.Instance.ExecutionId;
		Assert.NotNull(executionId);
		IReadOnlyList<WorkflowHistoryEnvelope> history = await _provider.GetRequiredService<IWorkflowStore>()
			.GetHistoryEventsAsync(instanceId, executionId, Token).ConfigureAwait(true);

		return
		[
			.. history
				.Select(static envelope => (WorkflowEvent)JsonPayloadSerializer.Default.Deserialize(envelope.Payload, typeof(WorkflowEvent))!)
				.OfType<EventRaisedRecord>()
				.Select(static raised => raised.Name),
		];
	}

	public async ValueTask DisposeAsync()
	{
		if (_worker is not null)
		{
			await _worker.StopAsync(forced: true, CancellationToken.None).ConfigureAwait(false);
		}

		await _provider.DisposeAsync().ConfigureAwait(false);
		_limit.Dispose();
	}
}

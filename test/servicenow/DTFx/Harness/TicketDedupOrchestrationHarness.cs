// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Command;
using DurableTask.Core.History;

using LLL.DurableTask.Core.Serializing;
using LLL.DurableTask.EFCore;

using Microsoft.Extensions.Hosting;

using Newtonsoft.Json;

namespace GoldBull.ServiceNow.DTFx.Harness;

/// <summary>
/// Runs the ticket-dedup orchestrations on a real, in-process Durable Task engine (LLL EFCore in-memory storage and the LLL worker) against fake activities, and replays each finished
/// history offline to prove the bodies are deterministic.
/// </summary>
/// <remarks>
/// <para>
/// Replay covers the started instance, every execution of a continue-as-new chain, and every child orchestration the executions started, recursively.
/// </para>
/// <para>
/// Timers and retry intervals are real time: the orchestration inputs expose them so tests use milliseconds. The engine keeps a running orchestration in memory (an "extended session"), so a
/// live run never replays its body; replay is exercised by feeding the finished history, as past events, to a fresh <see cref="TaskOrchestrationExecutor"/> and comparing its completion with the
/// live result. A body that took a different decision on replay (a time-, random-, or state-dependent branch) makes that executor throw.
/// </para>
/// <para>
/// The (name, version) to type map used for replay holds every attributed orchestration of the orchestration assembly <em>and</em> of this test assembly, so an orchestration a test derives from the
/// public base class is replay-checked like the default one.
/// </para>
/// </remarks>
internal sealed class TicketDedupOrchestrationHarness : IAsyncDisposable
{
	private static readonly Dictionary<(string Name, string Version), Type> _orchestrationTypes = FindOrchestrationTypes();

	private static readonly TypelessJsonDataConverter _converter = new();

	private readonly ServiceProvider _provider;
	private readonly IReadOnlyList<IHostedService> _hostedServices;
	private readonly TaskHubClient _client;
	private readonly HarnessOptions _options;

	private TicketDedupOrchestrationHarness(
		ServiceProvider provider,
		IReadOnlyList<IHostedService> hostedServices,
		TaskHubClient client,
		Dictionary<string, FakeTicketDedupClient> clients,
		HarnessOptions options)
	{
		_provider = provider;
		_hostedServices = hostedServices;
		_client = client;
		Clients = clients;
		_options = options;
	}

	private static Dictionary<(string Name, string Version), Type> FindOrchestrationTypes()
	{
		Assembly[] assemblies = [typeof(ServiceNowDTFxDurableTaskWorkerBuilderExtensions).Assembly, typeof(TicketDedupOrchestrationHarness).Assembly];
		return assemblies
			.SelectMany(static assembly => assembly.GetTypes())
			.Select(static type => (Type: type, Attribute: type.GetCustomAttribute<OrchestrationAttribute>()))
			.Where(static pair => pair.Attribute is not null)
			.ToDictionary(static pair => (pair.Attribute!.Name!, pair.Attribute.Version!), static pair => pair.Type);
	}

	/// <summary>
	/// Gets the fake ITSM activities, by service key. The default instance is under <see cref="DEFAULT_KEY"/>.
	/// </summary>
	/// <value>The fakes.</value>
	public IReadOnlyDictionary<string, FakeTicketDedupClient> Clients { get; }

	/// <summary>The key under which the fake of the default ITSM instance (a run without a service key) is listed in <see cref="Clients"/>.</summary>
	public const string DEFAULT_KEY = "default";

	/// <summary>
	/// Gets the fake of the default ITSM instance, the one a run without a service key uses.
	/// </summary>
	/// <value>The fake.</value>
	public FakeTicketDedupClient Default => Clients[DEFAULT_KEY];

	/// <summary>
	/// Starts an engine with its worker, the default ticket-dedup orchestration, and the fake activities.
	/// </summary>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The running harness. Dispose it to stop the worker and the hosted services.</returns>
	/// <remarks>When the start fails, the hosted services already started are stopped and the service provider is disposed before the failure is thrown.</remarks>
	public static async Task<TicketDedupOrchestrationHarness> StartAsync(HarnessOptions? options = null)
	{
		options ??= new HarnessOptions();
		ServiceCollection services = new();

		services.AddLogging();
		services.AddDurableTaskEFCoreStorage(o =>
		{
			o.PollingInterval.Initial = 10;
			o.PollingInterval.Max = 50;
		}).UseInMemoryDatabase("itsm-" + Guid.NewGuid().ToString("N"));

		Dictionary<string, FakeTicketDedupClient> clients = new(StringComparer.Ordinal);
		FakeTicketDedupClient defaultClient = new(DEFAULT_KEY);
		clients[DEFAULT_KEY] = defaultClient;
		services.AddSingleton<ITicketDedupActivities>(defaultClient);
		foreach (string key in options.ServiceKeys)
		{
			FakeTicketDedupClient keyed = new(key);
			clients[key] = keyed;
			services.AddKeyedSingleton<ITicketDedupActivities>(key, keyed);
		}

		options.ConfigureServices?.Invoke(services);
		services.AddDurableTaskWorker(builder =>
		{
			_ = builder.AddITSMTicketDedupOrchestration();
			_ = builder.AddAnnotatedActivitiesFromInterface<ITicketDedupActivities>();
			foreach (string key in options.ServiceKeys)
			{
				_ = builder.AddAnnotatedActivitiesFromInterface<ITicketDedupActivities>(key);
			}

			options.ConfigureWorker?.Invoke(builder);
		});

		ServiceProvider provider = services.BuildServiceProvider();
		List<IHostedService> started = [];
		try
		{
			foreach (IHostedService hosted in provider.GetServices<IHostedService>())
			{
				await hosted.StartAsync(CancellationToken.None).ConfigureAwait(false);
				started.Add(hosted);
			}

			TaskHubClient client = new(provider.GetRequiredService<IOrchestrationServiceClient>(), _converter);
			return new TicketDedupOrchestrationHarness(provider, started, client, clients, options);
		}
		catch
		{
			await StopAndDisposeAsync(started, provider).ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>
	/// Starts an orchestration without waiting for it.
	/// </summary>
	/// <param name="name">The orchestration name.</param>
	/// <param name="version">The orchestration version.</param>
	/// <param name="input">The input.</param>
	/// <returns>The started instance.</returns>
	public Task<OrchestrationInstance> StartOrchestrationAsync(string name, string version, object input)
		=> _client.CreateOrchestrationInstanceAsync(name, version, Guid.NewGuid().ToString("N"), input);

	/// <summary>
	/// Runs an orchestration to a final state and, when enabled, replays its history offline.
	/// </summary>
	/// <typeparam name="TOutput">The result type.</typeparam>
	/// <param name="name">The orchestration name.</param>
	/// <param name="version">The orchestration version.</param>
	/// <param name="input">The input.</param>
	/// <param name="cancellationToken">A token that cancels the wait.</param>
	/// <returns>The run; check <see cref="HarnessRun{TOutput}.State"/> when a failure is expected.</returns>
	public async Task<HarnessRun<TOutput>> RunAsync<TOutput>(string name, string version, object input, CancellationToken cancellationToken)
		where TOutput : class
	{
		OrchestrationInstance instance = await StartOrchestrationAsync(name, version, input).ConfigureAwait(false);
		OrchestrationState state = await _client.WaitForOrchestrationAsync(instance, _options.RunTimeout, cancellationToken).ConfigureAwait(false)
			?? throw new TimeoutException($"The orchestration '{name}' did not finish within {_options.RunTimeout}.");

		if (_options.ReplayAfterRun)
		{
			await ReplayAllExecutionsAsync(instance.InstanceId, []).ConfigureAwait(false);
		}

		TOutput? output = state.OrchestrationStatus == OrchestrationStatus.Completed ? _converter.Deserialize<TOutput>(state.Output) : null;
		return new HarnessRun<TOutput>(state, output);
	}

	/// <summary>
	/// Runs the default ticket-dedup orchestration to a final state.
	/// </summary>
	/// <param name="input">The input.</param>
	/// <param name="cancellationToken">A token that cancels the wait.</param>
	/// <returns>The run.</returns>
	public Task<HarnessRun<TicketDedupResultV1>> RunDefaultAsync(TicketDedupInputV1 input, CancellationToken cancellationToken)
		=> RunAsync<TicketDedupResultV1>(ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_NAME, ServiceNowDTFxConstants.ORCH_TICKET_DEDUP_VERSION, input, cancellationToken);

	/// <summary>
	/// Gets the history of one execution.
	/// </summary>
	/// <param name="instance">The instance, including its execution id.</param>
	/// <returns>The history events, in order.</returns>
	public async Task<IReadOnlyList<HistoryEvent>> GetHistoryAsync(OrchestrationInstance instance)
	{
		string json = await _client.GetOrchestrationHistoryAsync(instance).ConfigureAwait(false);
		JsonSerializerSettings settings = new();
		settings.Converters.Add(new HistoryEventConverter());
		return JsonConvert.DeserializeObject<List<HistoryEvent>>(json, settings) ?? [];
	}

	/// <summary>
	/// Replays the history of an execution offline, as a fresh worker would after a restart.
	/// </summary>
	/// <param name="orchestration">The orchestration to replay it on.</param>
	/// <param name="history">The recorded history.</param>
	/// <returns>The completion action the replay produced, or <see langword="null"/> when the replayed body did not complete.</returns>
	/// <exception cref="NonDeterministicOrchestrationException">The body's decisions differ from the history.</exception>
	public static OrchestrationCompleteOrchestratorAction? Replay(TaskOrchestration orchestration, IReadOnlyList<HistoryEvent> history)
	{
		OrchestrationRuntimeState runtimeState = new([.. history]);
		TaskOrchestrationExecutor executor = new(runtimeState, orchestration, BehaviorOnContinueAsNew.Carryover, ErrorPropagationMode.SerializeExceptions);
		OrchestratorExecutionResult result = executor.Execute();
		return result.Actions.OfType<OrchestrationCompleteOrchestratorAction>().SingleOrDefault();
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		// Forced first, so that the worker's hosted service finds it stopped and does not wait for running work.
		await _provider.GetRequiredService<TaskHubWorker>().StopAsync(isForced: true).ConfigureAwait(false);
		await StopAndDisposeAsync(_hostedServices, _provider).ConfigureAwait(false);
	}

	/// <summary>
	/// Stops the hosted services in the reverse of their start order, as a host does, and disposes the provider.
	/// </summary>
	private static async Task StopAndDisposeAsync(IReadOnlyList<IHostedService> started, ServiceProvider provider)
	{
		try
		{
			for (int index = started.Count - 1; index >= 0; index--)
			{
				await started[index].StopAsync(CancellationToken.None).ConfigureAwait(false);
			}
		}
		finally
		{
			await provider.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Compares what a replay of an execution decided with what the live run recorded: the same final status, and the same result (the output of a completed run, the failure message of a
	/// failed one). The result of a failed run is its message, not the serialized exception, whose stack trace differs between the live and the replay path.
	/// </summary>
	private static void AssertReplayMatchesLiveRun(OrchestrationState execution, IReadOnlyList<HistoryEvent> history, OrchestrationCompleteOrchestratorAction? completion)
	{
		string who = $"'{execution.Name}' (execution {execution.OrchestrationInstance.ExecutionId})";
		OrchestrationStatus live = execution.OrchestrationStatus;
		if (completion is null)
		{
			throw new InvalidOperationException($"Replaying {who} did not complete although the live run did ({live}).");
		}

		if (completion.OrchestrationStatus != live)
		{
			throw new InvalidOperationException($"Replaying {who} ended as {completion.OrchestrationStatus}, but the live run ended as {live}.");
		}

		ExecutionCompletedEvent? recorded = history.OfType<ExecutionCompletedEvent>().LastOrDefault();
		if (recorded is null || recorded.OrchestrationStatus != live)
		{
			throw new InvalidOperationException($"The history of {who} does not record the completion the live run reports ({live}); it cannot be compared with the replay.");
		}

		if (completion.Result != recorded.Result)
		{
			throw new InvalidOperationException($"Replaying {who} ({live}) produced a different result than the live run.{Environment.NewLine}live:   {recorded.Result}{Environment.NewLine}replay: {completion.Result}");
		}

		if (live == OrchestrationStatus.Completed && completion.Result != execution.Output)
		{
			throw new InvalidOperationException($"Replaying {who} produced a different result than the output the live run stored.{Environment.NewLine}live:   {execution.Output}{Environment.NewLine}replay: {completion.Result}");
		}
	}

	private async Task ReplayAllExecutionsAsync(string instanceId, HashSet<string> replayed)
	{
		if (!replayed.Add(instanceId))
		{
			return;
		}

		foreach (OrchestrationState execution in (await _client.GetOrchestrationStateAsync(instanceId, allExecutions: true).ConfigureAwait(false)).OrderBy(static state => state.CreatedTime))
		{
			IReadOnlyList<HistoryEvent> history = await GetHistoryAsync(execution.OrchestrationInstance).ConfigureAwait(false);
			Type type = _orchestrationTypes[(execution.Name, execution.Version)];
			TaskOrchestration orchestration = (TaskOrchestration)ActivatorUtilities.CreateInstance(_provider, type);

			OrchestrationCompleteOrchestratorAction? completion = Replay(orchestration, history);
			AssertReplayMatchesLiveRun(execution, history, completion);

			// Every child orchestration the execution started is replayed too, with all of its own executions.
			foreach (SubOrchestrationInstanceCreatedEvent child in history.OfType<SubOrchestrationInstanceCreatedEvent>())
			{
				await ReplayAllExecutionsAsync(child.InstanceId, replayed).ConfigureAwait(false);
			}
		}
	}
}

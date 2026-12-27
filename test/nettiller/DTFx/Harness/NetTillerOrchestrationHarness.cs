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

namespace GoldBull.NetTiller.DTFx.Harness;

/// <summary>
/// Runs the NetTiller orchestrations on a real, in-process Durable Task engine (LLL EFCore in-memory storage and the LLL
/// worker) against fake activities, and replays each finished history offline to prove the bodies are deterministic.
/// </summary>
/// <remarks>
/// <para>
/// Replay covers the started instance, every execution of a continue-as-new chain, and every child orchestration the
/// executions started, recursively.
/// </para>
/// <para>
/// Timers, retry intervals, and polling are real time: the orchestration inputs expose them so tests use milliseconds.
/// The engine keeps a running orchestration in memory (an "extended session"), so a live run never replays its body;
/// replay is exercised by feeding the finished history, as past events, to a fresh <see cref="TaskOrchestrationExecutor"/>
/// and comparing its completion with the live result. A body that took a different decision on replay (a time-, random-,
/// or state-dependent branch) makes that executor throw.
/// </para>
/// </remarks>
internal sealed class NetTillerOrchestrationHarness : IAsyncDisposable
{
	private static readonly Dictionary<(string Name, string Version), Type> _orchestrationTypes = typeof(NetTillerDTFxDurableTaskWorkerBuilderExtensions).Assembly
		.GetTypes()
		.Select(static type => (Type: type, Attribute: type.GetCustomAttribute<OrchestrationAttribute>()))
		.Where(static pair => pair.Attribute is not null)
		.ToDictionary(static pair => (pair.Attribute!.Name!, pair.Attribute.Version!), static pair => pair.Type);

	private static readonly TypelessJsonDataConverter _converter = new();

	private readonly ServiceProvider _provider;
	private readonly TaskHubClient _client;
	private readonly HarnessOptions _options;
	private readonly Dictionary<(string Name, string Version), Type> _extraOrchestrationTypes;
	private readonly ConcurrentQueue<string> _replayedOrchestrations = new();

	private NetTillerOrchestrationHarness(ServiceProvider provider, TaskHubClient client, FakeFleet fleet, HarnessOptions options, Dictionary<(string Name, string Version), Type> extraOrchestrationTypes)
	{
		_provider = provider;
		_client = client;
		Fleet = fleet;
		_options = options;
		_extraOrchestrationTypes = extraOrchestrationTypes;
	}

	/// <summary>Gets the fake devices and the call log.</summary>
	public FakeFleet Fleet { get; }

	/// <summary>
	/// Gets the orchestrations the replay check has replayed so far, one entry per execution, as <c>name@version</c>, in the order they were replayed (a parent before its children). A run is replayed
	/// when <see cref="HarnessOptions.ReplayAfterRun"/> is set, together with every child it started, so a test can say which orchestrations a run proved replayable.
	/// </summary>
	public IReadOnlyList<string> ReplayedOrchestrations => [.. _replayedOrchestrations];

	/// <summary>
	/// Starts an engine with its worker and the fake activities.
	/// </summary>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A token that cancels the start of the hosted services.</param>
	/// <returns>The running harness. Dispose it to stop the worker.</returns>
	/// <remarks>A hosted service that fails to start leaves nothing behind: the services started before it are stopped, the provider is disposed and the failure reaches the caller.</remarks>
	public static async Task<NetTillerOrchestrationHarness> StartAsync(HarnessOptions? options = null, CancellationToken cancellationToken = default)
	{
		options ??= new HarnessOptions();
		FakeFleet fleet = new();
		ServiceCollection services = new();

		services.AddLogging();
		services.AddDurableTaskEFCoreStorage(o =>
		{
			o.PollingInterval.Initial = 10;
			o.PollingInterval.Max = 50;
		}).UseInMemoryDatabase("nettiller-" + Guid.NewGuid().ToString("N"));

		List<string?> domains = [null, .. options.Domains];
		foreach (string? domain in domains)
		{
			FakeNetTillerActivities activities = new(fleet, domain ?? "default");
			if (domain is null)
			{
				services.AddSingleton<INetTillerCommandActivities>(activities);
				services.AddSingleton<INetTillerConfigActivities>(activities);
			}
			else
			{
				services.AddKeyedSingleton<INetTillerCommandActivities>(domain, activities);
				services.AddKeyedSingleton<INetTillerConfigActivities>(domain, activities);
			}
		}

		Dictionary<(string, string), Type> extra = [];
		services.AddDurableTaskWorker(builder =>
		{
			if (options.OrchestrationTypes is null)
			{
				_ = builder.AddNetTillerOrchestrations();
			}
			else
			{
				foreach (Type type in options.OrchestrationTypes)
				{
					_ = builder.AddAnnotatedOrchestrationsFrom(type);
					OrchestrationAttribute attribute = type.GetCustomAttribute<OrchestrationAttribute>()!;
					extra[(attribute.Name!, attribute.Version!)] = type;
				}
			}

			foreach (string? domain in domains)
			{
				_ = builder.AddAnnotatedActivitiesFromInterface<INetTillerCommandActivities>(domain);
				_ = builder.AddAnnotatedActivitiesFromInterface<INetTillerConfigActivities>(domain);
			}
		});

		options.ConfigureServices?.Invoke(services);
		ServiceProvider provider = services.BuildServiceProvider();
		List<IHostedService> started = [];
		try
		{
			foreach (IHostedService hosted in provider.GetServices<IHostedService>())
			{
				await hosted.StartAsync(cancellationToken).ConfigureAwait(false);
				started.Add(hosted);
			}

			TaskHubClient client = new(provider.GetRequiredService<IOrchestrationServiceClient>(), _converter);
			return new NetTillerOrchestrationHarness(provider, client, fleet, options, extra);
		}
		catch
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

			throw;
		}
	}

	/// <summary>
	/// Starts an orchestration without waiting for it.
	/// </summary>
	/// <param name="name">The orchestration name.</param>
	/// <param name="version">The orchestration version.</param>
	/// <param name="input">The input.</param>
	/// <param name="cancellationToken">A token that cancels the wait for the start.</param>
	/// <returns>The started instance.</returns>
	public Task<OrchestrationInstance> StartOrchestrationAsync(string name, string version, object input, CancellationToken cancellationToken = default)
		=> _client.CreateOrchestrationInstanceAsync(name, version, Guid.NewGuid().ToString("N"), input).WaitAsync(cancellationToken);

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
		OrchestrationInstance instance = await StartOrchestrationAsync(name, version, input, cancellationToken).ConfigureAwait(false);
		return await FinishAsync<TOutput>(instance, name, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Starts an orchestration, terminates it from outside at once, and, when enabled, replays its history offline like <see cref="RunAsync{TOutput}"/> does.
	/// </summary>
	/// <typeparam name="TOutput">The result type.</typeparam>
	/// <param name="name">The orchestration name.</param>
	/// <param name="version">The orchestration version.</param>
	/// <param name="input">The input.</param>
	/// <param name="reason">The reason given to the termination.</param>
	/// <param name="cancellationToken">A token that cancels the wait.</param>
	/// <returns>The run, which ended as <see cref="OrchestrationStatus.Terminated"/> and has no output.</returns>
	public async Task<HarnessRun<TOutput>> TerminateAsync<TOutput>(string name, string version, object input, string reason, CancellationToken cancellationToken)
		where TOutput : class
	{
		OrchestrationInstance instance = await StartOrchestrationAsync(name, version, input, cancellationToken).ConfigureAwait(false);
		await _client.TerminateInstanceAsync(instance, reason).WaitAsync(cancellationToken).ConfigureAwait(false);
		return await FinishAsync<TOutput>(instance, name, cancellationToken).ConfigureAwait(false);
	}

	private async Task<HarnessRun<TOutput>> FinishAsync<TOutput>(OrchestrationInstance instance, string name, CancellationToken cancellationToken)
		where TOutput : class
	{
		OrchestrationState? state = await _client.WaitForOrchestrationAsync(instance, _options.RunTimeout, cancellationToken).ConfigureAwait(false)
			?? throw new TimeoutException($"The orchestration '{name}' did not finish within {_options.RunTimeout}.");

		// A run that continued as new finishes in a later execution; wait for the chain to end. Each successor is waited for by its execution id: LLL 1.6.1 looks an instance up without one by joining two tables in two
		// reads, which on the in-memory store finds nothing when a continuation commits between them, and then dereferences the missing state.
		HashSet<string> followed = [instance.ExecutionId];
		while (state.OrchestrationStatus == OrchestrationStatus.ContinuedAsNew)
		{
			// The successor is stored by the same save that marks its predecessor, so it is already there.
			OrchestrationInstance successor = (await GetExecutionsAsync(instance.InstanceId).ConfigureAwait(false))
				.Select(static execution => execution.OrchestrationInstance)
				.First(execution => followed.Add(execution.ExecutionId));
			state = await _client.WaitForOrchestrationAsync(successor, _options.RunTimeout, cancellationToken).ConfigureAwait(false)
				?? throw new TimeoutException($"The orchestration '{name}' did not finish within {_options.RunTimeout}.");
		}

		if (_options.ReplayAfterRun)
		{
			await ReplayAllExecutionsAsync(instance.InstanceId, []).ConfigureAwait(false);
		}

		TOutput? output = state.OrchestrationStatus == OrchestrationStatus.Completed ? _converter.Deserialize<TOutput>(state.Output) : null;
		return new HarnessRun<TOutput>(state, output);
	}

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
	/// Lists every execution of an instance (a continue-as-new chain has several), oldest first.
	/// </summary>
	/// <param name="instanceId">The instance id.</param>
	/// <returns>The states of the executions.</returns>
	public async Task<IReadOnlyList<OrchestrationState>> GetExecutionsAsync(string instanceId)
		=> [.. (await _client.GetOrchestrationStateAsync(instanceId, allExecutions: true).ConfigureAwait(false)).OrderBy(static state => state.CreatedTime)];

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
		await _provider.GetRequiredService<TaskHubWorker>().StopAsync(isForced: true).ConfigureAwait(false);
		await _provider.DisposeAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Compares what a replay of an execution decided with what the live run recorded: the same final status, and the same result (the output of a completed run, the new input of
	/// a run that continued as new, the failure message of a failed one). The result of a failed run is its message, not the serialized exception, whose stack trace differs between
	/// the live and the replay path. An execution that was terminated from outside is not decided by the body, so only its completion is required.
	/// </summary>
	private static void AssertReplayMatchesLiveRun(OrchestrationState execution, IReadOnlyList<HistoryEvent> history, OrchestrationCompleteOrchestratorAction? completion)
	{
		string who = $"'{execution.Name}' (execution {execution.OrchestrationInstance.ExecutionId})";
		OrchestrationStatus live = execution.OrchestrationStatus;
		if (completion is null)
		{
			throw new InvalidOperationException($"Replaying {who} did not complete although the live run did ({live}).");
		}

		if (live is OrchestrationStatus.Terminated)
		{
			return;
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

		foreach (OrchestrationState execution in await GetExecutionsAsync(instanceId).ConfigureAwait(false))
		{
			IReadOnlyList<HistoryEvent> history = await GetHistoryAsync(execution.OrchestrationInstance).ConfigureAwait(false);
			(string Name, string Version) key = (execution.Name, execution.Version);
			Type type = _extraOrchestrationTypes.TryGetValue(key, out Type? extra) ? extra : _orchestrationTypes[key];
			TaskOrchestration orchestration = (TaskOrchestration)Activator.CreateInstance(type, nonPublic: true)!;

			OrchestrationCompleteOrchestratorAction? completion = Replay(orchestration, history);
			AssertReplayMatchesLiveRun(execution, history, completion);
			_replayedOrchestrations.Enqueue($"{execution.Name}@{execution.Version}");

			// Every child orchestration the execution started is replayed too, with all of its own executions.
			foreach (SubOrchestrationInstanceCreatedEvent child in history.OfType<SubOrchestrationInstanceCreatedEvent>())
			{
				await ReplayAllExecutionsAsync(child.InstanceId, replayed).ConfigureAwait(false);
			}
		}
	}
}

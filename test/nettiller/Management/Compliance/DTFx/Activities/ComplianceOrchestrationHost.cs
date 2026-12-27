// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using DurableTask.Core.Command;
using DurableTask.Core.History;

using LLL.DurableTask.Core.Serializing;
using LLL.DurableTask.EFCore;

using Microsoft.Extensions.Hosting;

using Newtonsoft.Json;

namespace GoldBull.NetTiller.Management.Compliance.DTFx.Activities;

/// <summary>
/// A <see cref="ComplianceActivityHost"/> whose worker runs, on the in-process engine, so that a test runs an
/// orchestration that the verb registered and reads what the engine stored.
/// </summary>
internal sealed class ComplianceOrchestrationHost : IAsyncDisposable
{
	private static readonly TypelessJsonDataConverter _converter = new();

	private const string ORCHESTRATIONS = "GoldBull.NetTiller.Management.Compliance.DTFx";

	private readonly TaskHubClient _client;

	private ComplianceOrchestrationHost(IEnumerable<ListInventorySource> sources)
	{
		Host = new ComplianceActivityHost(sources, static services =>
		{
			_ = services.AddLogging();
			_ = services.AddDurableTaskEFCoreStorage().UseInMemoryDatabase("compliance-" + Guid.NewGuid().ToString("N"));
		});
		_client = new TaskHubClient(Host.Services.GetRequiredService<IOrchestrationServiceClient>(), _converter);
	}

	/// <summary>Gets the host with the devices, archives and sinks.</summary>
	internal ComplianceActivityHost Host { get; }

	/// <summary>Builds a host over the sources and starts its worker.</summary>
	internal static async Task<ComplianceOrchestrationHost> StartAsync(IEnumerable<ListInventorySource> sources, CancellationToken cancellationToken)
	{
		ComplianceOrchestrationHost orchestrations = new(sources);
		try
		{
			foreach (IHostedService hosted in orchestrations.Host.Services.GetServices<IHostedService>())
			{
				await hosted.StartAsync(cancellationToken).ConfigureAwait(false);
			}

			return orchestrations;
		}
		catch
		{
			await orchestrations.Host.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>Runs an orchestration to its end.</summary>
	/// <returns>The final state and the history of its last execution.</returns>
	internal async Task<(OrchestrationState State, IReadOnlyList<HistoryEvent> History, string HistoryJson)> RunAsync(
		string name,
		string version,
		object input,
		CancellationToken cancellationToken)
	{
		OrchestrationInstance instance = await _client.CreateOrchestrationInstanceAsync(name, version, Guid.NewGuid().ToString("N"), input)
			.WaitAsync(cancellationToken).ConfigureAwait(false);

		// Each execution that a continuation starts is waited for by its execution id: LLL 1.6.1 looks an instance up without one by joining two tables in two reads, which on the in-memory store finds nothing when a
		// continuation commits between them, and then dereferences the missing state.
		HashSet<string> followed = [instance.ExecutionId];
		OrchestrationInstance current = instance;
		OrchestrationState state;
		while (true)
		{
			state = await _client.WaitForOrchestrationAsync(current, TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(false)
				?? throw new TimeoutException($"The orchestration '{name}' did not finish within 30 seconds.");
			if (state.OrchestrationStatus != OrchestrationStatus.ContinuedAsNew)
			{
				break;
			}

			// The successor is stored by the same save that marks its predecessor, so it is already there.
			current = (await _client.GetOrchestrationStateAsync(instance.InstanceId, allExecutions: true).ConfigureAwait(false))
				.Select(static execution => execution.OrchestrationInstance)
				.First(execution => followed.Add(execution.ExecutionId));
		}

		string json = await _client.GetOrchestrationHistoryAsync(state.OrchestrationInstance).ConfigureAwait(false);
		return (state, Read(json), json);
	}

	private static List<HistoryEvent> Read(string json)
	{
		JsonSerializerSettings settings = new();
		settings.Converters.Add(new HistoryEventConverter());
		return JsonConvert.DeserializeObject<List<HistoryEvent>>(json, settings) ?? [];
	}

	/// <summary>Starts an orchestration that is not expected to end, and reads what it did in a given time.</summary>
	/// <returns>The state and the history at the end of that time.</returns>
	internal async Task<(OrchestrationState State, IReadOnlyList<HistoryEvent> History)> RunForAsync(string name, object input, TimeSpan time, CancellationToken cancellationToken)
	{
		OrchestrationInstance instance = await _client.CreateOrchestrationInstanceAsync(name, "V1", Guid.NewGuid().ToString("N"), input)
			.WaitAsync(cancellationToken).ConfigureAwait(false);
		await Task.Delay(time, cancellationToken).ConfigureAwait(false);
		OrchestrationState state = await _client.GetOrchestrationStateAsync(instance.InstanceId).ConfigureAwait(false)
			?? throw new InvalidOperationException($"The engine holds no orchestration '{name}'.");
		string json = await _client.GetOrchestrationHistoryAsync(state.OrchestrationInstance).ConfigureAwait(false);
		return (state, Read(json));
	}

	/// <summary>Runs an orchestration that has to complete, and reads its result.</summary>
	internal async Task<TResult> ResultOfAsync<TResult>(string name, object input, CancellationToken cancellationToken)
	{
		(OrchestrationState state, IReadOnlyList<HistoryEvent> history, string json) = await RunAsync(name, "V1", input, cancellationToken).ConfigureAwait(false);
		Assert.True(state.OrchestrationStatus == OrchestrationStatus.Completed, $"{state.OrchestrationStatus}: {state.Output}");
		AssertHoldsNoConfigurationOrSecret(json);
		AssertReplays(name, history);
		return _converter.Deserialize<TResult>(state.Output);
	}

	// The engine registers the class behind a wrapper that needs a running worker, so the replay creates the class itself.
	private static TaskOrchestration Create(string name)
	{
		Type type = Assembly.Load(ORCHESTRATIONS).GetTypes()
			.Single(candidate => candidate.GetCustomAttribute<OrchestrationAttribute>()?.Name == name);
		return (TaskOrchestration)Activator.CreateInstance(type, nonPublic: true)!;
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await Host.Services.GetRequiredService<TaskHubWorker>().StopAsync(isForced: true).ConfigureAwait(false);
		await Host.DisposeAsync().ConfigureAwait(false);
	}

	// Nothing that a run stored may hold a line of a configuration, a secret or the address of a device.
	private static void AssertHoldsNoConfigurationOrSecret(string historyJson) => Assert.All(
		(string[])
		[
			"transport input", "snmp-server", "branch-token", "service password-encryption", "line vty", "hostname edge",
			SampleConfiguration.COMMUNITY, SampleConfiguration.BRANCH_TOKEN, ".example.com",
			ComplianceActivityHost.DEFAULT_PASSWORD, ComplianceActivityHost.BRANCH_PASSWORD,
		],
		text => Assert.DoesNotContain(text, historyJson, StringComparison.OrdinalIgnoreCase));

	// Without its recorded end, the body has to replay every event and then ask for that same end.
	private static void AssertReplays(string name, IReadOnlyList<HistoryEvent> history)
	{
		ExecutionCompletedEvent recorded = history.OfType<ExecutionCompletedEvent>().Single();
		TaskOrchestration orchestration = Create(name);
		OrchestrationRuntimeState replayed = new([.. history.Where(static item => item is not ExecutionCompletedEvent)]);

		IReadOnlyList<OrchestratorAction> actions = [.. new TaskOrchestrationExecutor(replayed, orchestration, BehaviorOnContinueAsNew.Carryover, ErrorPropagationMode.SerializeExceptions).Execute().Actions];

		OrchestrationCompleteOrchestratorAction completion = Assert.IsType<OrchestrationCompleteOrchestratorAction>(Assert.Single(actions));
		Assert.Equal(recorded.OrchestrationStatus, completion.OrchestrationStatus);
		Assert.Equal(recorded.Result, completion.Result);
	}
}

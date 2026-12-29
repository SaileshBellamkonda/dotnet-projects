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

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities;

/// <summary>One finished run of the orchestration.</summary>
/// <param name="State">The final state.</param>
/// <param name="History">The history.</param>
/// <param name="Result">The result, or <see langword="null"/> when the orchestration failed.</param>
internal sealed record NetConfOrchestrationRun(OrchestrationState State, IReadOnlyList<HistoryEvent> History, NetConfApplyWithVerificationResultV1? Result);

/// <summary>What a replay decided.</summary>
/// <param name="Status">The status it ended with, or <see langword="null"/> when it did not end.</param>
/// <param name="Result">The completion it ended with.</param>
/// <param name="NewActions">The actions that the history does not hold.</param>
internal sealed record NetConfReplay(OrchestrationStatus? Status, string? Result, IReadOnlyList<OrchestratorAction> NewActions);

/// <summary>
/// A real, in-process Durable Task engine (in-memory storage and the worker) with the activities of the RESTCONF satellite registered by its verb, the fake client of the tests behind them, and the test orchestrations.
/// </summary>
/// <remarks>
/// <para>
/// It follows the harness of NetTiller.DTFx, which this project cannot reference: a live run does not replay its body (the engine keeps a running orchestration in memory), so replay is exercised by feeding the recorded history, as past events, to a fresh
/// executor, as a worker does after a restart, and comparing what it decides with what the live run recorded. Timers and retry intervals are real time, in milliseconds.
/// </para>
/// </remarks>
internal sealed class NetConfOrchestrationHost : IAsyncDisposable
{
	private static readonly TypelessJsonDataConverter _converter = new();

	private static readonly HashSet<string> _dates = new(["Timestamp", "FireAt", "ScheduledStartTime"], StringComparer.OrdinalIgnoreCase);

	private readonly ServiceProvider _provider;
	private readonly TaskHubClient _client;

	private NetConfOrchestrationHost(ServiceProvider provider, TaskHubClient client, NetConfFakeClient fake)
	{
		_provider = provider;
		_client = client;
		Client = fake;
	}

	/// <summary>Gets the client that stands for the device.</summary>
	internal NetConfFakeClient Client { get; }

	/// <summary>Starts an engine with its worker.</summary>
	/// <param name="cancellationToken">A token that cancels the start.</param>
	/// <returns>The running host. Dispose it to stop the worker.</returns>
	internal static async Task<NetConfOrchestrationHost> StartAsync(CancellationToken cancellationToken)
	{
		NetConfFakeClient fake = new();
		ServiceCollection services = NetConfActivityHost.NewServices();
		_ = services.AddNetTiller(options =>
		{
			options.Host = NetConfActivityHost.HOST;
			options.Password = NetConfActivityHost.PASSWORD;
		}).UseNetConfProtocol();
		_ = services.AddSingleton<INetConfClient>(fake);
		_ = services.AddDurableTaskWorker(static builder => builder.AddNetTillerNetConfActivities().AddNetTillerNetConfOrchestrations());

		ServiceProvider provider = services.BuildServiceProvider();
		List<IHostedService> started = [];
		try
		{
			foreach (IHostedService hosted in provider.GetServices<IHostedService>())
			{
				await hosted.StartAsync(cancellationToken).ConfigureAwait(false);
				started.Add(hosted);
			}

			return new NetConfOrchestrationHost(provider, new TaskHubClient(provider.GetRequiredService<IOrchestrationServiceClient>(), _converter), fake);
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

	/// <summary>Runs the shipped orchestration over a recorded history, without an engine and without a device.</summary>
	/// <param name="history">The history.</param>
	/// <returns>What the replay decided.</returns>
	internal static NetConfReplay Replay(IReadOnlyList<HistoryEvent> history)
	{
		ArgumentNullException.ThrowIfNull(history);

		Type type = typeof(NetConfDTFxDurableTaskWorkerBuilderExtensions).Assembly.GetTypes()
			.Single(static candidate => candidate.GetCustomAttribute<OrchestrationAttribute>()?.Name == NetConfOrchestrationNames.ORCHESTRATION_NETCONF_APPLY_WITH_VERIFICATION_NAME);
		TaskOrchestration orchestration = (TaskOrchestration)Activator.CreateInstance(type, nonPublic: true)!;
		TaskOrchestrationExecutor executor = new(new OrchestrationRuntimeState([.. history]), orchestration, BehaviorOnContinueAsNew.Carryover, ErrorPropagationMode.SerializeExceptions);
		IReadOnlyList<OrchestratorAction> actions = [.. executor.Execute().Actions];
		OrchestrationCompleteOrchestratorAction? completion = actions.OfType<OrchestrationCompleteOrchestratorAction>().SingleOrDefault();
		return new NetConfReplay(completion?.OrchestrationStatus, completion?.Result, [.. actions.Where(static action => action is not OrchestrationCompleteOrchestratorAction)]);
	}

	/// <summary>Runs the shipped orchestration to its end on the in-process engine.</summary>
	/// <param name="input">The input.</param>
	/// <param name="clockShift">How far the dates of the returned history are moved.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The final state, the history and the result.</returns>
	internal async Task<NetConfOrchestrationRun> RunAsync(NetConfApplyWithVerificationInputV1 input, TimeSpan clockShift, CancellationToken cancellationToken)
	{
		OrchestrationInstance instance = await _client.CreateOrchestrationInstanceAsync(
			NetConfOrchestrationNames.ORCHESTRATION_NETCONF_APPLY_WITH_VERIFICATION_NAME, NetConfOrchestrationNames.ORCHESTRATION_NETCONF_APPLY_WITH_VERIFICATION_VERSION, Guid.NewGuid().ToString("N"), input).WaitAsync(cancellationToken).ConfigureAwait(false);
		OrchestrationState state = await _client.WaitForOrchestrationAsync(instance, TimeSpan.FromSeconds(60), cancellationToken).ConfigureAwait(false)
			?? throw new TimeoutException("The orchestration did not finish within 60 seconds.");
		string json = await _client.GetOrchestrationHistoryAsync(instance).ConfigureAwait(false);
		if (clockShift != TimeSpan.Zero)
		{
			json = Shift(json, clockShift);
		}

		JsonSerializerSettings settings = new();
		settings.Converters.Add(new HistoryEventConverter());
		List<HistoryEvent> history = JsonConvert.DeserializeObject<List<HistoryEvent>>(json, settings) ?? [];
		NetConfApplyWithVerificationResultV1? result = state.OrchestrationStatus == OrchestrationStatus.Completed ? _converter.Deserialize<NetConfApplyWithVerificationResultV1>(state.Output) : null;
		return new NetConfOrchestrationRun(state, history, result);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _provider.GetRequiredService<TaskHubWorker>().StopAsync(isForced: true).ConfigureAwait(false);
		await _provider.DisposeAsync().ConfigureAwait(false);
	}

	// Every date of the history moves by the same amount, so the differences between them, which are what an orchestration may read, stay the same.
	private static string Shift(string json, TimeSpan shift)
	{
		using JsonTextReader reader = new(new StringReader(json)) { DateParseHandling = DateParseHandling.None };
		JContainer root = (JContainer)JToken.Load(reader);
		foreach (JProperty property in root.Descendants().OfType<JProperty>().Where(static property => property.Value.Type == JTokenType.String && _dates.Contains(property.Name)).ToList())
		{
			DateTime moved = DateTime.Parse((string)property.Value!, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) + shift;
			property.Value = moved.ToString("O", CultureInfo.InvariantCulture);
		}

		return root.ToString(Newtonsoft.Json.Formatting.None);
	}
}

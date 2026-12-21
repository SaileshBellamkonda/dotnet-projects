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

namespace GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities;

/// <summary>
/// The input of the test orchestrations: the write to make, the resource it is made on and what to write.
/// </summary>
/// <param name="Verb">The write: <c>Put</c>, <c>Patch</c>, <c>Post</c> or <c>Delete</c>.</param>
/// <param name="Path">The resource path, which is also the path that is read before and after the write.</param>
/// <param name="Body">The body to write; the body that a read must return afterwards for a <c>Put</c> or a <c>Patch</c>.</param>
internal sealed record ApplyInput(string Verb, string Path, string Body) : BaseInput;

/// <summary>
/// What a test orchestration decided: the outcome, and the facts of a failure that the orchestration read from the failure it caught, and nothing that depends on when or where it ran.
/// </summary>
/// <param name="Outcome"><c>Applied</c>, <c>Unchanged</c>, <c>Mismatch</c>, <c>ReadFailed</c> or <c>WriteFailed</c>.</param>
/// <param name="Code">The code read from the reason of the failure that was caught, or <see langword="null"/> when nothing failed.</param>
/// <param name="Rollback">The rollback outcome that the reason states, or <see langword="null"/> when nothing failed.</param>
/// <param name="Retriable">Whether a retry policy built on <c>NetTillerFailure.IsNonRetriable</c> repeats the failure that was caught; <see langword="false"/> when nothing failed.</param>
/// <param name="Elapsed">The time between the start and the end of the orchestration, read from the clock of the orchestration.</param>
internal sealed record ApplyResult(string Outcome, string? Code, string? Rollback, bool Retriable, TimeSpan Elapsed) : BaseResult;

/// <summary>
/// The names of the test orchestrations.
/// </summary>
internal static class RestConfTestOrchestrationNames
{
	/// <summary>The version of every test orchestration.</summary>
	internal const string VERSION = "V1";

	/// <summary>The orchestration that reads, writes and reads back.</summary>
	internal const string APPLY = "Test/RestConf/ApplyWithRead";

	/// <summary>The orchestration that is not deterministic, to show that the replay check can fail.</summary>
	internal const string APPLY_NONDETERMINISTIC = "Test/RestConf/ApplyNondeterministic";
}

/// <summary>
/// An orchestration as an author of the pack would write it: it reads a resource through a client that retries what a retry policy may repeat, writes it through a client that never retries (a write is repeated only after the device is read), reads it back, and
/// decides only from the input, from the outputs that the history stores, and from the closed codes in the reasons of failures.
/// </summary>
/// <remarks>
/// <para>
/// The orchestration lives in the tests: the package ships no orchestration. It follows the rules that the orchestrations of NetTiller follow: time only from the context, awaits that keep the orchestration thread, and a decision on a failure only from its code.
/// </para>
/// </remarks>
[Orchestration(Name = RestConfTestOrchestrationNames.APPLY, Version = RestConfTestOrchestrationNames.VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
internal sealed class ApplyWithReadOrchestration : OrchestrationBase<ApplyInput, ApplyResult>
{
	/// <inheritdoc/>
	protected override async Task<ApplyResult> ExecuteAsync(EOrchestrationContext context, ApplyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		DateTime start = context.CurrentUtcDateTime;
		IRestConfActivities reader = context.CreateRetryableClient<IRestConfActivities>(ReadRetry());
		IRestConfActivities writer = context.CreateClient<IRestConfActivities>();

		RestConfGetActivityResultV1 before;
		try
		{
			before = await reader.GetAsync(new RestConfGetActivityRequestV1(input.Path)).ConfigureAwait(true);
		}
		catch (DurableTaskFailedException exception)
		{
			return Failed("ReadFailed", exception, context, start);
		}

		if (input.Verb == "Put" && before.Found && before.Body == input.Body)
		{
			return new ApplyResult("Unchanged", null, null, false, context.CurrentUtcDateTime - start);
		}

		try
		{
			await WriteAsync(writer, input).ConfigureAwait(true);
		}
		catch (DurableTaskFailedException exception)
		{
			return Failed("WriteFailed", exception, context, start);
		}

		RestConfGetActivityResultV1 after;
		try
		{
			after = await reader.GetAsync(new RestConfGetActivityRequestV1(input.Path)).ConfigureAwait(true);
		}
		catch (DurableTaskFailedException exception)
		{
			return Failed("ReadFailed", exception, context, start);
		}

		bool expected = input.Verb == "Delete" ? !after.Found : after.Found && after.Body == input.Body;
		return new ApplyResult(expected ? "Applied" : "Mismatch", null, null, false, context.CurrentUtcDateTime - start);
	}

	private static RetryOptions ReadRetry() => new(TimeSpan.FromMilliseconds(20), 3)
	{
		Handle = static exception => !NetTillerFailure.IsNonRetriable(exception),
	};

	private static Task WriteAsync(IRestConfActivities writer, ApplyInput input) => input.Verb switch
	{
		"Put" => writer.PutAsync(new RestConfPutActivityRequestV1(input.Path, input.Body)),
		"Patch" => writer.PatchAsync(new RestConfPatchActivityRequestV1(input.Path, input.Body)),
		"Post" => writer.PostAsync(new RestConfPostActivityRequestV1(input.Path, input.Body)),
		"Delete" => writer.DeleteAsync(new RestConfDeleteActivityRequestV1(input.Path)),
		_ => throw new ArgumentException($"The write '{input.Verb}' is not one of Put, Patch, Post and Delete.", nameof(input)),
	};

	// The decision reads the failure through its code and its tokens only, never through its message text.
	private static ApplyResult Failed(string outcome, DurableTaskFailedException exception, EOrchestrationContext context, DateTime start)
	{
		string code = NetTillerFailure.TryGetCode(exception, out string? found) ? found : DeviceErrorCodes.UNKNOWN;
		return new ApplyResult(outcome, code, NetTillerFailure.GetRollbackOutcome(exception).ToString(), !NetTillerFailure.IsNonRetriable(exception), context.CurrentUtcDateTime - start);
	}
}

/// <summary>
/// An orchestration that decides on whether the engine is replaying, which a body must never do: the live run takes the write, and the replay of its history does not, so the replay does not produce what the live run recorded.
/// </summary>
[Orchestration(Name = RestConfTestOrchestrationNames.APPLY_NONDETERMINISTIC, Version = RestConfTestOrchestrationNames.VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
internal sealed class ApplyNondeterministicOrchestration : OrchestrationBase<ApplyInput, ApplyResult>
{
	/// <inheritdoc/>
	protected override async Task<ApplyResult> ExecuteAsync(EOrchestrationContext context, ApplyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		IRestConfActivities activities = context.CreateClient<IRestConfActivities>();
		_ = await activities.GetAsync(new RestConfGetActivityRequestV1(input.Path)).ConfigureAwait(true);
		if (!context.IsReplaying)
		{
			_ = await activities.PutAsync(new RestConfPutActivityRequestV1(input.Path, input.Body)).ConfigureAwait(true);
		}

		return new ApplyResult("Applied", null, null, false, TimeSpan.Zero);
	}
}

/// <summary>
/// What a run left behind: the state it ended in, and the history that the engine recorded.
/// </summary>
/// <param name="State">The final state.</param>
/// <param name="History">The recorded history, with every timestamp moved by the shift that the caller asked for.</param>
/// <param name="Result">The result that the run produced, or <see langword="null"/> when it did not complete.</param>
internal sealed record RestConfOrchestrationRun(OrchestrationState State, IReadOnlyList<HistoryEvent> History, ApplyResult? Result);

/// <summary>
/// What the replay of a history decided: the result it produced, and the actions it would ask the engine for beyond what the history already holds.
/// </summary>
/// <param name="Status">The status of the completion that the replay reached, or <see langword="null"/> when it did not complete. An executor does not throw for a body that took another decision than the history holds: it ends the replay as <see cref="OrchestrationStatus.Failed"/> with the reason in the result.</param>
/// <param name="Result">The result of the completion that the replay reached, or <see langword="null"/> when it did not complete.</param>
/// <param name="NewActions">The actions other than the completion: an activity to schedule or a timer to create. A replay that took the decisions of the history has none.</param>
internal sealed record RestConfReplay(OrchestrationStatus? Status, string? Result, IReadOnlyList<OrchestratorAction> NewActions);

/// <summary>
/// A real, in-process Durable Task engine (in-memory storage and the worker) with the activities of the RESTCONF satellite registered by its verb, the fake client of the tests behind them, and the test orchestrations.
/// </summary>
/// <remarks>
/// <para>
/// It follows the harness of NetTiller.DTFx, which this project cannot reference: a live run does not replay its body (the engine keeps a running orchestration in memory), so replay is exercised by feeding the recorded history, as past events, to a fresh
/// executor, as a worker does after a restart, and comparing what it decides with what the live run recorded. Timers and retry intervals are real time, in milliseconds.
/// </para>
/// </remarks>
internal sealed class RestConfOrchestrationHost : IAsyncDisposable
{
	private static readonly TypelessJsonDataConverter _converter = new();

	private static readonly HashSet<string> _dates = new(["Timestamp", "FireAt", "ScheduledStartTime"], StringComparer.OrdinalIgnoreCase);

	private readonly ServiceProvider _provider;
	private readonly TaskHubClient _client;

	private RestConfOrchestrationHost(ServiceProvider provider, TaskHubClient client, FakeRestConfClient fake, FakeRestConfDevice device)
	{
		_provider = provider;
		_client = client;
		Client = fake;
		Device = device;
	}

	/// <summary>Gets the fake client that the activities call.</summary>
	/// <value>The client.</value>
	internal FakeRestConfClient Client { get; }

	/// <summary>Gets the device that the client serves, unless a test sets its own handler.</summary>
	/// <value>The device.</value>
	internal FakeRestConfDevice Device { get; }

	/// <summary>Starts an engine with its worker.</summary>
	/// <param name="cancellationToken">A token that cancels the start.</param>
	/// <returns>The running host. Dispose it to stop the worker.</returns>
	internal static async Task<RestConfOrchestrationHost> StartAsync(CancellationToken cancellationToken)
	{
		FakeRestConfClient fake = new();
		FakeRestConfDevice device = new();
		_ = device.Serve(fake);
		ServiceCollection services = RestConfActivityHost.NewServices();
		_ = services.AddNetTiller(options =>
		{
			options.Host = RestConfActivityHost.HOST;
			options.Password = RestConfActivityHost.PASSWORD;
		}).UseRestConfProtocol();
		_ = services.AddSingleton<IRestConfClient>(fake);
		_ = services.AddDurableTaskWorker(builder =>
		{
			_ = builder.AddNetTillerRestConfActivities();
			_ = builder.AddAnnotatedOrchestrationsFrom(typeof(ApplyWithReadOrchestration));
			_ = builder.AddAnnotatedOrchestrationsFrom(typeof(ApplyNondeterministicOrchestration));
		});

		ServiceProvider provider = services.BuildServiceProvider();
		List<IHostedService> started = [];
		try
		{
			foreach (IHostedService hosted in provider.GetServices<IHostedService>())
			{
				await hosted.StartAsync(cancellationToken).ConfigureAwait(false);
				started.Add(hosted);
			}

			return new RestConfOrchestrationHost(provider, new TaskHubClient(provider.GetRequiredService<IOrchestrationServiceClient>(), _converter), fake, device);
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

	/// <summary>Replays a history offline, as a fresh worker would after a restart.</summary>
	/// <param name="name">The orchestration name.</param>
	/// <param name="history">The recorded history.</param>
	/// <returns>What the replay decided.</returns>
	internal static RestConfReplay Replay(string name, IReadOnlyList<HistoryEvent> history)
	{
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(history);

		Type type = name == RestConfTestOrchestrationNames.APPLY ? typeof(ApplyWithReadOrchestration) : typeof(ApplyNondeterministicOrchestration);
		TaskOrchestration orchestration = (TaskOrchestration)Activator.CreateInstance(type, nonPublic: true)!;
		TaskOrchestrationExecutor executor = new(new OrchestrationRuntimeState([.. history]), orchestration, BehaviorOnContinueAsNew.Carryover, ErrorPropagationMode.SerializeExceptions);
		IReadOnlyList<OrchestratorAction> actions = [.. executor.Execute().Actions];
		OrchestrationCompleteOrchestratorAction? completion = actions.OfType<OrchestrationCompleteOrchestratorAction>().SingleOrDefault();
		return new RestConfReplay(completion?.OrchestrationStatus, completion?.Result, [.. actions.Where(static action => action is not OrchestrationCompleteOrchestratorAction)]);
	}

	/// <summary>Runs an orchestration to its end.</summary>
	/// <param name="name">The orchestration name.</param>
	/// <param name="input">The input.</param>
	/// <param name="clockShift">How far to move every timestamp of the recorded history, which is the clock that a replay on a later day sees.</param>
	/// <param name="cancellationToken">A token that cancels the wait.</param>
	/// <returns>The run.</returns>
	internal async Task<RestConfOrchestrationRun> RunAsync(string name, ApplyInput input, TimeSpan clockShift, CancellationToken cancellationToken)
	{
		OrchestrationInstance instance = await _client.CreateOrchestrationInstanceAsync(name, RestConfTestOrchestrationNames.VERSION, Guid.NewGuid().ToString("N"), input).WaitAsync(cancellationToken).ConfigureAwait(false);
		OrchestrationState state = await _client.WaitForOrchestrationAsync(instance, TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(false)
			?? throw new TimeoutException($"The orchestration '{name}' did not finish within 30 seconds.");
		string json = await _client.GetOrchestrationHistoryAsync(instance).ConfigureAwait(false);
		if (clockShift != TimeSpan.Zero)
		{
			json = Shift(json, clockShift);
		}

		JsonSerializerSettings settings = new();
		settings.Converters.Add(new HistoryEventConverter());
		List<HistoryEvent> history = JsonConvert.DeserializeObject<List<HistoryEvent>>(json, settings) ?? [];
		ApplyResult? result = state.OrchestrationStatus == OrchestrationStatus.Completed ? _converter.Deserialize<ApplyResult>(state.Output) : null;
		return new RestConfOrchestrationRun(state, history, result);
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

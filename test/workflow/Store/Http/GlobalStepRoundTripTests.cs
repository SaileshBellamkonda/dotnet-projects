// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.History;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves both planes of a global step against a real store: a worker over the HTTP store replays from a result that no
/// read of the management plane shows.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="HttpStorePostgreSqlCollection"/>.</param>
[Collection(nameof(HttpStorePostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class GlobalStepRoundTripTests(PostgreSqlContainerFixture fixture)
{
	private static readonly TimeSpan _pollTimeout = TimeSpan.FromSeconds(30);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARestartedWorker_ReadsTheResultThatNoManagementReadShows()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"httpglobal-{Guid.NewGuid():N}";
		Dictionary<string, string?> settings = new(StringComparer.Ordinal)
		{
			["WorkflowApi:Authentication:DisableAuthorization"] = "true",
			[$"WorkflowApi:TaskHubs:{taskHub}:ConnectionString"] = "Host=unused;Database=unused;Username=unused;Password=unused",
			["WorkflowApi:EnableStore"] = "true",
			["WorkflowApi:EnableAdmin"] = "true",
		};
		using WorkflowApiFactory apiFactory = new(settings);
		Uri baseAddress = apiFactory.StartOnRealKestrelServerWithRealStore(fixture.DataSource, taskHub);
		using HttpClient http = apiFactory.CreateClient();
		string hub = $"/v1/api/{taskHub}";
		string instanceId = $"global-{Guid.NewGuid():N}";
		string executionId;
		GlobalStepResult stored;

		using (IHost first = BuildWorkerHost(baseAddress, taskHub))
		{
			await first.StartAsync(ct).ConfigureAwait(true);
			executionId = (await first.Services.GetRequiredService<IWorkflowClient>()
				.StartWorkflowAsync(instanceId, nameof(GlobalStepRoundTripWorkflow), "V1", input: null, ct)
				.ConfigureAwait(true)).ExecutionId!;

			// The worker has computed the value once the turn that did so is checkpointed through the HTTP store.
			IReadOnlyList<GlobalStepResult> results = await PollUntilAsync(
				() => ReadStoredResultsAsync(http, hub, instanceId, executionId, ct),
				static found => found.Count > 0,
				ct).ConfigureAwait(true);
			stored = Assert.Single(results);
			await first.StopAsync(ct).ConfigureAwait(true);
		}

		Assert.Equal((WorkflowGlobalSteps.HASH, "fingerprint", 64), (stored.Step, stored.Name, stored.Result.Length));

		string history = $"{hub}/workflows/{instanceId}/executions/{executionId}/history";
		IReadOnlyList<WorkflowHistoryEnvelope> envelopes = await ReadStoreRouteAsync(http, hub, instanceId, executionId, ct).ConfigureAwait(true);
		List<string> managementReads = [history, $"{history}?summary=true", $"{history}?pageSize=1", $"{hub}/runs?name={nameof(GlobalStepRoundTripWorkflow)}"];
		managementReads.AddRange(envelopes.Select(envelope => $"{history}/{envelope.SequenceNumber}"));
		foreach (string read in managementReads)
		{
			string body = await http.GetStringAsync(new Uri(read, UriKind.Relative), ct).ConfigureAwait(true);

			Assert.DoesNotContain("globalResults", body, StringComparison.OrdinalIgnoreCase);
			Assert.DoesNotContain(stored.Result, body, StringComparison.Ordinal);
			Assert.Contains(read.Contains("/runs?", StringComparison.Ordinal) ? instanceId : "eventType", body, StringComparison.Ordinal);
		}

		using IHost second = BuildWorkerHost(baseAddress, taskHub);
		await second.StartAsync(ct).ConfigureAwait(true);
		try
		{
			IWorkflowClient client = second.Services.GetRequiredService<IWorkflowClient>();
			await client.RaiseEventAsync(instanceId, "go", "now", cancellationToken: ct).ConfigureAwait(true);

			await PollUntilAsync(
				() => client.GetStateAsync(instanceId, cancellationToken: ct),
				static state => state?.CompletedTime is not null,
				ct).ConfigureAwait(true);

			IReadOnlyList<WorkflowEvent> recorded = [.. (await ReadStoreRouteAsync(http, hub, instanceId, executionId, ct).ConfigureAwait(true)).Select(Read)];
			StepScheduledRecord step = Assert.Single(recorded.OfType<StepScheduledRecord>());
			Assert.Equal($"""["{stored.Result}"]""", step.Input);

			// A worker that computed the value again would arrive at the same one, so what shows it read the stored value
			// is that no turn after the restart recorded one.
			Assert.Equal(stored, Assert.Single(recorded.OfType<TurnStartedRecord>().SelectMany(static turn => turn.GlobalResults ?? [])));
		}
		finally
		{
			await second.StopAsync(ct).ConfigureAwait(true);
		}
	}

	private static IHost BuildWorkerHost(Uri baseAddress, string hubName)
	{
		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
		builder.Services.AddHttpWorkflowStore(options =>
		{
			options.BaseAddress = baseAddress;
			options.HubName = hubName;

			// Never validated: the API host disables authorization.
			options.ApiKey = "unused-since-auth-is-disabled";
		});
		builder.Services.AddWorkflowClient();
		builder.Services.AddSingleton<IGlobalStepRoundTripSteps, GlobalStepRoundTripSteps>();
		builder.Services.AddWorkflowWorker(workerBuilder =>
		{
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(GlobalStepRoundTripWorkflow));
			workerBuilder.AddAnnotatedStepsFromInterface<IGlobalStepRoundTripSteps>();
		});

		return builder.Build();
	}

	private static WorkflowEvent Read(WorkflowHistoryEnvelope envelope)
		=> (WorkflowEvent)JsonPayloadSerializer.Default.Deserialize(envelope.Payload, typeof(WorkflowEvent))!;

	private static async Task<IReadOnlyList<WorkflowHistoryEnvelope>> ReadStoreRouteAsync(HttpClient http, string hub, string instanceId, string executionId, CancellationToken cancellationToken)
		=> (await http.GetFromJsonAsync<IReadOnlyList<WorkflowHistoryEnvelope>>(new Uri($"{hub}/store/state/{instanceId}/executions/{executionId}/history", UriKind.Relative), cancellationToken).ConfigureAwait(true))!;

	private static async Task<IReadOnlyList<GlobalStepResult>> ReadStoredResultsAsync(HttpClient http, string hub, string instanceId, string executionId, CancellationToken cancellationToken)
		=> [.. (await ReadStoreRouteAsync(http, hub, instanceId, executionId, cancellationToken).ConfigureAwait(true))
			.Select(Read)
			.OfType<TurnStartedRecord>()
			.SelectMany(static turn => turn.GlobalResults ?? [])];

	private static async Task<T> PollUntilAsync<T>(Func<Task<T>> poll, Func<T, bool> isDone, CancellationToken cancellationToken)
	{
		DateTime deadline = DateTime.UtcNow + _pollTimeout;
		while (true)
		{
			T result = await poll().ConfigureAwait(true);
			if (isDone(result))
			{
				return result;
			}

			if (DateTime.UtcNow > deadline)
			{
				throw new TimeoutException($"Condition not met within {_pollTimeout}. Last value: {JsonSerializer.Serialize(result)}");
			}

			await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(true);
		}
	}
}

/// <summary>The step the workflow passes the value on to.</summary>
internal interface IGlobalStepRoundTripSteps
{
	/// <summary>Returns what it is given.</summary>
	[Step(Name = "GlobalStepRoundTripEcho", Version = "V1")]
	Task<string> EchoAsync(string value);
}

[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the service provider.")]
internal sealed class GlobalStepRoundTripSteps : IGlobalStepRoundTripSteps
{
	public Task<string> EchoAsync(string value) => Task.FromResult(value);
}

/// <summary>Hashes, waits for a signal, then hands the value to a step.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(GlobalStepRoundTripWorkflow), Version = "V1")]
internal sealed class GlobalStepRoundTripWorkflow : WorkflowBase<HttpRoundTripInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, HttpRoundTripInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		string value = await context.HashAsync("fingerprint").ConfigureAwait(true);
		await context.ReceiveEvent<string>("go").ConfigureAwait(true);
		await context.CreateClient<IGlobalStepRoundTripSteps>().EchoAsync(value).ConfigureAwait(true);
		return new();
	}
}

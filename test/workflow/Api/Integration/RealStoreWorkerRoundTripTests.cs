// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization.Metadata;

using Microsoft.AspNetCore.Mvc.Testing;

using Refit;

namespace GoldBull.Workflow.Api.Integration;

/// <summary>
/// Proves the REST API's full control-action surface end to end against a real, running <see cref="WorkflowWorker"/>
/// and a real PostgreSQL database - not <c>FakeWorkflowStore</c>/<c>FakeWorkflowClient</c>, which every other test
/// in this directory uses and which cannot transition an instance's status in response to a call.
/// </summary>
/// <remarks>
/// <see cref="WorkflowApiFactory"/>'s own remarks state "no database is reachable, and none is needed" - true for
/// everything else it tests, but the frontends' acceptance checkpoint explicitly calls
/// for "the full create → observe → history → raise-event → terminate → rewind → purge round trip," which by
/// definition needs one. This class is the first place in the repo that points a hosted <see cref="WorkflowApiFactory"/>
/// at a real <c>AddPostgreSqlWorkflowStore</c> registration (via a real connection string in its settings, the same
/// door <c>samples/Web/WorkflowApi/Program.cs</c> itself uses) while a separate, real <see cref="IHost"/> running
/// <c>AddWorkflowWorker</c> actually processes the work against the same database and hub name.
/// <para>
/// Split across two scenarios rather than one, because not every verb applies to a single instance's natural
/// lifecycle: rewind needs a <c>Failed</c> execution, which a terminated-by-request instance never reaches, and
/// terminate needs a non-terminal one. <see cref="LongRunningWorkflow"/>/<see cref="AlwaysFailsWorkflow"/> exist
/// because nothing in this repo blocks on an external event or fails on purpose otherwise - see their own remarks.
/// </para>
/// </remarks>
/// <param name="fixture">The shared real PostgreSQL container, injected by xUnit.</param>
[Collection(nameof(RoundTripPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class RealStoreWorkerRoundTripTests(PostgreSqlContainerFixture fixture)
{
	private static readonly TimeSpan _pollTimeout = TimeSpan.FromSeconds(30);

	// LongRunningWorkflow/AlwaysFailsWorkflow both take EmptyInput, but an absent Input has never been exercised
	// against the real engine (every other test here always supplies one) - sending a real empty object rather
	// than leaving Input null avoids relying on an untested null-input deserialization path.
	private static readonly JsonElement _emptyInputJson = JsonDocument.Parse("{}").RootElement;

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FullRoundTrip_CreateObserveHistoryRaiseEventTerminateAndPurge()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"roundtrip-{Guid.NewGuid():N}";

		using IHost workerHost = BuildWorkerHost(taskHub);
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			using WorkflowApiFactory apiFactory = new(RealStoreSettings(taskHub));
			IWorkflowApiClient client = CreateClient(apiFactory);

			ApiResponse<StartWorkflowResponse> started = await client
				.StartWorkflowAsync(taskHub, new StartWorkflowRequest { Name = nameof(LongRunningWorkflow), Version = "V1", Input = _emptyInputJson }, ct)
				.ConfigureAwait(true);
			Assert.True(started.IsSuccessStatusCode, (started.Error as ApiException)?.Content);
			string instanceId = started.Content!.InstanceId;

			// Observe: the instance is genuinely running, dispatched by the real worker - not merely accepted.
			WorkflowInstanceResponse? running = await PollUntilAsync(
				() => GetWorkflow(client, taskHub, instanceId, ct),
				instance => instance?.Status == "Running",
				ct).ConfigureAwait(true);
			string executionId = running!.ExecutionId!;

			// Raise-event: recorded into real history by the real engine.
			ApiResponse<string> raised = await client.RaiseWorkflowEventAsync(taskHub, instanceId, "ping", null, ct).ConfigureAwait(true);
			Assert.True(raised.IsSuccessStatusCode, (raised.Error as ApiException)?.Content);

			await PollUntilAsync(
				() => GetHistory(client, taskHub, instanceId, executionId, ct),
				history => history.Any(e => e.EventType == "EventRaised"),
				ct).ConfigureAwait(true);

			// Terminate: a real status transition, not a canned response.
			ApiResponse<string> terminated = await client.TerminateWorkflowAsync(taskHub, instanceId, new ControlRequest { Reason = "round trip" }, ct).ConfigureAwait(true);
			Assert.True(terminated.IsSuccessStatusCode, (terminated.Error as ApiException)?.Content);

			await PollUntilAsync(
				() => GetWorkflow(client, taskHub, instanceId, ct),
				instance => instance?.Status == "Terminated",
				ct).ConfigureAwait(true);

			// Purge: the instance is actually gone afterward, not just reported as purged.
			ApiResponse<PurgeResponse> purged = await client.PurgeWorkflowAsync(taskHub, instanceId, ct).ConfigureAwait(true);
			Assert.True(purged.IsSuccessStatusCode, (purged.Error as ApiException)?.Content);
			Assert.Equal(1, purged.Content!.DeletedInstanceCount);

			ApiResponse<WorkflowInstanceResponse> afterPurge = await client.GetWorkflowAsync(taskHub, instanceId, ct).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.NotFound, afterPurge.StatusCode);
		}
		finally
		{
			await workerHost.StopAsync(ct).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RewindRoundTrip_AFailedExecutionRewindsIntoAGenuinelyNewExecution()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"roundtrip-{Guid.NewGuid():N}";

		using IHost workerHost = BuildWorkerHost(taskHub);
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			using WorkflowApiFactory apiFactory = new(RealStoreSettings(taskHub));
			IWorkflowApiClient client = CreateClient(apiFactory);

			ApiResponse<StartWorkflowResponse> started = await client
				.StartWorkflowAsync(taskHub, new StartWorkflowRequest { Name = nameof(AlwaysFailsWorkflow), Version = "V1", Input = _emptyInputJson }, ct)
				.ConfigureAwait(true);
			Assert.True(started.IsSuccessStatusCode, (started.Error as ApiException)?.Content);
			string instanceId = started.Content!.InstanceId;

			WorkflowInstanceResponse? failed = await PollUntilAsync(
				() => GetWorkflow(client, taskHub, instanceId, ct),
				instance => instance?.Status == "Failed",
				ct).ConfigureAwait(true);
			string firstExecutionId = failed!.ExecutionId!;

			ApiResponse<string> rewound = await client.RewindWorkflowAsync(taskHub, instanceId, new ControlRequest { Reason = "round trip" }, ct).ConfigureAwait(true);
			Assert.True(rewound.IsSuccessStatusCode, (rewound.Error as ApiException)?.Content);

			// The workflow fails again immediately every time, so polling for a specific status would race a very
			// narrow window - the real, unambiguous proof rewind did something is that a NEW execution id exists.
			WorkflowInstanceResponse? secondExecution = await PollUntilAsync(
				() => GetWorkflow(client, taskHub, instanceId, ct),
				instance => instance?.ExecutionId is not null && instance.ExecutionId != firstExecutionId,
				ct).ConfigureAwait(true);
			Assert.NotEqual(firstExecutionId, secondExecution!.ExecutionId);

			// A purge refuses a run that has not finished, and the new run may still be Running at this instant.
			await PollUntilAsync(
				() => GetWorkflow(client, taskHub, instanceId, ct),
				instance => instance?.Status == "Failed",
				ct).ConfigureAwait(true);

			ApiResponse<PurgeResponse> purged = await client.PurgeWorkflowAsync(taskHub, instanceId, ct).ConfigureAwait(true);
			Assert.True(purged.IsSuccessStatusCode, (purged.Error as ApiException)?.Content);
		}
		finally
		{
			await workerHost.StopAsync(ct).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RestartRoundTrip_TheNewInstanceKeepsTheOriginalInput()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"roundtrip-{Guid.NewGuid():N}";

		using IHost workerHost = BuildWorkerHost(taskHub);
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			using WorkflowApiFactory apiFactory = new(RealStoreSettings(taskHub));
			IWorkflowApiClient client = CreateClient(apiFactory);

			ApiResponse<StartWorkflowResponse> started = await client
				.StartWorkflowAsync(
					taskHub,
					new StartWorkflowRequest { Name = nameof(AlwaysFailsWorkflow), Version = "V1", Input = JsonSerializer.SerializeToElement(new { marker = "keep-me" }) },
					ct)
				.ConfigureAwait(true);
			Assert.True(started.IsSuccessStatusCode, (started.Error as ApiException)?.Content);
			string instanceId = started.Content!.InstanceId;

			WorkflowInstanceResponse? failed = await PollUntilAsync(
				() => GetWorkflow(client, taskHub, instanceId, ct),
				instance => instance?.Status == "Failed",
				ct).ConfigureAwait(true);

			ApiResponse<StartWorkflowResponse> restarted = await client
				.RestartWorkflowAsync(taskHub, instanceId, new RestartWorkflowRequest(), ct)
				.ConfigureAwait(true);
			Assert.True(restarted.IsSuccessStatusCode, (restarted.Error as ApiException)?.Content);
			string newInstanceId = restarted.Content!.InstanceId;
			Assert.NotEqual(instanceId, newInstanceId);

			// Read back after the new instance's own first turn, which is when the store records its input.
			WorkflowInstanceResponse? again = await PollUntilAsync(
				() => GetWorkflow(client, taskHub, newInstanceId, ct),
				instance => instance?.Status == "Failed",
				ct).ConfigureAwait(true);
			Assert.Contains("keep-me", again!.Input, StringComparison.Ordinal);
			Assert.Equal(failed!.Input, again.Input);
		}
		finally
		{
			await workerHost.StopAsync(ct).ConfigureAwait(true);
		}
	}

	private IHost BuildWorkerHost(string hubName)
	{
		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
		builder.Services.AddSingleton(fixture.DataSource);
		builder.Services.AddPostgreSqlWorkflowStore(options => options.HubName = hubName);
		builder.Services.AddWorkflowClient();
		builder.Services.AddWorkflowWorker(workerBuilder =>
		{
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(LongRunningWorkflow));
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(AlwaysFailsWorkflow));
		});

		return builder.Build();
	}

	private Dictionary<string, string?> RealStoreSettings(string taskHub) => new(StringComparer.Ordinal)
	{
		["WorkflowApi:Authentication:DisableAuthorization"] = "true",
		[$"WorkflowApi:TaskHubs:{taskHub}:ConnectionString"] = fixture.ConnectionString,
	};

	private static Task<WorkflowInstanceResponse?> GetWorkflow(IWorkflowApiClient client, string taskHub, string instanceId, CancellationToken cancellationToken)
		=> ReadOrNullAsync(client.GetWorkflowAsync(taskHub, instanceId, cancellationToken));

	private static async Task<IReadOnlyList<WorkflowHistoryEventResponse>> GetHistory(IWorkflowApiClient client, string taskHub, string instanceId, string executionId, CancellationToken cancellationToken)
	{
		ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>> response = await client
			.GetWorkflowHistoryAsync(taskHub, instanceId, executionId, cancellationToken)
			.ConfigureAwait(true);
		return response.IsSuccessStatusCode && response.Content is not null ? response.Content : [];
	}

	private static async Task<T?> ReadOrNullAsync<T>(Task<ApiResponse<T>> call)
		where T : class
	{
		ApiResponse<T> response = await call.ConfigureAwait(true);
		return response.IsSuccessStatusCode ? response.Content : null;
	}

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

	/// <summary>Builds the client exactly as <c>AddWorkflowApiClient</c> would, bound to the in-memory test host.</summary>
	private static IWorkflowApiClient CreateClient(WebApplicationFactory<Program> host)
	{
		RefitSettings settings = new()
		{
			ContentSerializer = new SystemTextJsonContentSerializer(new JsonSerializerOptions
			{
				TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
				PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
				DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
				PropertyNameCaseInsensitive = true,
				Converters = { new JsonStringEnumConverter() },
			}),
		};

		return RestService.ForGenerated<IWorkflowApiClient>(host.CreateClient(), settings);
	}
}

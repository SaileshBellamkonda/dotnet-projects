// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Mvc.Testing;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves the production DI surface end to end: a real <c>WorkflowWorker</c>, registered via
/// <c>AddWorkflowWorker</c> + <c>AddHttpWorkflowStore</c> exactly as a real deployment would call them, dispatching
/// a real workflow entirely over the store-plane HTTP surface against a real, socket-listening <c>Workflow.Api</c>
/// host — not the hand-constructed <see cref="HttpWorkflowStore"/> instances <see cref="HttpWorkflowStoreProvisioning"/>
/// builds for the conformance kit. Mirrors <c>RealStoreWorkerRoundTripTests</c>' own first scenario, scoped to the
/// create/observe/raise-event/terminate/purge path — rewind is not repeated here since it exercises the same
/// store-plane transport this project's conformance suite already covers exhaustively.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="HttpStorePostgreSqlCollection"/>.</param>
[Collection(nameof(HttpStorePostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class HttpStoreRoundTripTests(PostgreSqlContainerFixture fixture)
{
	private static readonly TimeSpan _pollTimeout = TimeSpan.FromSeconds(30);
	private static readonly JsonElement _emptyInputJson = JsonDocument.Parse("{}").RootElement;

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FullRoundTrip_ARealWorkerDispatchesEntirelyOverTheStorePlaneHttpSurface()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"httproundtrip-{Guid.NewGuid():N}";

		Dictionary<string, string?> settings = new(StringComparer.Ordinal)
		{
			["WorkflowApi:Authentication:DisableAuthorization"] = "true",
			[$"WorkflowApi:TaskHubs:{taskHub}:ConnectionString"] = "Host=unused;Database=unused;Username=unused;Password=unused",
			["WorkflowApi:EnableStore"] = "true",
			// The worker's own AddWorkflowWorker hosted service calls CreateIfNotExistsAsync() at startup, which
			// HttpWorkflowStore routes to the admin plane - it must be mapped too, not just the store plane.
			["WorkflowApi:EnableAdmin"] = "true",
		};
		using WorkflowApiFactory apiFactory = new(settings);
		Uri realBaseAddress = apiFactory.StartOnRealKestrelServerWithRealStore(fixture.DataSource, taskHub);

		using IHost workerHost = BuildWorkerHost(realBaseAddress, taskHub);
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			IWorkflowApiClient client = CreateClient(apiFactory);

			ApiResponse<StartWorkflowResponse> started = await client
				.StartWorkflowAsync(taskHub, new StartWorkflowRequest { Name = nameof(HttpRoundTripWorkflow), Version = "V1", Input = _emptyInputJson }, ct)
				.ConfigureAwait(true);
			Assert.True(started.IsSuccessStatusCode, (started.Error as ApiException)?.Content);
			string instanceId = started.Content!.InstanceId;

			// Observe: the instance is genuinely running, dispatched by the real worker over HTTP - not merely accepted.
			WorkflowInstanceResponse? running = await PollUntilAsync(
				() => GetWorkflow(client, taskHub, instanceId, ct),
				instance => instance?.Status == "Running",
				ct).ConfigureAwait(true);
			string executionId = running!.ExecutionId!;

			// Raise-event: recorded into real history by the real engine, checkpointed back through the HTTP store.
			ApiResponse<string> raised = await client.RaiseWorkflowEventAsync(taskHub, instanceId, "ping", null, ct).ConfigureAwait(true);
			Assert.True(raised.IsSuccessStatusCode, (raised.Error as ApiException)?.Content);

			await PollUntilAsync(
				() => GetHistory(client, taskHub, instanceId, executionId, ct),
				history => history.Any(e => e.EventType == "EventRaised"),
				ct).ConfigureAwait(true);

			// Terminate: a real status transition, not a canned response.
			ApiResponse<string> terminated = await client.TerminateWorkflowAsync(taskHub, instanceId, new ControlRequest { Reason = "http round trip" }, ct).ConfigureAwait(true);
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
	public async Task AHiddenInstance_CreatedThroughTheHttpStore_IsLeftOutUnlessAsked_AndReturnedByItsId()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		HttpWorkflowStore store = await HttpWorkflowStoreProvisioning.CreateStoreAsync(fixture, $"httphidden-{Guid.NewGuid():N}", ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);
			await store.CreateWorkflowAsync(NewCreateRequest("hidden", hidden: true), ct).ConfigureAwait(true);
			await store.CreateWorkflowAsync(NewCreateRequest("visible", hidden: false), ct).ConfigureAwait(true);

			WorkflowQueryResult byDefault = await store.QueryAsync(new WorkflowQuery(), ct).ConfigureAwait(true);
			WorkflowCountResult countByDefault = await store.CountAsync(new WorkflowQuery(), ct).ConfigureAwait(true);
			WorkflowQueryResult asked = await store.QueryAsync(new WorkflowQuery { IncludeHidden = true }, ct).ConfigureAwait(true);
			WorkflowCountResult countAsked = await store.CountAsync(new WorkflowQuery { IncludeHidden = true }, ct).ConfigureAwait(true);
			WorkflowSnapshot? byId = await store.GetWorkflowStateAsync("hidden", null, ct).ConfigureAwait(true);

			Assert.Equal("visible", Assert.Single(byDefault.Instances).Instance.InstanceId);
			Assert.Equal(1L, countByDefault.Total);
			Assert.Equal(
				[("hidden", true), ("visible", false)],
				asked.Instances.Select(snapshot => (snapshot.Instance.InstanceId, snapshot.IsHidden)).Order());
			Assert.Equal(2L, countAsked.Total);
			Assert.True(byId?.IsHidden);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACheckpointThroughTheHttpStore_CreatesABootstrappedChildHidden()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		HttpWorkflowStore store = await HttpWorkflowStoreProvisioning.CreateStoreAsync(fixture, $"httphidden-{Guid.NewGuid():N}", ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);
			await store.CreateWorkflowAsync(NewCreateRequest("parent", hidden: false), ct).ConfigureAwait(true);
			WorkflowClaim? claim = await store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(10), ct).ConfigureAwait(true);
			Assert.NotNull(claim);

			await store.CheckpointWorkflowAsync(
				new WorkflowStoreCheckpoint
				{
					InstanceId = claim.InstanceId,
					ExecutionId = claim.ExecutionId,
					ExecutionCreatedAt = claim.ExecutionCreatedAt,
					LockToken = claim.LockToken,
					NewHistoryEvents = [],
					ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
					WorkflowMessages =
					[
						new WorkflowOutboundMessage
						{
							TargetInstanceId = "child",
							Payload = """{"eventType":"ExecutionStarted"}""",
							TargetInstanceBootstrap = new WorkflowInstanceBootstrap
							{
								ExecutionId = Guid.NewGuid().ToString("N"),
								ExecutionCreatedAt = DateTime.UtcNow,
								Name = "Child",
								Version = "V1",
								IsHidden = true,
							},
						},
					],
					TimerMessages = [],
					StepMessages = [],
				},
				ct).ConfigureAwait(true);

			WorkflowSnapshot? child = await store.GetWorkflowStateAsync("child", null, ct).ConfigureAwait(true);

			Assert.True(child?.IsHidden);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task MessagesSentInOneTurn_ArriveInTheOrderTheWorkflowSentThem()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"httporder-{Guid.NewGuid():N}";

		Dictionary<string, string?> settings = new(StringComparer.Ordinal)
		{
			["WorkflowApi:Authentication:DisableAuthorization"] = "true",
			[$"WorkflowApi:TaskHubs:{taskHub}:ConnectionString"] = "Host=unused;Database=unused;Username=unused;Password=unused",
			["WorkflowApi:EnableStore"] = "true",
			["WorkflowApi:EnableAdmin"] = "true",
		};
		using WorkflowApiFactory apiFactory = new(settings);
		Uri realBaseAddress = apiFactory.StartOnRealKestrelServerWithRealStore(fixture.DataSource, taskHub);

		using IHost workerHost = BuildWorkerHost(realBaseAddress, taskHub);
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			IWorkflowApiClient client = CreateClient(apiFactory);

			ApiResponse<StartWorkflowResponse> started = await client
				.StartWorkflowAsync(taskHub, new StartWorkflowRequest { Name = nameof(HttpMessageOrderWorkflow), Version = "V1", Input = _emptyInputJson }, ct)
				.ConfigureAwait(true);
			Assert.True(started.IsSuccessStatusCode, (started.Error as ApiException)?.Content);

			WorkflowInstanceResponse? finished = await PollUntilAsync(
				() => GetWorkflow(client, taskHub, started.Content!.InstanceId, ct),
				instance => instance?.CompletedTime is not null,
				ct).ConfigureAwait(true);

			Assert.Equal("Completed", finished!.Status);
			using JsonDocument output = JsonDocument.Parse(finished.Output!);
			int[] rounds = [.. Enumerable.Range(1, HttpMessageOrderWorkflow.ROUNDS)];
			Assert.Equal(
				string.Join(',', rounds.Select(round => $"signal{round},call{round}")),
				output.RootElement.GetProperty("journal").GetString());
			Assert.Equal(string.Join(',', rounds), output.RootElement.GetProperty("events").GetString());
		}
		finally
		{
			await workerHost.StopAsync(ct).ConfigureAwait(true);
		}
	}

	private static CreateWorkflowRequest NewCreateRequest(string instanceId, bool hidden) => new()
	{
		InstanceId = instanceId,
		ExecutionId = Guid.NewGuid().ToString("N"),
		ExecutionCreatedAt = DateTime.UtcNow,
		Name = "HiddenRoundTrip",
		Version = "V1",
		StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
		DedupeStatuses = [],
		IsHidden = hidden,
	};

	private static IHost BuildWorkerHost(Uri baseAddress, string hubName)
	{
		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
		builder.Services.AddHttpWorkflowStore(options =>
		{
			options.BaseAddress = baseAddress;
			options.HubName = hubName;
			// Never validated: the API host above was built with Authentication:DisableAuthorization=true, the same
			// simplification RealStoreWorkerRoundTripTests makes - this test proves dispatch over the HTTP store
			// surface, not the auth path, which the store/admin plane tests already cover.
			options.ApiKey = "unused-since-auth-is-disabled";
		});
		builder.Services.AddWorkflowClient();
		builder.Services.AddWorkflowWorker(workerBuilder =>
		{
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(HttpRoundTripWorkflow));
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(HttpMessageOrderWorkflow));
			workerBuilder.AddEntity(_ => new HttpJournalEntity(), "journal");
		});

		return builder.Build();
	}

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

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Mvc.Testing;

using Refit;

namespace GoldBull.Workflow.Api.Integration;

/// <summary>
/// Proves the durable-entity round trip <see cref="RealStoreWorkerRoundTripTests"/> gives ordinary workflows, for
/// entities: create (via signal), call, lock, and cleanup-detection, and the signal endpoint, against a real, running
/// <see cref="WorkflowWorker"/> and a real PostgreSQL database, observed through the REST API's entity surface.
/// </summary>
/// <remarks>
/// <see cref="EntityRoundTripWorkflow"/> and <see cref="CounterEntity"/> run on a hosted worker, so the signals, calls and
/// locks pass through it rather than through the dispatcher or the store alone. There is no REST endpoint that locks an
/// entity, so that is driven by a workflow; signalling and calling are also driven directly.
/// </remarks>
/// <param name="fixture">The shared real PostgreSQL container, injected by xUnit.</param>
[Collection(nameof(RoundTripPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class EntityRoundTripTests(PostgreSqlContainerFixture fixture)
{
	private static readonly TimeSpan _pollTimeout = TimeSpan.FromSeconds(30);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FullRoundTrip_CreateSignalCallLockAndCleanupDetection()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"entity-roundtrip-{Guid.NewGuid():N}";
		string entityKey = Guid.NewGuid().ToString("N");

		using IHost workerHost = BuildWorkerHost(taskHub);
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			using WorkflowApiFactory apiFactory = new(RealStoreSettings(taskHub));
			IWorkflowApiClient client = CreateClient(apiFactory);

			ApiResponse<StartWorkflowResponse> started = await client
				.StartWorkflowAsync(
					taskHub,
					new StartWorkflowRequest
					{
						Name = nameof(EntityRoundTripWorkflow),
						Version = "V1",
						Input = JsonSerializer.SerializeToElement(new EntityRoundTripInput { EntityKey = entityKey }),
					},
					ct)
				.ConfigureAwait(true);
			Assert.True(started.IsSuccessStatusCode, (started.Error as ApiException)?.Content);

			// Signal ("add" 5) then call ("add" 10): both operations landed once the state reflects 15, proving the
			// signal-creates-the-entity path and the call-and-await path both actually reached the real worker.
			EntityResponse? afterSignalAndCall = await PollUntilAsync(
				() => GetEntity(client, taskHub, entityKey, ct),
				entity => entity?.State?.Contains("15", StringComparison.Ordinal) == true,
				ct).ConfigureAwait(true);
			Assert.NotNull(afterSignalAndCall);

			// Lock: visible via the read-only REST surface while the workflow holds the critical section open on
			// its durable timer - not asserted from the engine's own internal state, only from what a caller sees.
			EntityResponse? locked = await PollUntilAsync(
				() => GetEntity(client, taskHub, entityKey, ct),
				entity => entity?.LockedBy is not null,
				ct).ConfigureAwait(true);
			Assert.False(string.IsNullOrWhiteSpace(locked!.LockedBy));

			// Release: the lock clears once the timer elapses and the "await using" scope disposes. Requires the
			// entity to still exist, not just "LockedBy is null" - that alone is also (vacuously) true once the
			// closing "delete" signal below has already landed and GetEntityAsync starts answering 404, which
			// races this poll otherwise.
			EntityResponse? released = await PollUntilAsync(
				() => GetEntity(client, taskHub, entityKey, ct),
				entity => entity is not null && entity.LockedBy is null,
				ct).ConfigureAwait(true);
			Assert.Null(released!.LockedBy);
			Assert.True(released.State?.Contains("16", StringComparison.Ordinal), released.State);

			// Cleanup detection: after the closing "delete" signal clears State, the scan surface reports the
			// entity as an empty candidate - the "cleanup" step, and the only way this repo's read-only entity
			// store exposes deletion having taken effect, since there is no delete endpoint to call directly.
			EntityCleanupResponse? cleanup = await PollUntilAsync(
				() => ListCleanupCandidates(client, taskHub, ct),
				response => response.EmptyEntityInstanceIds.Any(id => id.EndsWith(entityKey, StringComparison.Ordinal)),
				ct).ConfigureAwait(true);
			Assert.Contains(cleanup!.EmptyEntityInstanceIds, id => id.EndsWith(entityKey, StringComparison.Ordinal));

			// Apply: the store's one write, reached through the real API and a real worker rather than asserted
			// only against a fake or an isolated store call - closing the loop this test otherwise only ever reads.
			// It names the entity the scan reported, as the API requires.
			ApiResponse<EntityCleanupApplyResponse> applied = await client
				.ApplyEntityCleanupAsync(
					taskHub,
					new Client.EntityCleanupApplyRequest { InstanceIds = [.. cleanup.EmptyEntityInstanceIds.Where(id => id.EndsWith(entityKey, StringComparison.Ordinal))] },
					ct)
				.ConfigureAwait(true);
			Assert.True(applied.IsSuccessStatusCode, (applied.Error as ApiException)?.Content);
			Assert.Contains(applied.Content!.DeletedInstanceIds, id => id.EndsWith(entityKey, StringComparison.Ordinal));
		}
		finally
		{
			await workerHost.StopAsync(ct).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Signal_OverRest_CreatesTheEntityAndThenUpdatesIt()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"entity-signal-{Guid.NewGuid():N}";
		string entityKey = Guid.NewGuid().ToString("N");

		using IHost workerHost = BuildWorkerHost(taskHub);
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			using WorkflowApiFactory apiFactory = new(RealStoreSettings(taskHub));
			IWorkflowApiClient client = CreateClient(apiFactory);

			// The entity does not exist yet: the first signal has to create it.
			ApiResponse<string> first = await client
				.SignalEntityAsync(taskHub, "counter", entityKey, new SignalEntityRequest { Operation = "add", Input = JsonSerializer.SerializeToElement(5) }, ct)
				.ConfigureAwait(true);
			Assert.True(first.IsSuccessStatusCode, (first.Error as ApiException)?.Content);

			await PollUntilAsync(
				() => GetEntity(client, taskHub, entityKey, ct),
				entity => entity?.State?.Contains(":5", StringComparison.Ordinal) == true,
				ct).ConfigureAwait(true);

			// And the second reaches the same entity rather than a fresh one.
			ApiResponse<string> second = await client
				.SignalEntityAsync(taskHub, "counter", entityKey, new SignalEntityRequest { Operation = "add", Input = JsonSerializer.SerializeToElement(10) }, ct)
				.ConfigureAwait(true);
			Assert.True(second.IsSuccessStatusCode, (second.Error as ApiException)?.Content);

			EntityResponse? updated = await PollUntilAsync(
				() => GetEntity(client, taskHub, entityKey, ct),
				entity => entity?.State?.Contains(":15", StringComparison.Ordinal) == true,
				ct).ConfigureAwait(true);
			Assert.NotNull(updated);
		}
		finally
		{
			await workerHost.StopAsync(ct).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate", Justification = "A test method name, not a CLR event.")]
	public async Task RaiseEvent_OverRest_AtAnEntity_IsRefused_AndCreatesNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"entity-raise-{Guid.NewGuid():N}";
		string entityKey = Guid.NewGuid().ToString("N");

		using IHost workerHost = BuildWorkerHost(taskHub);
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			using WorkflowApiFactory apiFactory = new(RealStoreSettings(taskHub));
			IWorkflowApiClient client = CreateClient(apiFactory);

			// An event raised at an entity would create it and choose its operation, which the signal policy guards, so
			// the raise-event route refuses it. Signal_OverRest_CreatesTheEntityAndThenUpdatesIt is the way in.
			ApiResponse<string> raised = await client
				.RaiseWorkflowEventAsync(taskHub, EntityInstanceId.Format("counter", entityKey), "add", JsonSerializer.SerializeToElement(5), ct)
				.ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.Conflict, raised.StatusCode);

			// Nothing was sent, so there is nothing for the worker to apply: wait as long as an applied signal would take.
			await Task.Delay(TimeSpan.FromSeconds(3), ct).ConfigureAwait(true);
			Assert.Null(await GetEntity(client, taskHub, entityKey, ct).ConfigureAwait(true));
		}
		finally
		{
			await workerHost.StopAsync(ct).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Call_OverRest_ReturnsTheEntitysReply()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"entity-call-{Guid.NewGuid():N}";
		string entityKey = Guid.NewGuid().ToString("N");

		using IHost workerHost = BuildWorkerHost(taskHub);
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			using WorkflowApiFactory apiFactory = new(RealStoreSettings(taskHub));
			IWorkflowApiClient client = CreateClient(apiFactory);

			// Refused until the worker has published itself, which it does just after starting.
			ApiResponse<StartWorkflowResponse> called = await PollUntilAsync(
				() => client.CallEntityAsync(taskHub, "counter", entityKey, new CallEntityRequest { Operation = "add", Input = JsonSerializer.SerializeToElement(5) }, ct),
				response => response.StatusCode != HttpStatusCode.NotImplemented,
				ct).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.Accepted, called.StatusCode);

			WorkflowInstanceResponse? finished = await PollUntilAsync(
				() => ReadOrNullAsync(client.GetWorkflowAsync(taskHub, called.Content!.InstanceId, ct)),
				instance => instance?.CompletedTime is not null,
				ct).ConfigureAwait(true);

			Assert.Equal("Completed", finished!.Status);
			Assert.Equal("5", finished.Output);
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
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(EntityRoundTripWorkflow));
			workerBuilder.AddEntity(_ => new CounterEntity(), "counter");
			workerBuilder.AddEntityCallWorkflow();
		});

		return builder.Build();
	}

	private Dictionary<string, string?> RealStoreSettings(string taskHub) => new(StringComparer.Ordinal)
	{
		["WorkflowApi:Authentication:DisableAuthorization"] = "true",
		[$"WorkflowApi:TaskHubs:{taskHub}:ConnectionString"] = fixture.ConnectionString,
	};

	private static Task<EntityResponse?> GetEntity(IWorkflowApiClient client, string taskHub, string entityKey, CancellationToken cancellationToken)
		=> ReadOrNullAsync(client.GetEntityAsync(taskHub, "counter", entityKey, includeState: true, cancellationToken: cancellationToken));

	private static async Task<EntityCleanupResponse> ListCleanupCandidates(IWorkflowApiClient client, string taskHub, CancellationToken cancellationToken)
	{
		ApiResponse<EntityCleanupResponse> response = await client
			.ListEntitiesForCleanupAsync(
				taskHub,
				new GoldBull.Workflow.Api.Client.EntityCleanupRequest { ReleaseOrphanedLocks = false, RemoveEmptyEntities = true },
				cancellationToken)
			.ConfigureAwait(true);
		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		return response.Content!;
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

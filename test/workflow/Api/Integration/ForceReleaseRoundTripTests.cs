// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Mvc.Testing;

using Refit;

namespace GoldBull.Workflow.Api.Integration;

/// <summary>
/// Proves force-release actually frees a <em>different, waiting</em> caller — not merely that a flag clears —
/// against a real, running <see cref="WorkflowWorker"/> and a real PostgreSQL database.
/// </summary>
/// <remarks>
/// A separate class from <see cref="EntityRoundTripTests"/> rather than one more fact in it: that class proves the
/// single-caller lock lifecycle (acquire, hold, release, cleanup-detection); this one needs two concurrent workflow
/// instances contending for the same entity and is a heavier, slower scenario in its own right.
/// <para>
/// <see cref="LockHolderWorkflow"/> holds its lock on a 90-second durable timer — far longer than this test's own
/// poll timeout — so <see cref="LockWaiterWorkflow"/> completing within that timeout can only mean the REST
/// force-release call actually took effect, not that the holder's own timer happened to elapse first.
/// </para>
/// </remarks>
/// <param name="fixture">The shared real PostgreSQL container, injected by xUnit.</param>
[Collection(nameof(RoundTripPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ForceReleaseRoundTripTests(PostgreSqlContainerFixture fixture)
{
	private static readonly TimeSpan _pollTimeout = TimeSpan.FromSeconds(30);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ForceRelease_FreesADifferentWaitingCaller()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"force-release-{Guid.NewGuid():N}";
		string entityKey = Guid.NewGuid().ToString("N");

		using IHost workerHost = BuildWorkerHost(taskHub);
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			using WorkflowApiFactory apiFactory = new(RealStoreSettings(taskHub));
			IWorkflowApiClient client = CreateClient(apiFactory);

			ApiResponse<StartWorkflowResponse> holderStarted = await client
				.StartWorkflowAsync(
					taskHub,
					new StartWorkflowRequest { Name = nameof(LockHolderWorkflow), Version = "V1", Input = JsonSerializer.SerializeToElement(new LockEntityKeyInput { EntityKey = entityKey }) },
					ct)
				.ConfigureAwait(true);
			Assert.True(holderStarted.IsSuccessStatusCode, (holderStarted.Error as ApiException)?.Content);

			// Confirms the holder actually got in before the waiter is even started, so the waiter's own lock
			// request is guaranteed to find the entity locked and defer, rather than racing to acquire it first.
			EntityResponse? locked = await PollUntilAsync(
				() => GetEntity(client, taskHub, entityKey, ct),
				entity => entity?.LockedBy is not null,
				ct).ConfigureAwait(true);
			Assert.NotNull(locked!.LockedBy);

			ApiResponse<StartWorkflowResponse> waiterStarted = await client
				.StartWorkflowAsync(
					taskHub,
					new StartWorkflowRequest { Name = nameof(LockWaiterWorkflow), Version = "V1", Input = JsonSerializer.SerializeToElement(new LockEntityKeyInput { EntityKey = entityKey }) },
					ct)
				.ConfigureAwait(true);
			Assert.True(waiterStarted.IsSuccessStatusCode, (waiterStarted.Error as ApiException)?.Content);
			string waiterInstanceId = waiterStarted.Content!.InstanceId;

			// The waiter's own lock request is now queued and deferred behind the holder's section - nothing
			// releases it without the force-release call below, short of the holder's own 90-second timer.
			ApiResponse<string> forceReleased = await client
				.ForceReleaseEntityLockAsync(taskHub, "counter", entityKey, new ControlRequest { Reason = "test: freeing a stuck holder" }, ct)
				.ConfigureAwait(true);
			Assert.True(forceReleased.IsSuccessStatusCode, (forceReleased.Error as ApiException)?.Content);

			// The proof: the waiter reaches Completed well within this poll's 30-second timeout, which it can only
			// do by acquiring the lock the force-release call freed - the holder's own timer has 90 seconds left.
			WorkflowInstanceResponse? completed = await PollUntilAsync(
				() => GetWorkflow(client, taskHub, waiterInstanceId, ct),
				instance => instance?.Status == "Completed",
				ct).ConfigureAwait(true);
			Assert.Equal("Completed", completed!.Status);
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
			// AddAnnotatedWorkflowsFrom registers exactly the type it is given, not its whole assembly - both
			// workflow types need their own call. Found by this test's own first run, which left LockWaiterWorkflow
			// unregistered and its instance permanently Pending, never even reaching its first checkpoint.
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(LockHolderWorkflow));
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(LockWaiterWorkflow));
			workerBuilder.AddEntity(_ => new CounterEntity(), "counter");
		});

		return builder.Build();
	}

	private Dictionary<string, string?> RealStoreSettings(string taskHub) => new(StringComparer.Ordinal)
	{
		["WorkflowApi:Authentication:DisableAuthorization"] = "true",
		[$"WorkflowApi:TaskHubs:{taskHub}:ConnectionString"] = fixture.ConnectionString,
	};

	private static Task<EntityResponse?> GetEntity(IWorkflowApiClient client, string taskHub, string entityKey, CancellationToken cancellationToken)
		=> ReadOrNullAsync(client.GetEntityAsync(taskHub, "counter", entityKey, includeState: false, cancellationToken: cancellationToken));

	private static Task<WorkflowInstanceResponse?> GetWorkflow(IWorkflowApiClient client, string taskHub, string instanceId, CancellationToken cancellationToken)
		=> ReadOrNullAsync(client.GetWorkflowAsync(taskHub, instanceId, cancellationToken));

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

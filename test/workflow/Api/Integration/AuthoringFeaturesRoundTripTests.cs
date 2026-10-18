// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Mvc.Testing;

using Npgsql;

using Refit;

namespace GoldBull.Workflow.Api.Integration;

/// <summary>
/// Proves the authoring features - awaitable events, a real event-receive timeout, scheduled start,
/// a control request held until a scheduled start, and sub-workflow retry with an explicit id - end to end
/// against a real, running <see cref="WorkflowWorker"/> and a real PostgreSQL database, matching
/// <see cref="RealStoreWorkerRoundTripTests"/>'s own reasoning for why a real store is necessary here: none of
/// these behaviors can transition an instance's status or hold a message's visibility the way <c>FakeWorkflowStore</c>
/// does.
/// </summary>
/// <param name="fixture">The shared real PostgreSQL container, injected by xUnit.</param>
[Collection(nameof(RoundTripPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class AuthoringFeaturesRoundTripTests(PostgreSqlContainerFixture fixture)
{
	private static readonly TimeSpan _pollTimeout = TimeSpan.FromSeconds(30);
	private static readonly TimeSpan _scheduledStartDelay = TimeSpan.FromSeconds(4);

	// LongRunningWorkflow/AlwaysFailsWorkflow both take EmptyInput, but an absent Input has never been exercised
	// against the real engine (every other test here always supplies one) - sending a real empty object rather
	// than leaving Input null avoids relying on an untested null-input deserialization path.
	private static readonly JsonElement _emptyInputJson = JsonDocument.Parse("{}").RootElement;

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ReceiveEventRoundTrip_TheInstanceWaitsUntilARestRaisedEventActuallyArrives()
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
				.StartWorkflowAsync(taskHub, new StartWorkflowRequest { Name = nameof(ReceiveBeforeRaiseWorkflow), Version = "V1", Input = _emptyInputJson }, ct)
				.ConfigureAwait(true);
			Assert.True(started.IsSuccessStatusCode, (started.Error as ApiException)?.Content);
			string instanceId = started.Content!.InstanceId;

			// Genuinely parked waiting, not merely accepted - proves the live-delivery path, not the buffered one.
			await PollUntilAsync(
				() => GetWorkflow(client, taskHub, instanceId, ct),
				instance => instance?.Status == "Running",
				ct).ConfigureAwait(true);

			JsonElement payload = JsonDocument.Parse("\"go\"").RootElement;
			ApiResponse<string> raised = await client.RaiseWorkflowEventAsync(taskHub, instanceId, "go", payload, ct).ConfigureAwait(true);
			Assert.True(raised.IsSuccessStatusCode, (raised.Error as ApiException)?.Content);

			await PollUntilAsync(
				() => GetWorkflow(client, taskHub, instanceId, ct),
				instance => instance?.Status == "Completed",
				ct).ConfigureAwait(true);
		}
		finally
		{
			await workerHost.StopAsync(ct).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ReceiveEventTimeoutRoundTrip_NothingArrivingFailsTheInstance()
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
				.StartWorkflowAsync(taskHub, new StartWorkflowRequest { Name = nameof(ReceiveTimeoutWorkflow), Version = "V1", Input = _emptyInputJson }, ct)
				.ConfigureAwait(true);
			Assert.True(started.IsSuccessStatusCode, (started.Error as ApiException)?.Content);
			string instanceId = started.Content!.InstanceId;

			await PollUntilAsync(
				() => GetWorkflow(client, taskHub, instanceId, ct),
				instance => instance?.Status == "Failed",
				ct).ConfigureAwait(true);
		}
		finally
		{
			await workerHost.StopAsync(ct).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeadlineRoundTrip_TheDeadlineFiringFailsTheInstance()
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
				.StartWorkflowAsync(taskHub, new StartWorkflowRequest { Name = nameof(DeadlineWorkflow), Version = "V1", Input = _emptyInputJson }, ct)
				.ConfigureAwait(true);
			Assert.True(started.IsSuccessStatusCode, (started.Error as ApiException)?.Content);
			string instanceId = started.Content!.InstanceId;

			await PollUntilAsync(
				() => GetWorkflow(client, taskHub, instanceId, ct),
				instance => instance?.Status == "Failed",
				ct).ConfigureAwait(true);
		}
		finally
		{
			await workerHost.StopAsync(ct).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ScheduledStartRoundTrip_TheInstanceIsNotClaimedBeforeItsScheduledStartTime()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"roundtrip-{Guid.NewGuid():N}";

		using IHost workerHost = BuildWorkerHost(taskHub);
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			using WorkflowApiFactory apiFactory = new(RealStoreSettings(taskHub));
			IWorkflowApiClient client = CreateClient(apiFactory);

			DateTime requestedAt = DateTime.UtcNow;
			DateTimeOffset startAt = DateTimeOffset.UtcNow.Add(_scheduledStartDelay);

			ApiResponse<StartWorkflowResponse> started = await client
				.StartWorkflowAsync(taskHub, new StartWorkflowRequest { Name = nameof(LongRunningWorkflow), Version = "V1", Input = _emptyInputJson, StartAt = startAt }, ct)
				.ConfigureAwait(true);
			Assert.True(started.IsSuccessStatusCode, (started.Error as ApiException)?.Content);
			string instanceId = started.Content!.InstanceId;

			WorkflowInstanceResponse? justCreated = await GetWorkflow(client, taskHub, instanceId, ct).ConfigureAwait(true);
			Assert.NotNull(justCreated);
			Assert.Equal("Pending", justCreated.Status);

			await PollUntilAsync(
				() => GetWorkflow(client, taskHub, instanceId, ct),
				instance => instance?.Status == "Running",
				ct).ConfigureAwait(true);
			Assert.True(
				DateTime.UtcNow - requestedAt >= _scheduledStartDelay - TimeSpan.FromSeconds(1),
				"The instance was claimed before its scheduled start time.");

			ApiResponse<string> terminated = await client.TerminateWorkflowAsync(taskHub, instanceId, new ControlRequest { Reason = "round trip" }, ct).ConfigureAwait(true);
			Assert.True(terminated.IsSuccessStatusCode, (terminated.Error as ApiException)?.Content);
		}
		finally
		{
			await workerHost.StopAsync(ct).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TerminateBeforeStartRoundTrip_TheTerminationAppliesOnceTheScheduledStartTimeArrives()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"roundtrip-{Guid.NewGuid():N}";

		using IHost workerHost = BuildWorkerHost(taskHub);
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			using WorkflowApiFactory apiFactory = new(RealStoreSettings(taskHub));
			IWorkflowApiClient client = CreateClient(apiFactory);

			DateTime requestedAt = DateTime.UtcNow;
			DateTimeOffset startAt = DateTimeOffset.UtcNow.Add(_scheduledStartDelay);

			ApiResponse<StartWorkflowResponse> started = await client
				.StartWorkflowAsync(taskHub, new StartWorkflowRequest { Name = nameof(LongRunningWorkflow), Version = "V1", Input = _emptyInputJson, StartAt = startAt }, ct)
				.ConfigureAwait(true);
			Assert.True(started.IsSuccessStatusCode, (started.Error as ApiException)?.Content);
			string instanceId = started.Content!.InstanceId;

			// Sent while the instance is still Pending, well before its scheduled start time.
			ApiResponse<string> terminated = await client.TerminateWorkflowAsync(taskHub, instanceId, new ControlRequest { Reason = "round trip" }, ct).ConfigureAwait(true);
			Assert.True(terminated.IsSuccessStatusCode, (terminated.Error as ApiException)?.Content);

			await PollUntilAsync(
				() => GetWorkflow(client, taskHub, instanceId, ct),
				instance => instance?.Status == "Terminated",
				ct).ConfigureAwait(true);
			Assert.True(
				DateTime.UtcNow - requestedAt >= _scheduledStartDelay - TimeSpan.FromSeconds(1),
				"The termination applied before the instance's scheduled start time.");
		}
		finally
		{
			await workerHost.StopAsync(ct).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SubWorkflowRetryRoundTrip_TheSecondAttemptUsesTheAttemptSuffixedInstanceIdAndSucceeds()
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
				.StartWorkflowAsync(taskHub, new StartWorkflowRequest { Name = nameof(SubWorkflowRetryParentWorkflow), Version = "V1", Input = _emptyInputJson }, ct)
				.ConfigureAwait(true);
			Assert.True(started.IsSuccessStatusCode, (started.Error as ApiException)?.Content);
			string parentInstanceId = started.Content!.InstanceId;
			string childBaseInstanceId = $"{parentInstanceId}-child";

			await PollUntilAsync(
				() => GetWorkflow(client, taskHub, parentInstanceId, ct),
				instance => instance?.Status == "Completed",
				ct).ConfigureAwait(true);

			WorkflowInstanceResponse? firstAttempt = await GetWorkflow(client, taskHub, childBaseInstanceId, ct).ConfigureAwait(true);
			Assert.NotNull(firstAttempt);
			Assert.Equal("Failed", firstAttempt.Status);

			WorkflowInstanceResponse? secondAttempt = await GetWorkflow(client, taskHub, $"{childBaseInstanceId}:attempt-2", ct).ConfigureAwait(true);
			Assert.NotNull(secondAttempt);
			Assert.Equal("Completed", secondAttempt.Status);
		}
		finally
		{
			await workerHost.StopAsync(ct).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task InstanceCreatedWhileAnEarlierSenderIsStillCommitting_StartsAndReceivesTheEventAfterItsStart()
	{
		// A sender that began before the instance was created has queued an event for its id and has not committed yet,
		// so the creation cannot see it and drops nothing. Once the sender commits, the event is due earlier than the
		// instance's start message and the instance's first claim holds it ahead of the start. The worker starts only
		// afterwards, so that its first claim is that one: a worker running all along would claim the start alone before
		// the sender committed, and the order would never matter.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"roundtrip-{Guid.NewGuid():N}";
		string instanceId = $"early-event-{Guid.NewGuid():N}";
		string earlyEvent = JsonPayloadSerializer.Default.Serialize(new WorkflowMessage
		{
			Event = new EventRaisedRecord { EventId = -1, Name = "go", Input = JsonSerializer.Serialize("go") },
			Instance = new WorkflowInstanceId { InstanceId = instanceId },
		})!;

		using IHost workerHost = BuildWorkerHost(taskHub);
		await workerHost.Services.GetRequiredService<IWorkflowStore>().CreateIfNotExistsAsync(ct).ConfigureAwait(true);

		NpgsqlConnection senderConnection = await fixture.DataSource.OpenConnectionAsync(ct).ConfigureAwait(true);
		await using (senderConnection.ConfigureAwait(true))
		{
			NpgsqlTransaction sender = await senderConnection.BeginTransactionAsync(ct).ConfigureAwait(true);
			await using (sender.ConfigureAwait(true))
			{
				// The row SP_SEND_MESSAGES inserts for an id that has no instance: due at the sender's transaction start.
				NpgsqlCommand send = new("INSERT INTO WORKFLOW.MESSAGES (HUB, TARGET_INSTANCE_ID, PAYLOAD) VALUES (@hub, @instance, @payload)", senderConnection, sender);
				await using (send.ConfigureAwait(true))
				{
					send.Parameters.AddWithValue("hub", taskHub);
					send.Parameters.AddWithValue("instance", instanceId);
					send.Parameters.AddWithValue("payload", earlyEvent);
					await send.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
				}

				using WorkflowApiFactory apiFactory = new(RealStoreSettings(taskHub));
				IWorkflowApiClient client = CreateClient(apiFactory);

				ApiResponse<StartWorkflowResponse> started = await client
					.StartWorkflowAsync(taskHub, new StartWorkflowRequest { Name = nameof(ReceiveBeforeRaiseWorkflow), Version = "V1", InstanceId = instanceId, Input = _emptyInputJson }, ct)
					.ConfigureAwait(true);
				Assert.True(started.IsSuccessStatusCode, (started.Error as ApiException)?.Content);

				await sender.CommitAsync(ct).ConfigureAwait(true);

				// The reproduction holds only if the event really is ahead of the start: fail here, not later, if it is not.
				IReadOnlyList<string> inbox = await ReadInboxAsync(taskHub, instanceId, ct).ConfigureAwait(true);
				Assert.Equal(2, inbox.Count);
				Assert.Contains("EventRaised", inbox[0], StringComparison.Ordinal);

				await workerHost.StartAsync(ct).ConfigureAwait(true);
				try
				{
					WorkflowInstanceResponse? completed = await PollUntilAsync(
						() => GetWorkflow(client, taskHub, instanceId, ct),
						instance => instance?.Status == "Completed",
						ct).ConfigureAwait(true);
					Assert.Equal("Completed", completed!.Status);
				}
				finally
				{
					await workerHost.StopAsync(ct).ConfigureAwait(true);
				}
			}
		}
	}

	private async Task<IReadOnlyList<string>> ReadInboxAsync(string taskHub, string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlCommand read = fixture.DataSource.CreateCommand("SELECT PAYLOAD FROM WORKFLOW.MESSAGES WHERE HUB = @hub AND TARGET_INSTANCE_ID = @instance ORDER BY AVAILABLE_AT, CREATED_AT, MESSAGE_ID");
		await using (read.ConfigureAwait(true))
		{
			read.Parameters.AddWithValue("hub", taskHub);
			read.Parameters.AddWithValue("instance", instanceId);

			List<string> payloads = [];
			NpgsqlDataReader reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(true);
			await using (reader.ConfigureAwait(true))
			{
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(true))
				{
					payloads.Add(reader.GetString(0));
				}
			}

			return payloads;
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
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(ReceiveBeforeRaiseWorkflow));
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(ReceiveTimeoutWorkflow));
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(DeadlineWorkflow));
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(SubWorkflowRetryParentWorkflow));
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(FailsOnceSubWorkflow));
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

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Agent.General;

/// <summary>
/// Groups every test class sharing this project's own <see cref="PostgreSqlContainerFixture"/> instance — separate
/// from every other test assembly's own collection of the same fixture type, since xUnit collections are scoped
/// per test assembly.
/// </summary>
[CollectionDefinition(nameof(AgentGeneralPostgreSqlCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit collection-definition marker type; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
	Justification = "xUnit's own convention for a collection-definition marker type is an '*Collection' suffix.")]
public sealed class AgentGeneralPostgreSqlCollection : ICollectionFixture<PostgreSqlContainerFixture>;

/// <summary>
/// End-to-end coverage for the <c>Agent.General</c> scenario: <c>Workflow</c>'s built-in
/// <c>CleanupWorkflowV2</c>, dispatched by the first-party hosting layer and persisted through the real
/// PostgreSQL provider against a live Testcontainers-hosted server.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="AgentGeneralPostgreSqlCollection"/>.</param>
[Collection(nameof(AgentGeneralPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class AgentGeneralIntegrationTests(PostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CleanupWorkflowV2_PurgesASeededOldCompletedInstance_AgainstTheRealPostgreSqlProvider()
	{
		string hubName = $"agent-general-{Guid.NewGuid():N}";

		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
		builder.Services.AddMetrics();
		builder.Services.AddSingleton(fixture.DataSource);
		builder.Services.AddPostgreSqlWorkflowStore(options => options.HubName = hubName);
		builder.Services.AddWorkflowClient();
		builder.Services.AddWorkflowWorker(workerBuilder =>
		{
			workerBuilder.AddWorkflowMaintenanceSteps();
			workerBuilder.AddCleanupWorkflow();
		});

		using IHost host = builder.Build();

		// Seeded before the host starts, and deliberately so — verified by reverting it, which fails 3 runs in 5.
		// The helper below claims the instance it seeds in order to checkpoint it into a Completed state, which
		// puts it in direct competition with the worker's own dispatcher; the worker wins often enough to make
		// this test flaky, and then tries to run a workflow name it has no registration for. Independent of
		// the missed-notification stall fixed alongside it: that one made the whole run slow, this one loses the
		// seed outright. Provisioning is idempotent, so calling it here and again from the hosted service costs
		// nothing.
		IWorkflowStore store = host.Services.GetRequiredService<IWorkflowStore>();
		await store.CreateIfNotExistsAsync(TestContext.Current.CancellationToken);
		string purgeEligibleInstanceId = await SeedOldCompletedInstanceAsync(store, DateTime.UtcNow.AddDays(-1));

		await host.StartAsync(TestContext.Current.CancellationToken);
		try
		{
			WorkflowClient client = host.Services.GetRequiredService<WorkflowClient>();

			// MaxAge=PT1S: the cursor starts at (now - 1s), so the seeded instance's day-old Created/CompletedTime
			// is immediately below threshold — the very first purge iteration is eligible to remove it, no
			// waiting for CleanupWorkflowV2's own internal timer beyond a near-instant catch-up tick.
			WorkflowInstanceId cleanupInstance = await client.StartWorkflowAsync(
				WORKFLOW_CLEANUP_NAME,
				WORKFLOW_CLEANUP_VERSION_2,
				new CleanupWorkflowV2Input { MaxAge = "PT1S", Frequency = "PT1H", Limit = 50 },
				TestContext.Current.CancellationToken);

			// CleanupWorkflowV2 never reaches a terminal status — every execution ends in ContinueAsNew, by
			// design — so completion can't be observed by waiting for one. Instead, poll the store directly for
			// the one real, externally-observable effect a genuine purge produces: the seeded instance
			// disappearing.
			bool purged = await PollUntilPurgedAsync(store, purgeEligibleInstanceId, TimeSpan.FromSeconds(15));

			await client.TerminateAsync(cleanupInstance.InstanceId, "test cleanup", TestContext.Current.CancellationToken).ConfigureAwait(true);

			Assert.True(purged, $"Expected the seeded instance '{purgeEligibleInstanceId}' to be purged within the timeout.");
		}
		finally
		{
			await host.StopAsync(TestContext.Current.CancellationToken);
		}
	}

	/// <summary>
	/// Seeds a directly-checkpointed, already-<see cref="WorkflowStatus.Completed"/> instance with a
	/// caller-chosen created/completed timestamp in the past — bypassing the workflow engine entirely,
	/// mirroring <c>Workflow.Store.ConformanceKit</c>'s own seeding helper, since a real cleanup run needs a real
	/// old-and-terminal row to purge, not one built up by actually running and waiting out a workflow.
	/// <see cref="WorkflowPurgeFilter"/> filters by created time, not completed time — this seeds both to
	/// the same value so the instance is purge-eligible either way.
	/// </summary>
	/// <param name="store">The store to seed directly.</param>
	/// <param name="completedAt">The instance's fabricated creation and completion timestamp.</param>
	/// <returns>The seeded instance's ID.</returns>
	private static async Task<string> SeedOldCompletedInstanceAsync(IWorkflowStore store, DateTime completedAt)
	{
		string instanceId = $"cleanup-test-{Guid.NewGuid():N}";
		string executionId = Guid.NewGuid().ToString("N");
		DateTime executionCreatedAt = completedAt;

		await store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			Name = "AgentGeneralSeededWorkflow",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken).ConfigureAwait(true);

		WorkflowClaim claim = (await store.TryClaimWorkflowAsync(
			WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(true))!;

		WorkflowSnapshot state = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
			Name = "AgentGeneralSeededWorkflow",
			Version = "1.0",
			Status = WorkflowStatus.Completed,
			CreatedTime = executionCreatedAt,
			LastUpdatedTime = completedAt,
			CompletedTime = completedAt,
		};

		await store.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(m => m.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			State = state,
		}, TestContext.Current.CancellationToken).ConfigureAwait(true);

		return instanceId;
	}

	/// <summary>
	/// Polls the store for <paramref name="instanceId"/>'s state until it disappears (purged) or
	/// <paramref name="timeout"/> elapses.
	/// </summary>
	/// <param name="store">The store to query.</param>
	/// <param name="instanceId">The instance to watch.</param>
	/// <param name="timeout">The maximum time to wait.</param>
	/// <returns><see langword="true"/> if the instance was observed purged within the timeout; otherwise <see langword="false"/>.</returns>
	private static async Task<bool> PollUntilPurgedAsync(IWorkflowStore store, string instanceId, TimeSpan timeout)
	{
		DateTime deadline = DateTime.UtcNow + timeout;
		while (DateTime.UtcNow < deadline)
		{
			WorkflowSnapshot? state = await store.GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken).ConfigureAwait(true);
			if (state is null)
			{
				return true;
			}

			await Task.Delay(TimeSpan.FromMilliseconds(250), TestContext.Current.CancellationToken).ConfigureAwait(true);
		}

		return false;
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;
using GoldBull.Workflow.Schedules;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// What the limit members of the PostgreSQL store read and write that the shared conformance cases do not cover: the
/// round trip of each record, the claim turn, the keys of scheduled and started instances and the cleanup of keys.
/// </summary>
/// <param name="fixture">The shared database.</param>
/// <remarks>The expectations are what the XML documentation of the facet and of the records states.</remarks>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PostgreSqlWorkflowStoreLimitTests(PostgreSqlContainerFixture fixture)
{
	[Fact]
	public async Task ALimit_ReadsBackAsItWasSet_AndADeclarationKeepsIt()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlWorkflowStore store = await StartStoreAsync(ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			IWorkflowLimitStore limits = store;
			WorkflowLimitDefinition rated = new() { Name = "b", RatePermits = 5, RatePeriod = TimeSpan.FromMilliseconds(1500), Burst = 3 };
			WorkflowLimitDefinition concurrent = new() { Name = "B", MaxConcurrent = 2 };

			Assert.True(await limits.SetLimitAsync(rated, cancellationToken: ct).ConfigureAwait(true));
			Assert.True(await limits.SetLimitAsync(concurrent, onlyIfAbsent: true, ct).ConfigureAwait(true));
			Assert.False(await limits.SetLimitAsync(concurrent with { MaxConcurrent = 9 }, onlyIfAbsent: true, ct).ConfigureAwait(true));

			// Ordinal order: the capital comes first.
			Assert.Equal([concurrent, rated], await limits.ListLimitsAsync(ct).ConfigureAwait(true));
			Assert.True(await limits.DeleteLimitAsync("b", ct).ConfigureAwait(true));
			Assert.False(await limits.DeleteLimitAsync("b", ct).ConfigureAwait(true));
			Assert.Equal([concurrent], await limits.ListLimitsAsync(ct).ConfigureAwait(true));
			_ = await Assert.ThrowsAnyAsync<ArgumentException>(
				() => limits.SetLimitAsync(new WorkflowLimitDefinition { Name = "c", RatePermits = 1 }, cancellationToken: ct)).ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task FairnessSettingsAndKeys_ReadBackAsTheyWereSet()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlWorkflowStore store = await StartStoreAsync(ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			IWorkflowLimitStore limits = store;
			Assert.Equal(new WorkflowFairnessSettings(), await limits.GetFairnessSettingsAsync(ct).ConfigureAwait(true));

			WorkflowFairnessSettings settings = new() { Enabled = true, DefaultWeight = 4, DefaultMaxRunning = 7 };
			Assert.True(await limits.SetFairnessSettingsAsync(settings, onlyIfAbsent: true, ct).ConfigureAwait(true));
			Assert.False(await limits.SetFairnessSettingsAsync(new WorkflowFairnessSettings(), onlyIfAbsent: true, ct).ConfigureAwait(true));
			Assert.Equal(settings, await limits.GetFairnessSettingsAsync(ct).ConfigureAwait(true));

			foreach (string key in (string[])["tenant", string.Empty])
			{
				WorkflowFairnessKey configuration = new() { Key = key, Weight = 9 };
				Assert.Null(await limits.GetFairnessKeyAsync(key, ct).ConfigureAwait(true));
				Assert.True(await limits.SetFairnessKeyAsync(configuration, onlyIfAbsent: true, ct).ConfigureAwait(true));
				Assert.False(await limits.SetFairnessKeyAsync(configuration with { Weight = 2 }, onlyIfAbsent: true, ct).ConfigureAwait(true));
				Assert.Equal(configuration, await limits.GetFairnessKeyAsync(key, ct).ConfigureAwait(true));
				Assert.True(await limits.DeleteFairnessKeyAsync(key, ct).ConfigureAwait(true));
				Assert.False(await limits.DeleteFairnessKeyAsync(key, ct).ConfigureAwait(true));
				Assert.Null(await limits.GetFairnessKeyAsync(key, ct).ConfigureAwait(true));
			}
		}
	}

	[Fact]
	public async Task Usage_ReportsRunningWaitingAndTheOldestWait_PerKey()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlWorkflowStore store = await StartStoreAsync(ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			IWorkflowLimitStore limits = store;
			_ = await limits.SetFairnessKeyAsync(new WorkflowFairnessKey { Key = "a", Weight = 3, MaxRunning = 1 }, cancellationToken: ct).ConfigureAwait(true);
			await QueueStepsAsync(store, ct, Step("one", "a"), Step("two", "a"), Step("free", fairnessKey: null)).ConfigureAwait(true);

			IReadOnlyList<WorkflowFairnessUsage> usage = await limits.GetFairnessUsageAsync(ct).ConfigureAwait(true);

			Assert.Equal(["a", string.Empty], usage.Select(entry => entry.Key));
			Assert.Equal((3, 1, 1, 1), (usage[0].Weight, usage[0].MaxRunning, usage[0].Running, usage[0].Waiting));
			Assert.Equal(DateTimeKind.Utc, usage[0].OldestWaitingAt!.Value.Kind);
			Assert.Equal((1, (int?)null, 1, 0, (DateTime?)null), (usage[1].Weight, usage[1].MaxRunning, usage[1].Running, usage[1].Waiting, usage[1].OldestWaitingAt));
		}
	}

	[Fact]
	public async Task AClaimThatFindsNothing_TakesNoTurn()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlWorkflowStore store = await StartStoreAsync(ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			IWorkflowStore engine = store;

			// Were each of these a turn, the next claim would be the ninth, which looks at Normal first.
			for (int i = 0; i < 8; i++)
			{
				Assert.Null(await engine.TryClaimStepAsync(TimeSpan.Zero, ct).ConfigureAwait(true));
			}

			await QueueStepsAsync(store, ct, Step("normal", null), Step("high", null) with { Priority = WorkflowStepPriority.High }).ConfigureAwait(true);

			Assert.Equal("high", (await engine.TryClaimStepAsync(TimeSpan.Zero, ct).ConfigureAwait(true))!.Payload);
		}
	}

	[Fact]
	public async Task AnInstanceAScheduleStarts_AndAChildAStepTurnStarts_KeepTheirFairnessKey()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlWorkflowStore store = await StartStoreAsync(ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			IWorkflowScheduleStore schedules = store;
			WorkflowSchedule schedule = await schedules.CreateScheduleAsync(
				new WorkflowScheduleDefinition { Id = "nightly", WorkflowName = "Name", Cron = "0 0 * * *", TimeZoneId = "UTC", FairnessKey = "tenant-s" },
				nextDueAt: null, "test", ct).ConfigureAwait(true);

			// The turn goes first: the start of the scheduled instance would otherwise be claimed for it.
			WorkflowOutboundMessage child = new()
			{
				TargetInstanceId = "child",
				Payload = "start",
				TargetInstanceBootstrap = new WorkflowInstanceBootstrap
				{
					ExecutionId = "first",
					ExecutionCreatedAt = DateTime.UtcNow,
					Name = "Name",
					Version = "1.0",
					FairnessKey = "tenant-c",
				},
			};
			await CheckpointAsync(store, "parent", [], [child], ct).ConfigureAwait(true);

			_ = await schedules.StartScheduledAsync(
				schedule.Definition.Id, schedule.Revision, [Request("scheduled") with { FairnessKey = "tenant-s" }], ct).ConfigureAwait(true);

			IWorkflowStateStore states = store;
			Assert.Equal("tenant-s", (await states.GetWorkflowStateAsync("scheduled", executionId: null, ct).ConfigureAwait(true))!.FairnessKey);
			Assert.Equal("tenant-c", (await states.GetWorkflowStateAsync("child", executionId: null, ct).ConfigureAwait(true))!.FairnessKey);
			Assert.Equal("tenant-s", Assert.Single(await states.GetAllExecutionStatesAsync("scheduled", ct).ConfigureAwait(true)).FairnessKey);
		}
	}

	[Fact]
	public async Task Maintenance_RemovesAnUnusedFairnessKey()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlWorkflowStore store = await StartStoreAsync(ct).ConfigureAwait(true);
		await using (store.ConfigureAwait(true))
		{
			IWorkflowLimitStore limits = store;
			_ = await limits.SetFairnessKeyAsync(new WorkflowFairnessKey { Key = "gone", Weight = 2 }, cancellationToken: ct).ConfigureAwait(true);
			_ = await limits.DeleteFairnessKeyAsync("gone", ct).ConfigureAwait(true);

			// Unused for longer than cleanup waits, without waiting that long.
			await ExecuteAsync(store.HubName, "UPDATE workflow.fairness_keys SET idle_since = CURRENT_TIMESTAMP - INTERVAL '2 days' WHERE hub = @hub", ct).ConfigureAwait(true);

			Assert.True(await ((IWorkflowStoreMaintenance)store).RunMaintenanceAsync(ct).ConfigureAwait(true));

			NpgsqlCommand count = fixture.DataSource.CreateCommand("SELECT count(*) FROM workflow.fairness_keys WHERE hub = @hub");
			await using (count.ConfigureAwait(true))
			{
				_ = count.Parameters.AddWithValue("hub", store.HubName);
				Assert.Equal(0L, await count.ExecuteScalarAsync(ct).ConfigureAwait(true));
			}
		}
	}

	private static WorkflowOutboundMessage Step(string payload, string? fairnessKey)
		=> new() { TargetInstanceId = "steps", Payload = payload, FairnessKey = fairnessKey };

	private static CreateWorkflowRequest Request(string instanceId) => new()
	{
		InstanceId = instanceId,
		ExecutionId = "first",
		ExecutionCreatedAt = DateTime.UtcNow,
		Name = "Name",
		Version = "1.0",
		StartMessagePayload = "start",
		DedupeStatuses = [],
	};

	private static Task QueueStepsAsync(PostgreSqlWorkflowStore store, CancellationToken cancellationToken, params WorkflowOutboundMessage[] steps)
		=> CheckpointAsync(store, "steps", steps, [], cancellationToken);

	/// <summary>Creates an instance, claims its start and checkpoints the turn with the given messages.</summary>
	private static async Task CheckpointAsync(
		PostgreSqlWorkflowStore store,
		string instanceId,
		IReadOnlyList<WorkflowOutboundMessage> steps,
		IReadOnlyList<WorkflowOutboundMessage> messages,
		CancellationToken cancellationToken)
	{
		IWorkflowStore engine = store;
		CreateWorkflowRequest request = Request(instanceId);
		await engine.CreateWorkflowAsync(request, cancellationToken).ConfigureAwait(false);
		WorkflowClaim claim = (await engine.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(false))!;
		Assert.Equal(instanceId, claim.InstanceId);
		await engine.CheckpointWorkflowAsync(
			new WorkflowStoreCheckpoint
			{
				InstanceId = instanceId,
				ExecutionId = request.ExecutionId,
				ExecutionCreatedAt = request.ExecutionCreatedAt,
				LockToken = claim.LockToken,
				NewHistoryEvents = [],
				ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
				WorkflowMessages = messages,
				TimerMessages = [],
				StepMessages = steps,
			},
			cancellationToken).ConfigureAwait(false);
	}

	private async Task ExecuteAsync(string hub, string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", hub);
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Starts a store on a hub of its own.</summary>
	private async Task<PostgreSqlWorkflowStore> StartStoreAsync(CancellationToken cancellationToken)
	{
		PostgreSqlWorkflowStore store = new(
			fixture.DataSource,
			Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = $"limit-store-{Guid.NewGuid():N}", EnableListenNotify = false, LeaseDuration = TimeSpan.FromMinutes(10) }),
			NullLogger<PostgreSqlWorkflowStore>.Instance);
		await store.CreateIfNotExistsAsync(cancellationToken).ConfigureAwait(false);
		await store.StartAsync(cancellationToken).ConfigureAwait(false);
		return store;
	}
}

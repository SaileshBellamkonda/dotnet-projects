// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Store;

/// <summary>
/// A hub without weighted order pays nothing for it: its steps get no tag, and no index of tagged steps is read, also
/// while limits, caps, priorities and stored weights are in use.
/// </summary>
/// <param name="fixture">The shared container.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PostgreSqlFairnessCostTests(PostgreSqlContainerFixture fixture)
{
	private const string HUB = "cost-hub";

	private const string APPLICATION = "fairness-cost";

	// The indexes that hold only tagged steps, found by their condition: the ready steps, the chain of each key, the
	// steps that come due and the waiting ones without a place.
	private const string TAG_INDEXES = """
		SELECT i.indexrelid::REGCLASS::TEXT FROM pg_index AS i
		WHERE i.indrelid = 'workflow.step_messages'::REGCLASS AND pg_get_expr(i.indpred, i.indrelid) ~ '(fair_ready|fair_tag IS NOT NULL|fair_tag = )'
		""";

	private const string TAGGED = "SELECT count(*)::TEXT FROM workflow.step_messages WHERE hub = '@hub' AND (fair_tag IS NOT NULL OR fair_ready)";

	[Fact]
	public async Task AHubWithoutWeightedOrder_TagsNoStep_AndReadsNoTagIndex()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			foreach (string schema in new[] { "core", "workflow" })
			{
				foreach ((_, string path) in SchemaScripts.List(schema))
				{
					await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(path, ct).ConfigureAwait(true), ct).ConfigureAwait(true);
				}
			}

			await SqlStatements.ExecuteAsync(database.DataSource, "CALL workflow.sp_ensure_partitions()", ct).ConfigureAwait(true);
			string name = (string)(await SqlStatements.ReadValueAsync(database.DataSource, "SELECT current_database()::TEXT", ct).ConfigureAwait(true))!;

			// A data source of its own, closed before the statistics are read: a backend reports them as it ends.
			NpgsqlDataSource work = NpgsqlDataSource.Create(
				new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = name, ApplicationName = APPLICATION }.ConnectionString);
			await using (work.ConfigureAwait(true))
			{
				await RunWithoutWeightedOrderAsync(work, ct).ConfigureAwait(true);
			}

			await WaitForBackendsToEndAsync(database.DataSource, ct).ConfigureAwait(true);

			string[] indexes = await SqlStatements.ReadStringsAsync(database.DataSource, TAG_INDEXES, ct).ConfigureAwait(true);
			Assert.True(indexes.Length >= 5, $"Expected the five indexes of tagged steps, found: {string.Join(", ", indexes)}");
			Assert.Equal(
				["0"],
				await SqlStatements.ReadStringsAsync(
					database.DataSource,
					$"SELECT COALESCE(sum(s.idx_scan), 0)::TEXT FROM pg_stat_user_indexes AS s WHERE s.indexrelid::REGCLASS::TEXT IN ({TAG_INDEXES})",
					ct).ConfigureAwait(true));

			// The same database does tag the steps of a hub with weighted order, so the count of zero above means something.
			await RunWithWeightedOrderAsync(database.DataSource, ct).ConfigureAwait(true);
		}
	}

	private static async Task RunWithoutWeightedOrderAsync(NpgsqlDataSource dataSource, CancellationToken cancellationToken)
	{
		PostgreSqlWorkflowStore store = await StartStoreAsync(dataSource, HUB, cancellationToken).ConfigureAwait(false);
		await using (store.ConfigureAwait(false))
		{
			IWorkflowStore work = store;
			IWorkflowLimitStore limits = store;
			_ = await limits.SetFairnessSettingsAsync(new WorkflowFairnessSettings { Enabled = false }, cancellationToken: cancellationToken).ConfigureAwait(false);
			_ = await limits.SetLimitAsync(new WorkflowLimitDefinition { Name = "api", MaxConcurrent = 1 }, cancellationToken: cancellationToken).ConfigureAwait(false);
			_ = await limits.SetFairnessKeyAsync(new WorkflowFairnessKey { Key = "a", Weight = 3, MaxRunning = 1 }, cancellationToken: cancellationToken).ConfigureAwait(false);

			await ScheduleAsync(store, "instance", cancellationToken).ConfigureAwait(false);
			Assert.Equal(["0"], await CountTaggedAsync(dataSource, HUB, cancellationToken).ConfigureAwait(false));

			// Every way a step is given back, admitted and judged again.
			StepClaim first = Assert.IsType<StepClaim>(await work.TryClaimStepAsync(TimeSpan.Zero, cancellationToken).ConfigureAwait(false));
			await work.AbandonStepAsync(first.MessageId, first.LockToken, cancellationToken).ConfigureAwait(false);
			_ = await limits.SetLimitAsync(new WorkflowLimitDefinition { Name = "api", MaxConcurrent = 2 }, cancellationToken: cancellationToken).ConfigureAwait(false);
			_ = await limits.SetFairnessKeyAsync(new WorkflowFairnessKey { Key = "a", Weight = 5, MaxRunning = 2 }, cancellationToken: cancellationToken).ConfigureAwait(false);
			_ = await limits.AdmitWaitingStepsAsync(cancellationToken).ConfigureAwait(false);

			while (await work.TryClaimStepAsync(TimeSpan.Zero, cancellationToken).ConfigureAwait(false) is StepClaim claim)
			{
				await work.CompleteStepAsync(
					new StepCompletion
					{
						MessageId = claim.MessageId,
						LockToken = claim.LockToken,
						Response = new WorkflowOutboundMessage { TargetInstanceId = claim.InstanceId, Payload = "done" },
					},
					cancellationToken).ConfigureAwait(false);
			}

			Assert.True(await limits.DeleteFairnessKeyAsync("a", cancellationToken).ConfigureAwait(false));
			// The step of the undefined limit is still queued.
			Assert.Equal(["0"], await CountTaggedAsync(dataSource, HUB, cancellationToken).ConfigureAwait(false));
		}
	}

	private static async Task RunWithWeightedOrderAsync(NpgsqlDataSource dataSource, CancellationToken cancellationToken)
	{
		const string WEIGHTED = "cost-hub-weighted";
		PostgreSqlWorkflowStore store = await StartStoreAsync(dataSource, WEIGHTED, cancellationToken).ConfigureAwait(false);
		await using (store.ConfigureAwait(false))
		{
			IWorkflowLimitStore limits = store;
			_ = await limits.SetFairnessSettingsAsync(new WorkflowFairnessSettings { Enabled = true }, cancellationToken: cancellationToken).ConfigureAwait(false);
			await ScheduleAsync(store, "instance", cancellationToken).ConfigureAwait(false);

			Assert.NotEqual(["0"], await CountTaggedAsync(dataSource, WEIGHTED, cancellationToken).ConfigureAwait(false));
		}
	}

	private static async Task<PostgreSqlWorkflowStore> StartStoreAsync(NpgsqlDataSource dataSource, string hub, CancellationToken cancellationToken)
	{
		await SqlStatements.ExecuteAsync(dataSource, $"CALL workflow.sp_ensure_hub('{hub}')", cancellationToken).ConfigureAwait(false);
		return new PostgreSqlWorkflowStore(
			dataSource,
			Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = hub, EnableListenNotify = false }),
			NullLogger<PostgreSqlWorkflowStore>.Instance);
	}

	private static Task<string[]> CountTaggedAsync(NpgsqlDataSource dataSource, string hub, CancellationToken cancellationToken)
		=> SqlStatements.ReadStringsAsync(dataSource, TAGGED.Replace("@hub", hub, StringComparison.Ordinal), cancellationToken);

	// One checkpoint with a step of every kind: plain, of each level, limited, keyed, capped and under a limit nobody defined.
	private static async Task ScheduleAsync(IWorkflowStore store, string instanceId, CancellationToken cancellationToken)
	{
		await store.CreateWorkflowAsync(
			new CreateWorkflowRequest
			{
				InstanceId = instanceId,
				ExecutionId = "execution",
				ExecutionCreatedAt = DateTime.UtcNow,
				Name = "Cost",
				Version = "1.0",
				StartMessagePayload = "start",
				DedupeStatuses = [],
			},
			cancellationToken).ConfigureAwait(false);
		WorkflowClaim claim = Assert.IsType<WorkflowClaim>(
			await store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false));
		await store.CheckpointWorkflowAsync(
			new WorkflowStoreCheckpoint
			{
				InstanceId = instanceId,
				ExecutionId = "execution",
				ExecutionCreatedAt = claim.ExecutionCreatedAt,
				LockToken = claim.LockToken,
				NewHistoryEvents = [],
				ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
				WorkflowMessages = [],
				TimerMessages = [],
				StepMessages =
				[
					Step("plain"),
					Step("high") with { Priority = WorkflowStepPriority.High },
					Step("low") with { Priority = WorkflowStepPriority.Low },
					Step("limited") with { Limit = new WorkflowStepLimit("api") },
					Step("limited-too") with { Limit = new WorkflowStepLimit("api") },
					Step("keyed") with { FairnessKey = "a" },
					Step("keyed-too") with { FairnessKey = "a" },
					Step("other") with { FairnessKey = "b" },
					Step("undefined") with { Limit = new WorkflowStepLimit("undefined") },
				],
				State = null,
			},
			cancellationToken).ConfigureAwait(false);

		WorkflowOutboundMessage Step(string payload) => new() { TargetInstanceId = instanceId, Payload = payload };
	}

	private static async Task WaitForBackendsToEndAsync(NpgsqlDataSource dataSource, CancellationToken cancellationToken)
	{
		string backends = $"SELECT count(*)::TEXT FROM pg_stat_activity WHERE datname = current_database() AND application_name = '{APPLICATION}'";
		for (int attempt = 0; attempt < 100; attempt++)
		{
			if (await SqlStatements.ReadValueAsync(dataSource, backends, cancellationToken).ConfigureAwait(false) is "0")
			{
				return;
			}

			await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
		}

		Assert.Fail("The sessions of the run did not end, so their statistics may not have been reported.");
	}
}

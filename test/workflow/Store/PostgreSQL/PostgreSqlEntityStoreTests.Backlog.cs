// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlEntityStoreTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntityBacklog_MessagesQueuedForTheEntity_AreListedOldestFirst()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: null, exists: false).ConfigureAwait(true);

		await Seeder.SendMessagesAsync(
			[
				new WorkflowOutboundMessage
				{
					TargetInstanceId = instanceId,
					Payload = """{"eventType":"EntityCallScheduled","name":"add","input":"1"}""",
					AvailableAt = DateTime.UtcNow,
				},
				new WorkflowOutboundMessage
				{
					TargetInstanceId = instanceId,
					Payload = """{"eventType":"EntityCallScheduled","name":"subtract","input":"2"}""",
					AvailableAt = DateTime.UtcNow.AddSeconds(1),
				},
			],
			ct).ConfigureAwait(true);

		IReadOnlyList<EntityBacklogMessageEnvelope> backlog = await Entities.ListEntityBacklogAsync(instanceId, limit: 50, ct).ConfigureAwait(true);

		Assert.Equal(2, backlog.Count);
		Assert.Contains("\"name\":\"add\"", backlog[0].Payload, StringComparison.Ordinal);
		Assert.Contains("\"name\":\"subtract\"", backlog[1].Payload, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntityBacklog_MessagesOfOneSend_AreListedInTheOrderSent()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: null, exists: false).ConfigureAwait(true);
		List<WorkflowOutboundMessage> messages = [.. Enumerable.Range(1, 8).Select(position => new WorkflowOutboundMessage
		{
			TargetInstanceId = instanceId,
			Payload = $$"""{"eventType":"EntityCallScheduled","position":{{position}}}""",
		})];

		await Seeder.SendMessagesAsync(messages, ct).ConfigureAwait(true);
		IReadOnlyList<EntityBacklogMessageEnvelope> backlog = await Entities.ListEntityBacklogAsync(instanceId, limit: 50, ct).ConfigureAwait(true);

		Assert.Equal(messages.Select(message => message.Payload), backlog.Select(message => message.Payload));
	}

	[Theory]
	[InlineData("SELECT * FROM workflow.fn_query_entities(p_hub => @hub, p_page_size => 10)")]
	[InlineData("SELECT * FROM workflow.fn_list_entities_for_cleanup(p_hub => @hub, p_remove_empty_entities => TRUE, p_limit => 10)")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnEntityPage_FetchesEachExecutionByItsKey_InsteadOfReadingThoseOfTheHub(string call)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await SeedEntitiesAmongOtherExecutionsAsync(ct).ConfigureAwait(true);

		string plans = await RoutinePlans.ExplainAsync(fixture.DataSource, call, _store.HubName, ct).ConfigureAwait(true);

		string partition = $"executions_{DateTime.UtcNow.AddMinutes(-1):yyyy_MM}";
		Assert.Contains($"on {partition}", plans, StringComparison.Ordinal);
		Assert.DoesNotContain($"Seq Scan on {partition}", plans, StringComparison.Ordinal);
		Assert.Contains("using idx_instances_entities_order on instances", plans, StringComparison.Ordinal);
		Assert.DoesNotContain("Hash Join", plans, StringComparison.Ordinal);
		Assert.DoesNotContain("Merge Join", plans, StringComparison.Ordinal);
	}

	/// <summary>Seeds entities, half of them empty, among many times as many executions of workflows.</summary>
	private async Task SeedEntitiesAmongOtherExecutionsAsync(CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("""
			WITH seeded AS (
				SELECT CASE WHEN g <= 2000 THEN '@seed@' ELSE 'seed-' END || g AS instance_id,
					CASE WHEN g <= 2000 AND g % 2 = 0 THEN '{"entityExists":true}' END AS custom_status,
					CURRENT_TIMESTAMP - INTERVAL '1 minute' AS created_at
				FROM generate_series(1, 10000) AS g
			), instances AS (
				INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status)
				SELECT @hub, s.instance_id, 'execution', s.created_at, 'Completed'
				FROM seeded AS s
			)
			INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status, custom_status)
			SELECT @hub, s.instance_id, 'execution', s.created_at, 'Seed', 'Completed', s.custom_status
			FROM seeded AS s
			""");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _store.HubName);
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}

		NpgsqlCommand analyze = fixture.DataSource.CreateCommand("ANALYZE workflow.executions, workflow.instances");
		await using (analyze.ConfigureAwait(false))
		{
			_ = await analyze.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntityBacklog_AnEntityWithNoBacklog_ReturnsAnEmptyList()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: """{"value":1}""", exists: true).ConfigureAwait(true);

		IReadOnlyList<EntityBacklogMessageEnvelope> backlog = await Entities.ListEntityBacklogAsync(instanceId, limit: 50, ct).ConfigureAwait(true);

		Assert.Empty(backlog);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntityBacklog_RespectsTheLimit()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: null, exists: false).ConfigureAwait(true);

		await Seeder.SendMessagesAsync(
			[
				new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EntityCallScheduled","name":"a"}""" },
				new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EntityCallScheduled","name":"b"}""" },
				new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EntityCallScheduled","name":"c"}""" },
			],
			ct).ConfigureAwait(true);

		IReadOnlyList<EntityBacklogMessageEnvelope> backlog = await Entities.ListEntityBacklogAsync(instanceId, limit: 2, ct).ConfigureAwait(true);

		Assert.Equal(2, backlog.Count);
	}

	/// <summary>
	/// The corruption-relevant proof: listing a peek must have no effect on delivery. Corruption-checked by
	/// temporarily wrapping <c>FN_LIST_ENTITY_BACKLOG</c>'s body in a <c>DELETE ... RETURNING</c> in place of the
	/// plain <c>SELECT</c> — the message stops being claimable afterward, confirming this assertion is load-bearing
	/// and not vacuous, then reverted.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListEntityBacklog_IsAPeek_TheMessageIsStillClaimableAfterListing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string instanceId = EntityInstanceId.Format("counter", Guid.NewGuid().ToString("N"));
		await SeedEntityAsync(instanceId, state: null, exists: false).ConfigureAwait(true);

		await Seeder.SendMessagesAsync(
			[new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"EntityCallScheduled","name":"add"}""" }],
			ct).ConfigureAwait(true);

		IReadOnlyList<EntityBacklogMessageEnvelope> backlog = await Entities.ListEntityBacklogAsync(instanceId, limit: 50, ct).ConfigureAwait(true);
		Assert.Single(backlog);

		// Confirm the peek above did not consume the message.
		WorkflowClaim? claim = await Seeder.TryClaimWorkflowAsync(WorkflowWorkItemKind.Entity, TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);
		Assert.NotNull(claim);
		Assert.Equal(instanceId, claim.InstanceId);
		Assert.Single(claim.Messages);
	}
}

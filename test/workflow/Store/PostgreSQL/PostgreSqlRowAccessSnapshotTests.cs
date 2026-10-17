// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves a listing function returns exactly the rows whose access it recorded, even when another transaction adds a
/// row while the access is being recorded.
/// </summary>
/// <remarks>
/// A function that reads the keys to record and then reads the rows to return takes two snapshots, and the second one
/// can see a row the first one did not. The test holds the access table, so the function stops between the two, and
/// adds a row before it lets go.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is fixed and literal; every value is parameterized.")]
public sealed class PostgreSqlRowAccessSnapshotTests(PostgreSqlContainerFixture fixture)
{
	private const int WAIT_SECONDS = 30;
	private const int POLL_MILLISECONDS = 25;

	[Theory]
	[InlineData(
		"INSERT INTO workflow.api_keys (hub_name, name, key_prefix, key_digest, pepper_version, scopes) VALUES (@hub, @id, left(md5(@hub || @id), 16), sha256('digest'), 1, 'scope')",
		"workflow.fn_list_api_keys(@hub)")]
	[InlineData(
		"INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status) VALUES (@hub, 'instance', @id, CURRENT_TIMESTAMP, 'Name', 'Completed')",
		"workflow.fn_get_all_execution_states(@hub, 'instance')")]
	[InlineData(
		"INSERT INTO workflow.step_messages (hub, instance_id, execution_id, payload) VALUES (@hub, 'instance', @id, 'step')",
		"workflow.fn_get_step_queue(@hub, 'instance')")]
	[InlineData(
		"INSERT INTO workflow.workers (hub, worker_id, heartbeat_interval, definitions) VALUES (@hub, @id, INTERVAL '30 seconds', '[]'::JSONB)",
		"workflow.fn_list_workers(@hub)")]
	[InlineData(
		"INSERT INTO workflow.messages (hub, target_instance_id, payload) VALUES (@hub, '@counter@a', @id)",
		"workflow.fn_list_entity_backlog(@hub, '@counter@a')")]
	[InlineData(
		"WITH instance AS (INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status) VALUES (@hub, '@counter@' || @id, 'current', CURRENT_TIMESTAMP, 'Running') RETURNING *) INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status, custom_status) SELECT hub, instance_id, current_execution_id, current_execution_created_at, 'EntityHost', 'Running', '{\"entityExists\":true}' FROM instance",
		"workflow.fn_query_entities(@hub)")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AListing_WithARowAddedWhileTheAccessIsRecorded_ReturnsOnlyTheRowsItRecorded(string insert, string listing)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = $"snapshot-{Guid.NewGuid():N}";
		await ExecuteAsync("CALL workflow.sp_ensure_partitions()", hub, "none", ct).ConfigureAwait(true);
		await ExecuteAsync(insert, hub, "first", ct).ConfigureAwait(true);

		NpgsqlConnection holder = await fixture.DataSource.OpenConnectionAsync(ct).ConfigureAwait(true);
		await using (holder.ConfigureAwait(true))
		{
			NpgsqlConnection reader = await fixture.DataSource.OpenConnectionAsync(ct).ConfigureAwait(true);
			await using (reader.ConfigureAwait(true))
			{
				NpgsqlTransaction transaction = await holder.BeginTransactionAsync(ct).ConfigureAwait(true);
				await using (transaction.ConfigureAwait(true))
				{
					NpgsqlCommand lockTable = new("LOCK TABLE core.audit_table_row_last_accessed IN EXCLUSIVE MODE", holder, transaction);
					await using (lockTable.ConfigureAwait(true))
					{
						_ = await lockTable.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
					}

					NpgsqlCommand count = new($"SELECT count(*) FROM {listing}", reader);
					await using (count.ConfigureAwait(true))
					{
						_ = count.Parameters.AddWithValue("hub", hub);
						Task<object?> listed = count.ExecuteScalarAsync(ct);
						await WaitUntilBlockedAsync(listed, reader.ProcessID, ct).ConfigureAwait(true);

						await ExecuteAsync(insert, hub, "second", ct).ConfigureAwait(true);
						await transaction.CommitAsync(ct).ConfigureAwait(true);

						Assert.Equal(1L, await listed.ConfigureAwait(true));
					}
				}
			}
		}
	}

	private async Task ExecuteAsync(string sql, string hub, string id, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", hub);
			_ = command.Parameters.AddWithValue("id", id);
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task WaitUntilBlockedAsync(Task call, int processId, CancellationToken cancellationToken)
	{
		DateTime deadline = DateTime.UtcNow.AddSeconds(WAIT_SECONDS);
		while (true)
		{
			Assert.False(call.IsCompleted, "The listing finished without waiting for the access table.");
			NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT cardinality(pg_blocking_pids(@pid)) > 0");
			await using (command.ConfigureAwait(false))
			{
				_ = command.Parameters.AddWithValue("pid", processId);
				if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true)
				{
					return;
				}
			}

			Assert.True(DateTime.UtcNow < deadline, "The listing never waited for the access table.");
			await Task.Delay(POLL_MILLISECONDS, cancellationToken).ConfigureAwait(false);
		}
	}
}

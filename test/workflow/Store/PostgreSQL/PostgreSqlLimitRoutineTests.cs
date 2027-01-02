// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Calls the step queue and limit routines with SQL, without the store, so that each routine that admits, releases or
/// configures is pinned on its own. Every test works in a task hub of its own.
/// </summary>
/// <param name="ownDatabase">The database of these tests, apart from the one the other classes share.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class PostgreSqlLimitRoutineTests(PostgreSqlOwnDatabase ownDatabase) : IClassFixture<PostgreSqlOwnDatabase>
{
	private readonly string _hub = $"limit-routines-{Guid.NewGuid():N}";

	private NpgsqlDataSource? _database;

	[Fact]
	public async Task AStepWithoutALimit_IsClaimedOnce_AndCompletingItRemovesIt()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await CreateInstanceAsync("instance").ConfigureAwait(true);
		await ExecuteAsync($"INSERT INTO workflow.step_messages (hub, instance_id, execution_id, payload) VALUES ('{_hub}', 'instance', 'execution', 'step')").ConfigureAwait(true);
		string claim = $"SELECT message_id || ' ' || lock_token FROM workflow.fn_claim_step('{_hub}', 'worker', INTERVAL '1 minute')";

		string claimed = Assert.Single(await ReadAsync(claim).ConfigureAwait(true));
		Assert.Empty(await ReadAsync(claim).ConfigureAwait(true));

		string[] ids = claimed.Split(' ');
		await ExecuteAsync($"CALL workflow.sp_complete_step('{_hub}', '{ids[0]}', '{ids[1]}', 'instance', 'response')").ConfigureAwait(true);

		Assert.Equal(["0"], await ReadAsync($"SELECT count(*)::TEXT FROM workflow.step_messages WHERE hub = '{_hub}'").ConfigureAwait(true));
	}

	private async Task UseDatabaseAsync()
		=> _database = await ownDatabase.GetDataSourceAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

	private Task ExecuteAsync(string sql)
		=> SqlStatements.ExecuteAsync(_database!, sql, TestContext.Current.CancellationToken);

	private Task<string[]> ReadAsync(string sql)
		=> SqlStatements.ReadStringsAsync(_database!, sql, TestContext.Current.CancellationToken);

	/// <summary>Calls a procedure and returns the value of its first output parameter.</summary>
	private Task<object?> CallAsync(string sql)
		=> SqlStatements.ReadValueAsync(_database!, sql, TestContext.Current.CancellationToken);

	private Task CreateInstanceAsync(string instanceId)
		=> ExecuteAsync($"""
			CALL workflow.sp_ensure_hub('{_hub}');
			CALL workflow.sp_create_workflow('{_hub}', '{instanceId}', 'execution', CURRENT_TIMESTAMP, 'Name', '1.0', 'start', NULL, NULL, NULL);
			""");

	/// <summary>
	/// Queues one admitted step for each name, as a checkpoint would, with the limit fields given as a column list and
	/// their values.
	/// </summary>
	private Task QueueAsync(string columns, string values, params string[] payloads)
		=> ExecuteAsync(string.Concat(payloads.Select(payload =>
			$"INSERT INTO workflow.step_messages (hub, instance_id, execution_id, payload, {columns}) VALUES ('{_hub}', 'instance', 'execution', '{payload}', {values});")));

	/// <summary>Gets the payload of every step that waits, in order.</summary>
	private Task<string[]> WaitingAsync()
		=> ReadAsync($"SELECT payload FROM workflow.step_messages WHERE hub = '{_hub}' AND visible_at = 'infinity' ORDER BY 1");

	private Task<string[]> HubFlagsAsync()
		=> ReadAsync($"SELECT format('rate %s caps %s fair %s', has_rate_limits, has_caps, is_fairness_enabled) FROM workflow.hubs WHERE name = '{_hub}'");
}

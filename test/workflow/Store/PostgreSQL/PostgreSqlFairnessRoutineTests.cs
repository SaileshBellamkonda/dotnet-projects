// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Calls the tag, claim and retag routines of weighted order with SQL, without the store. Every test works in a task hub
/// of its own, with weighted order on, the key a of weight one and the key b of weight two.
/// </summary>
/// <param name="ownDatabase">The database of these tests, apart from the one the other classes share.</param>
/// <remarks>
/// A tag is the clock of its queue, or the last tag of the key there when that is later, plus 1000000 divided by the
/// weight. A clock moves when a step is claimed.
/// </remarks>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PostgreSqlFairnessRoutineTests(PostgreSqlOwnDatabase ownDatabase) : IClassFixture<PostgreSqlOwnDatabase>
{
	private readonly string _hub = $"fairness-routines-{Guid.NewGuid():N}";

	private NpgsqlDataSource? _database;

	[Fact]
	public async Task TaggingQueuedSteps_PutsTheStepsOfAKeyAStrideApart()
	{
		await UseHubAsync().ConfigureAwait(true);

		await QueueAsync("a", "a-1", "a-2").ConfigureAwait(true);
		await QueueAsync("b", "b-1", "b-2").ConfigureAwait(true);

		Assert.Equal(["a-1 1000000", "a-2 2000000", "b-1 500000", "b-2 1000000"], await TagsAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task AClaim_TakesTheSmallestTag_AndMovesTheClockToIt()
	{
		await UseHubAsync().ConfigureAwait(true);
		await QueueAsync("a", "a-1", "a-2").ConfigureAwait(true);
		await QueueAsync("b", "b-1").ConfigureAwait(true);

		Assert.Equal(["b-1"], await ClaimAsync().ConfigureAwait(true));
		Assert.Equal(["500000"], await ClockAsync().ConfigureAwait(true));
		Assert.Equal(["a-1"], await ClaimAsync().ConfigureAwait(true));
		Assert.Equal(["1000000"], await ClockAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task AKeyThatArrivesLater_StartsOneStrideAfterTheClock()
	{
		await UseHubAsync().ConfigureAwait(true);
		await QueueAsync("a", "a-1", "a-2", "a-3").ConfigureAwait(true);
		_ = await ClaimAsync().ConfigureAwait(true);
		_ = await ClaimAsync().ConfigureAwait(true);

		await QueueAsync("b", "b-1").ConfigureAwait(true);

		Assert.Equal(["a-1 1000000", "a-2 2000000", "a-3 3000000", "b-1 2500000"], await TagsAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task ChangingAWeight_RetagsTheStepsNobodyHoldsFromTheClock()
	{
		await UseHubAsync().ConfigureAwait(true);
		await QueueAsync("a", "a-1", "a-2", "a-3").ConfigureAwait(true);
		_ = await ClaimAsync().ConfigureAwait(true);

		await ExecuteAsync($"CALL workflow.sp_set_fairness_key('{_hub}', 'a', 4, NULL)").ConfigureAwait(true);

		// The claimed step keeps its tag; the clock stands on it.
		Assert.Equal(["a-1 1000000", "a-2 1250000", "a-3 1500000"], await TagsAsync().ConfigureAwait(true));
	}

	private async Task UseHubAsync()
	{
		_database = await ownDatabase.GetDataSourceAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		await ExecuteAsync($"""
			CALL workflow.sp_ensure_hub('{_hub}');
			CALL workflow.sp_create_workflow('{_hub}', 'instance', 'execution', CURRENT_TIMESTAMP, 'Name', '1.0', 'start', NULL, NULL, NULL);
			CALL workflow.sp_set_fairness_settings('{_hub}', TRUE, 1, NULL);
			CALL workflow.sp_set_fairness_key('{_hub}', 'a', 1, NULL);
			CALL workflow.sp_set_fairness_key('{_hub}', 'b', 2, NULL);
			""").ConfigureAwait(false);
	}

	// Queues and tags as the end of a checkpoint does, in one transaction.
	private Task QueueAsync(string key, params string[] payloads)
	{
		string steps = string.Join(", ", payloads.Select(static payload => $"'{payload}'"));
		string keys = string.Join(", ", payloads.Select(_ => $"'{key}'"));
		return ExecuteAsync($"""
			DO $BODY$
			DECLARE
				v_ids UUID[];
			BEGIN
				CALL workflow.sp_queue_steps('{_hub}', 'instance', 'execution', ARRAY[{steps}], NULL, NULL, NULL, NULL, ARRAY[{keys}], v_ids);
				CALL workflow.sp_tag_steps('{_hub}', v_ids);
			END;
			$BODY$;
			""");
	}

	private Task<string[]> ClaimAsync()
		=> ReadAsync($"SELECT payload FROM workflow.fn_claim_step('{_hub}', 'worker', INTERVAL '1 minute')");

	// The clock of the ready steps of the Normal level.
	private Task<string[]> ClockAsync()
		=> ReadAsync($"SELECT served_tag::TEXT FROM workflow.fair_clocks WHERE hub = '{_hub}' AND priority = 2");

	private Task<string[]> TagsAsync()
		=> ReadAsync($"SELECT payload || ' ' || COALESCE(fair_tag::TEXT, 'none') FROM workflow.step_messages WHERE hub = '{_hub}' ORDER BY payload");

	private Task ExecuteAsync(string sql)
		=> SqlStatements.ExecuteAsync(_database!, sql, TestContext.Current.CancellationToken);

	private Task<string[]> ReadAsync(string sql)
		=> SqlStatements.ReadStringsAsync(_database!, sql, TestContext.Current.CancellationToken);
}

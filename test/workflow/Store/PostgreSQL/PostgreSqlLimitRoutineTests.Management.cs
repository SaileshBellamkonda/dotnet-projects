// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <content>
/// The routines that manage limits, fairness settings and fairness keys. Their expectations are those of the XML
/// documentation of <c>IWorkflowLimitStore</c>. Steps are inserted directly, and where a step could be admitted again
/// the limit that judges it allows none, so the tests say nothing about admission itself.
/// </content>
public sealed partial class PostgreSqlLimitRoutineTests
{
	[Fact]
	public async Task ALimit_IsAddedReplacedListedAndDeleted_AndOnlyIfAbsentKeepsIt()
	{
		await UseDatabaseAsync().ConfigureAwait(true);

		Assert.Equal(true, await CallAsync($"CALL workflow.sp_set_limit('{_hub}', 'b', 2, NULL, NULL, 1)").ConfigureAwait(true));
		Assert.Equal(true, await CallAsync($"CALL workflow.sp_set_limit('{_hub}', 'B', NULL, 5, INTERVAL '1 second', 3, TRUE)").ConfigureAwait(true));
		Assert.Equal(false, await CallAsync($"CALL workflow.sp_set_limit('{_hub}', 'b', 9, NULL, NULL, 1, TRUE)").ConfigureAwait(true));

		string list = $"SELECT format('%s|%s|%s|%s|%s', name, max_concurrent, rate_permits, rate_period, burst) FROM workflow.fn_list_limits('{_hub}')";
		Assert.Equal(["B||5|00:00:01|3", "b|2|||1"], await ReadAsync(list).ConfigureAwait(true));
		Assert.Equal(["rate t caps f fair f"], await HubFlagsAsync().ConfigureAwait(true));

		Assert.Equal(true, await CallAsync($"CALL workflow.sp_set_limit('{_hub}', 'B', 4, NULL, NULL, 1)").ConfigureAwait(true));
		Assert.Equal(["B|4|||1", "b|2|||1"], await ReadAsync(list).ConfigureAwait(true));
		Assert.Equal(["rate f caps f fair f"], await HubFlagsAsync().ConfigureAwait(true));

		Assert.Equal(true, await CallAsync($"CALL workflow.sp_delete_limit('{_hub}', 'B')").ConfigureAwait(true));
		Assert.Equal(false, await CallAsync($"CALL workflow.sp_delete_limit('{_hub}', 'B')").ConfigureAwait(true));
		Assert.Equal(["b|2|||1"], await ReadAsync(list).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("'', 1, NULL, NULL, 1")]
	[InlineData("'api', -1, NULL, NULL, 1")]
	[InlineData("'api', 1, 1, NULL, 1")]
	[InlineData("'api', 1, 0, INTERVAL '1 second', 1")]
	[InlineData("'api', 1, 1, INTERVAL '0', 1")]
	[InlineData("'api', 1, NULL, NULL, 0")]
	public async Task ALimitTheContractRefuses_IsNotStored(string arguments)
	{
		await UseDatabaseAsync().ConfigureAwait(true);

		PostgresException refused = await Assert.ThrowsAsync<PostgresException>(
			() => CallAsync($"CALL workflow.sp_set_limit('{_hub}', {arguments})")).ConfigureAwait(true);

		Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
	}

	/// <summary>A change applies to the steps no worker holds; a held one keeps its place.</summary>
	[Fact]
	public async Task AChangedLimit_ReturnsItsUnleasedStepsToWaiting_AndLeavesTheHeldAndTheOtherOnes()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await QueueAsync("limit_name", "'api'", "queued", "held").ConfigureAwait(true);
		await QueueAsync("limit_name", "'other'", "other").ConfigureAwait(true);
		await ExecuteAsync($"""
			UPDATE workflow.step_messages
			SET lock_token = public.uuid_generate_v4(), locked_until = CURRENT_TIMESTAMP + INTERVAL '1 hour', visible_at = CURRENT_TIMESTAMP + INTERVAL '1 hour'
			WHERE hub = '{_hub}' AND payload = 'held'
			""").ConfigureAwait(true);

		Assert.Equal(true, await CallAsync($"CALL workflow.sp_set_limit('{_hub}', 'api', 0, NULL, NULL, 1)").ConfigureAwait(true));
		Assert.Equal(["queued"], await WaitingAsync().ConfigureAwait(true));

		Assert.Equal(true, await CallAsync($"CALL workflow.sp_delete_limit('{_hub}', 'api')").ConfigureAwait(true));
		Assert.Equal(["queued"], await WaitingAsync().ConfigureAwait(true));
		Assert.Equal(["api|0"], await ReadAsync($"SELECT limit_name || '|' || count(*) FILTER (WHERE limit_key <> '') FROM workflow.limit_keys WHERE hub = '{_hub}' GROUP BY limit_name").ConfigureAwait(true));
	}

	/// <summary>
	/// A start time still ahead is given back to the rate it was taken from, and a start that was reached keeps its token.
	/// The rate's next time is then held to what the new rate allows from now.
	/// </summary>
	[Fact]
	public async Task AChangedRate_GivesBackTheStartsStillAhead_AndHoldsNoKeyBackLongerThanTheNewRate()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		_ = await CallAsync($"CALL workflow.sp_set_limit('{_hub}', 'api', 0, 1, INTERVAL '1 minute', 100)").ConfigureAwait(true);
		await QueueAsync("limit_name, limit_key, rate_start_at", "'api', 'k', CURRENT_TIMESTAMP + INTERVAL '30 seconds'", "ahead").ConfigureAwait(true);
		await QueueAsync("limit_name, limit_key, rate_start_at", "'api', 'k', CURRENT_TIMESTAMP - INTERVAL '1 second'", "reached").ConfigureAwait(true);
		await ExecuteAsync($"INSERT INTO workflow.limit_keys (hub, limit_name, limit_key, next_token_at, wake_at) VALUES ('{_hub}', 'api', 'k', CURRENT_TIMESTAMP + INTERVAL '10 minutes', CURRENT_TIMESTAMP)").ConfigureAwait(true);
		string key = $"SELECT format('%s %s', round(EXTRACT(EPOCH FROM next_token_at - CURRENT_TIMESTAMP) / 60), wake_at IS NULL) FROM workflow.limit_keys WHERE hub = '{_hub}'";

		_ = await CallAsync($"CALL workflow.sp_set_limit('{_hub}', 'api', 0, 1, INTERVAL '1 minute', 100)").ConfigureAwait(true);

		Assert.Equal(["9 t"], await ReadAsync(key).ConfigureAwait(true));
		Assert.Equal(["ahead|t", "reached|f"], await ReadAsync($"SELECT payload || '|' || (rate_start_at IS NULL)::TEXT::CHAR FROM workflow.step_messages WHERE hub = '{_hub}' ORDER BY 1").ConfigureAwait(true));

		_ = await CallAsync($"CALL workflow.sp_set_limit('{_hub}', 'api', 0, 1, INTERVAL '1 minute', 2)").ConfigureAwait(true);

		Assert.Equal(["2 t"], await ReadAsync(key).ConfigureAwait(true));
	}

	[Fact]
	public async Task FairnessSettings_AreStoredOnce_AndTurnOnCapsAndClocks()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		string settings = $"SELECT format('%s|%s|%s', is_enabled, default_weight, default_max_running) FROM workflow.fn_get_fairness_settings('{_hub}')";
		string clocks = $"SELECT priority::TEXT FROM workflow.fair_clocks WHERE hub = '{_hub}' ORDER BY priority";
		Assert.Empty(await ReadAsync(settings).ConfigureAwait(true));
		await QueueAsync("fairness_key", "'tenant'", "keyed").ConfigureAwait(true);
		await QueueAsync("fairness_key", "''", "keyless").ConfigureAwait(true);

		Assert.Equal(true, await CallAsync($"CALL workflow.sp_set_fairness_settings('{_hub}', TRUE, 3, 7)").ConfigureAwait(true));
		Assert.Equal(false, await CallAsync($"CALL workflow.sp_set_fairness_settings('{_hub}', FALSE, 1, NULL, TRUE)").ConfigureAwait(true));
		Assert.Equal(["t|3|7"], await ReadAsync(settings).ConfigureAwait(true));
		Assert.Equal(["rate f caps t fair t"], await HubFlagsAsync().ConfigureAwait(true));
		Assert.Equal(["1", "2", "3"], await ReadAsync(clocks).ConfigureAwait(true));
		Assert.Equal(["", "tenant"], await ReadAsync($"SELECT fairness_key FROM workflow.fairness_keys WHERE hub = '{_hub}' ORDER BY 1").ConfigureAwait(true));

		Assert.Equal(true, await CallAsync($"CALL workflow.sp_set_fairness_settings('{_hub}', FALSE, 1, NULL)").ConfigureAwait(true));
		Assert.Equal(["f|1|"], await ReadAsync(settings).ConfigureAwait(true));
		Assert.Equal(["rate f caps f fair f"], await HubFlagsAsync().ConfigureAwait(true));
		Assert.Equal(["1", "2", "3"], await ReadAsync(clocks).ConfigureAwait(true));
	}

	[Fact]
	public async Task AFairnessKey_IsConfiguredReplacedAndDeleted_AndOnlyIfAbsentKeepsIt()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		string key = $"SELECT format('%s|%s|%s', fairness_key, weight, max_running) FROM workflow.fn_get_fairness_key('{_hub}', 'a')";
		Assert.Empty(await ReadAsync(key).ConfigureAwait(true));

		Assert.Equal(true, await CallAsync($"CALL workflow.sp_set_fairness_key('{_hub}', 'a', 5, 2)").ConfigureAwait(true));
		Assert.Equal(false, await CallAsync($"CALL workflow.sp_set_fairness_key('{_hub}', 'a', 9, 9, TRUE)").ConfigureAwait(true));
		Assert.Equal(["a|5|2"], await ReadAsync(key).ConfigureAwait(true));
		Assert.Equal(["rate f caps t fair f"], await HubFlagsAsync().ConfigureAwait(true));

		Assert.Equal(true, await CallAsync($"CALL workflow.sp_set_fairness_key('{_hub}', 'a', NULL, NULL)").ConfigureAwait(true));
		Assert.Equal(["a||"], await ReadAsync(key).ConfigureAwait(true));
		Assert.Equal(["rate f caps f fair f"], await HubFlagsAsync().ConfigureAwait(true));

		Assert.Equal(true, await CallAsync($"CALL workflow.sp_delete_fairness_key('{_hub}', 'a')").ConfigureAwait(true));
		Assert.Equal(false, await CallAsync($"CALL workflow.sp_delete_fairness_key('{_hub}', 'a')").ConfigureAwait(true));
		Assert.Empty(await ReadAsync(key).ConfigureAwait(true));
	}

	[Fact]
	public async Task AChangedCap_ReturnsTheUnleasedStepsOfItsKeyToWaiting()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		_ = await CallAsync($"CALL workflow.sp_set_limit('{_hub}', 'closed', 0, NULL, NULL, 1)").ConfigureAwait(true);
		await QueueAsync("limit_name, fairness_key", "'closed', 'a'", "a-step").ConfigureAwait(true);
		await QueueAsync("limit_name, fairness_key", "'closed', 'b'", "b-step").ConfigureAwait(true);

		_ = await CallAsync($"CALL workflow.sp_set_fairness_key('{_hub}', 'a', NULL, 1)").ConfigureAwait(true);

		Assert.Equal(["a-step"], await WaitingAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task LimitUsage_CountsAdmittedAndWaitingStepsUnderEachNameAndKey_DefinedOrNot()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		_ = await CallAsync($"CALL workflow.sp_set_limit('{_hub}', 'api', 1, NULL, NULL, 1)").ConfigureAwait(true);
		await QueueAsync("limit_name", "'api'", "running").ConfigureAwait(true);
		await QueueAsync("limit_name, visible_at", "'api', 'infinity'", "waiting").ConfigureAwait(true);
		await QueueAsync("limit_name, limit_key, visible_at", "'missing', 'k', 'infinity'", "unknown").ConfigureAwait(true);
		await QueueAsync("fairness_key", "'a'", "unlimited").ConfigureAwait(true);

		string usage = $"SELECT format('%s|%s|%s|%s|%s|%s', name, limit_key, is_defined, running, waiting, oldest_waiting_at IS NOT NULL) FROM workflow.fn_get_limit_usage('{_hub}')";

		Assert.Equal(["api||t|1|1|t", "missing|k|f|0|1|t"], await ReadAsync(usage).ConfigureAwait(true));
		Assert.Equal(["missing"], await ReadAsync($"SELECT name FROM workflow.fn_get_limit_usage('{_hub}', 'missing')").ConfigureAwait(true));
	}

	[Fact]
	public async Task FairnessUsage_GivesEachKeyItsWeightAndCap_WithTheMostWaitingFirst()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		_ = await CallAsync($"CALL workflow.sp_set_fairness_settings('{_hub}', FALSE, 2, 4)").ConfigureAwait(true);
		_ = await CallAsync($"CALL workflow.sp_set_fairness_key('{_hub}', 'heavy', 8, 1)").ConfigureAwait(true);
		await QueueAsync("fairness_key", "''", "keyless").ConfigureAwait(true);
		await QueueAsync("fairness_key, visible_at", "'plain', 'infinity'", "plain-1", "plain-2").ConfigureAwait(true);
		await QueueAsync("fairness_key, visible_at", "'heavy', 'infinity'", "heavy").ConfigureAwait(true);

		string usage = $"SELECT format('%s|%s|%s|%s|%s', fairness_key, weight, max_running, running, waiting) FROM workflow.fn_get_fairness_usage('{_hub}')";

		Assert.Equal(["plain|2|4|0|2", "heavy|8|1|0|1", "|2||1|0"], await ReadAsync(usage).ConfigureAwait(true));
	}

	/// <summary>A key in use, a configured key and a key with a rate still ahead stay; the rest go after the idle time.</summary>
	[Fact]
	public async Task UnusedKeys_AreMarkedFirst_AndRemovedAfterTheIdleTime()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		_ = await CallAsync($"CALL workflow.sp_set_fairness_key('{_hub}', 'configured', 5, NULL)").ConfigureAwait(true);
		await ExecuteAsync($"""
			CALL workflow.sp_lock_admission_keys('{_hub}', ARRAY['used', 'unused'], ARRAY['used', 'unused', 'rated'], ARRAY['', '', '']);
			UPDATE workflow.limit_keys SET next_token_at = CURRENT_TIMESTAMP + INTERVAL '1 hour' WHERE hub = '{_hub}' AND limit_name = 'rated';
			""").ConfigureAwait(true);
		await QueueAsync("limit_name, fairness_key", "'used', 'used'", "step").ConfigureAwait(true);
		string keys = $"""
			SELECT fairness_key FROM workflow.fairness_keys WHERE hub = '{_hub}'
			UNION ALL
			SELECT 'limit ' || limit_name FROM workflow.limit_keys WHERE hub = '{_hub}'
			ORDER BY 1
			""";

		_ = await CallAsync("CALL workflow.sp_remove_unused_limit_keys(INTERVAL '0')").ConfigureAwait(true);
		Assert.Equal(["configured", "limit rated", "limit unused", "limit used", "unused", "used"], await ReadAsync(keys).ConfigureAwait(true));

		_ = await CallAsync("CALL workflow.sp_remove_unused_limit_keys()").ConfigureAwait(true);
		Assert.Equal(["configured", "limit rated", "limit unused", "limit used", "unused", "used"], await ReadAsync(keys).ConfigureAwait(true));

		_ = await CallAsync("CALL workflow.sp_remove_unused_limit_keys(INTERVAL '0')").ConfigureAwait(true);
		Assert.Equal(["configured", "limit rated", "limit used", "used"], await ReadAsync(keys).ConfigureAwait(true));
	}

	[Fact]
	public async Task DeletingAHub_RemovesItsLimitsKeysSettingsAndClocks_AndLeavesAnotherHubAlone()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		string other = $"{_hub}-other";
		foreach (string hub in (string[])[_hub, other])
		{
			_ = await CallAsync($"CALL workflow.sp_set_limit('{hub}', 'api', 1, NULL, NULL, 1)").ConfigureAwait(true);
			_ = await CallAsync($"CALL workflow.sp_set_fairness_settings('{hub}', TRUE, 1, 1)").ConfigureAwait(true);
			_ = await CallAsync($"CALL workflow.sp_set_fairness_key('{hub}', 'a', 2, NULL)").ConfigureAwait(true);
			await ExecuteAsync($"CALL workflow.sp_lock_admission_keys('{hub}', NULL, ARRAY['api'], ARRAY[''])").ConfigureAwait(true);
		}

		await ExecuteAsync($"CALL workflow.sp_delete_hub('{_hub}')").ConfigureAwait(true);

		string rows = """
			SELECT format('%s %s %s %s', (SELECT count(*) FROM workflow.limits WHERE hub = h), (SELECT count(*) FROM workflow.limit_keys WHERE hub = h),
				(SELECT count(*) FROM workflow.fairness_keys WHERE hub = h), (SELECT count(*) FROM workflow.fair_clocks WHERE hub = h))
			FROM (VALUES ('@hub')) AS v(h)
			""";
		Assert.Equal(["0 0 0 0"], await ReadAsync(rows.Replace("@hub", _hub, StringComparison.Ordinal)).ConfigureAwait(true));
		Assert.Equal(["1 1 1 3"], await ReadAsync(rows.Replace("@hub", other, StringComparison.Ordinal)).ConfigureAwait(true));
		Assert.Empty(await ReadAsync($"SELECT name FROM workflow.hubs WHERE name = '{_hub}'").ConfigureAwait(true));
	}

	/// <summary>The routines that change a hub's limits wait for a call that is queueing, releasing or admitting steps.</summary>
	[Fact]
	public async Task AChangeOfALimit_WaitsForACallThatQueuesSteps()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await ExecuteAsync($"CALL workflow.sp_ensure_hub('{_hub}')").ConfigureAwait(true);

		HeldCall held = await HoldAsync(STEP_LOCK_CALL).ConfigureAwait(true);
		await using (held.ConfigureAwait(true))
		{
			PostgresException blocked = await Assert.ThrowsAsync<PostgresException>(
				() => ExecuteAsync($"SET LOCAL lock_timeout = '200ms'; CALL workflow.sp_set_limit('{_hub}', 'api', 1, NULL, NULL, 1)")).ConfigureAwait(true);

			Assert.Equal(PostgresErrorCodes.LockNotAvailable, blocked.SqlState);
		}
	}
}

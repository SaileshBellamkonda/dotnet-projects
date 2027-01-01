// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <content>
/// The claim and abandon routines. The expectations are those of the XML documentation of <c>IWorkflowLimitStore</c>
/// and of the in-memory store: of ten turns eight start at High, one at Normal and one at Low, a claim refills the rates
/// that are due, and an abandoned step keeps its place. Time passing is stood in for by moving the stored wake time and
/// next start of a key into the past.
/// </content>
public sealed partial class PostgreSqlLimitRoutineTests
{
	[Theory]
	[InlineData("NULL", "high,normal,low")]
	[InlineData("0", "high,normal,low")]
	[InlineData("7", "high,normal,low")]
	[InlineData("8", "normal,high,low")]
	[InlineData("9", "low,high,normal")]
	[InlineData("17", "high,normal,low")]
	[InlineData("18", "normal,high,low")]
	[InlineData("19", "low,high,normal")]
	public async Task AClaim_StartsAtTheLevelOfItsTurn_AndFallsBackToTheOthers(string turn, string expected)
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await QueueStepsAsync(new("low", Priority: 3), new("normal"), new("high", Priority: 1)).ConfigureAwait(true);

		List<string> claimed = [];
		for (int index = 0; index < 3; index++)
		{
			claimed.Add(Assert.Single(await ClaimAsync(turn).ConfigureAwait(true)));
		}

		Assert.Equal(expected, string.Join(',', claimed));
		Assert.Empty(await ClaimAsync(turn).ConfigureAwait(true));
	}

	[Fact]
	public async Task AClaim_TakesTheStepOfItsLevelThatHasBeenVisibleLongest()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await QueueAsync("visible_at", "CURRENT_TIMESTAMP - INTERVAL '1 second'", "newer").ConfigureAwait(true);
		await QueueAsync("visible_at", "CURRENT_TIMESTAMP - INTERVAL '1 minute'", "older").ConfigureAwait(true);
		await QueueAsync("visible_at", "CURRENT_TIMESTAMP + INTERVAL '1 hour'", "delayed").ConfigureAwait(true);

		Assert.Equal(["older"], await ClaimAsync().ConfigureAwait(true));
		Assert.Equal(["newer"], await ClaimAsync().ConfigureAwait(true));
		Assert.Empty(await ClaimAsync().ConfigureAwait(true));
	}

	/// <summary>The step a claim admits is one it can take, although it became visible after the claim began.</summary>
	[Fact]
	public async Task AClaim_AdmitsTheStepsOfADueRate_AndTakesOneOfThemInTheSameCall()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetRateAsync(burst: 1).ConfigureAwait(true);
		await QueueStepsAsync(new("first", "api"), new("second", "api")).ConfigureAwait(true);
		Assert.Equal(["first"], await ClaimAsync().ConfigureAwait(true));

		Assert.Empty(await ClaimAsync().ConfigureAwait(true));
		Assert.Equal(["second"], await WaitingAsync().ConfigureAwait(true));

		await MakeRatesDueAsync().ConfigureAwait(true);
		Assert.Equal(["second"], await ClaimAsync().ConfigureAwait(true));
		Assert.Equal(["t"], await ReadAsync($"SELECT (wake_at IS NULL)::TEXT::CHAR FROM workflow.limit_keys WHERE hub = '{_hub}'").ConfigureAwait(true));
	}

	[Fact]
	public async Task AClaim_RefillsNoMoreThanTwentyKeys_TheLongestDueFirst()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetRateAsync(burst: 1).ConfigureAwait(true);
		await QueueStepsAsync([.. Enumerable.Range(1, 25).SelectMany(key => new[]
		{
			new Step($"first-{key:D2}", "api", $"{key:D2}"),
			new Step($"second-{key:D2}", "api", $"{key:D2}"),
		})]).ConfigureAwait(true);
		await ExecuteAsync($"DELETE FROM workflow.step_messages WHERE hub = '{_hub}' AND payload LIKE 'first-%'").ConfigureAwait(true);
		await ExecuteAsync($"UPDATE workflow.limit_keys SET next_token_at = CURRENT_TIMESTAMP, wake_at = CURRENT_TIMESTAMP - limit_key::INTEGER * INTERVAL '1 second' WHERE hub = '{_hub}'").ConfigureAwait(true);

		Assert.Single(await ClaimAsync().ConfigureAwait(true));

		Assert.Equal(["second-01", "second-02", "second-03", "second-04", "second-05"], await WaitingAsync().ConfigureAwait(true));
	}

	/// <summary>A refill that makes more steps claimable than the claim takes wakes the other step workers.</summary>
	[Theory]
	[InlineData(1, false)]
	[InlineData(3, true)]
	public async Task AClaimThatAdmitsMoreThanItTakes_SignalsTheStepWorkers(int waiting, bool isSignaled)
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetRateAsync(burst: 3).ConfigureAwait(true);
		await QueueDueUnderRateAsync([.. Enumerable.Range(1, waiting).Select(index => $"step-{index}")]).ConfigureAwait(true);

		string[] signals = await StepSignalsOfAsync($"SELECT * FROM workflow.fn_claim_step('{_hub}', 'worker', INTERVAL '1 minute')").ConfigureAwait(true);

		Assert.Equal(isSignaled ? [""] : [], signals);
	}

	[Fact]
	public async Task AClaim_WaitsForNoLock_AndLeavesAKeyThatIsHeldForLater()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetRateAsync(burst: 1).ConfigureAwait(true);
		await QueueDueUnderRateAsync("rated").ConfigureAwait(true);
		await QueueStepsAsync(new Step("plain")).ConfigureAwait(true);
		string claim = $"SET LOCAL lock_timeout = '200ms'; SELECT payload FROM workflow.fn_claim_step('{_hub}', 'worker', INTERVAL '1 minute')";

		await WhileHeldAsync(
			$"SELECT 1 FROM workflow.hubs WHERE name = '{_hub}' FOR UPDATE; SELECT 1 FROM workflow.limit_keys WHERE hub = '{_hub}' FOR UPDATE",
			async () =>
			{
				Assert.Equal(["plain"], await ReadAsync(claim).ConfigureAwait(false));
				Assert.Empty(await ReadAsync(claim).ConfigureAwait(false));
			}).ConfigureAwait(true);

		Assert.Equal(["rated"], await ClaimAsync().ConfigureAwait(true));
	}

	/// <summary>
	/// Without a rate a claim reads the hub row and seeks each level. The plan checked is the generic one with statistics
	/// that know of one level only, where the planner takes a level to be no more selective than the whole hub.
	/// </summary>
	[Fact]
	public async Task AClaim_InAHubWithoutARate_SeeksEachLevelInThePriorityIndex_AndSortsNothing()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await ExecuteAsync($"INSERT INTO workflow.step_messages (hub, instance_id, execution_id, payload) SELECT '{_hub}', 'instance', 'execution', g::TEXT FROM generate_series(1, 5000) AS g").ConfigureAwait(true);
		await ExecuteAsync("ANALYZE workflow.step_messages").ConfigureAwait(true);

		string plans = await RoutinePlans.ExplainAsync(
			_database!,
			"SET LOCAL plan_cache_mode = force_generic_plan; SELECT * FROM workflow.fn_claim_step(@hub, 'probe', INTERVAL '1 minute', p_turn => 9)",
			_hub,
			logAnalyze: true,
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.DoesNotContain("Sort", plans, StringComparison.Ordinal);
		Assert.DoesNotContain("limit_keys", plans, StringComparison.Ordinal);
		Assert.DoesNotContain("Rows Removed by Filter", plans, StringComparison.Ordinal);
		Assert.Equal(
			["idx_step_messages_priority", "idx_step_messages_priority", "idx_step_messages_priority", "pk_step_messages"],
			RoutinePlans.ReadScans(plans).Where(scan => scan.Table == "step_messages").Select(scan => scan.Index));
	}

	/// <summary>An abandon needs no key, so it does not wait for one, and the place of its step stays taken.</summary>
	[Theory]
	[InlineData("NULL", true)]
	[InlineData("INTERVAL '1 hour'", false)]
	public async Task AnAbandonedStep_KeepsItsPlace_WithoutAKeyLock(string delay, bool isClaimableAtOnce)
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetLimitAsync("api", "1").ConfigureAwait(true);
		await QueueStepsAsync(new("first", "api"), new("second", "api")).ConfigureAwait(true);
		await ExecuteAsync($"UPDATE workflow.step_messages SET fair_ready = TRUE WHERE hub = '{_hub}' AND payload = 'first'").ConfigureAwait(true);
		string[] claimed = Assert.Single(await ReadAsync(
			$"SELECT message_id || ' ' || lock_token FROM workflow.fn_claim_step('{_hub}', 'worker', INTERVAL '1 minute')").ConfigureAwait(true)).Split(' ');
		string isReady = $"SELECT fair_ready::TEXT FROM workflow.step_messages WHERE hub = '{_hub}' AND payload = 'first'";
		Assert.Equal(["false"], await ReadAsync(isReady).ConfigureAwait(true));
		await ExecuteAsync($"UPDATE workflow.step_messages SET fair_ready = TRUE WHERE hub = '{_hub}' AND payload = 'first'").ConfigureAwait(true);

		await WhileHeldAsync(
			$"SELECT 1 FROM workflow.hubs WHERE name = '{_hub}' FOR UPDATE; SELECT 1 FROM workflow.limit_keys WHERE hub = '{_hub}' FOR UPDATE",
			() => ExecuteAsync($"SET LOCAL lock_timeout = '200ms'; CALL workflow.sp_abandon_step('{_hub}', '{claimed[0]}', '{claimed[1]}', {delay})")).ConfigureAwait(true);

		Assert.Equal(["false"], await ReadAsync(isReady).ConfigureAwait(true));
		Assert.Equal(0, await AdmitBackstopAsync().ConfigureAwait(true));
		Assert.Equal(["second"], await WaitingAsync().ConfigureAwait(true));
		Assert.Equal(isClaimableAtOnce ? ["first"] : [], await ClaimAsync().ConfigureAwait(true));
	}

	/// <summary>Claims one step and gets its payload; nothing when there is none to claim.</summary>
	private Task<string[]> ClaimAsync(string turn = "NULL")
		=> ReadAsync($"SELECT payload FROM workflow.fn_claim_step('{_hub}', 'worker', INTERVAL '1 minute', p_turn => {turn})");

	/// <summary>Gives the limit <c>api</c> a rate of one start a minute, so that no start comes due by itself.</summary>
	private Task<object?> SetRateAsync(int burst)
		=> CallAsync($"CALL workflow.sp_set_limit('{_hub}', 'api', NULL, 1, INTERVAL '1 minute', {burst.ToString(CultureInfo.InvariantCulture)})");

	/// <summary>Queues waiting steps under the limit <c>api</c> with its rate due, without admitting them.</summary>
	private async Task QueueDueUnderRateAsync(params string[] payloads)
	{
		await QueueAsync("limit_name, visible_at", "'api', 'infinity'", payloads).ConfigureAwait(false);
		await ExecuteAsync($"INSERT INTO workflow.limit_keys (hub, limit_name) VALUES ('{_hub}', 'api')").ConfigureAwait(false);
		await MakeRatesDueAsync().ConfigureAwait(false);
	}

	private Task MakeRatesDueAsync()
		=> ExecuteAsync($"UPDATE workflow.limit_keys SET next_token_at = CURRENT_TIMESTAMP, wake_at = CURRENT_TIMESTAMP - INTERVAL '1 second' WHERE hub = '{_hub}'");
}

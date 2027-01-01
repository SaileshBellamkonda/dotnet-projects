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

	// The level clock moves when a step is served. The test writes it, so that only the tag rule is under test.
	[Fact]
	public async Task TaggingAStep_BehindTheStoredClock_StartsOneStrideAfterIt()
	{
		await UseHubAsync().ConfigureAwait(true);
		await SetClockAsync(2_000_000).ConfigureAwait(true);

		await QueueAsync("b", "b-1", "b-2").ConfigureAwait(true);

		Assert.Equal(["b-1 2500000", "b-2 3000000"], await TagsAsync().ConfigureAwait(true));
	}

	// A running step is queued no more, so the next step of its key does not line up behind it.
	[Fact]
	public async Task TaggingAStep_LeavesTheRunningStepsOfItsKeyOutOfTheChain()
	{
		await UseHubAsync().ConfigureAwait(true);
		await QueueAsync("a", "a-1").ConfigureAwait(true);
		Assert.Equal(["a-1"], await ClaimAsync().ConfigureAwait(true));
		await SetClockAsync(0).ConfigureAwait(true);

		await QueueAsync("a", "a-2").ConfigureAwait(true);

		Assert.Equal(["a-1 1000000", "a-2 1000000"], await TagsAsync().ConfigureAwait(true));
	}

	// The queue of a limit has a clock of its own, and an admitted step has left that queue.
	[Fact]
	public async Task TaggingAStep_UnderALimit_FollowsTheClockOfTheLimitAndItsWaitingSteps()
	{
		await UseHubAsync().ConfigureAwait(true);
		await ExecuteAsync($"CALL workflow.sp_set_limit('{_hub}', 'api', 1, NULL, NULL, NULL)").ConfigureAwait(true);
		await QueueUnderAsync("api", "a", "a-1").ConfigureAwait(true);
		await SetLimitClockAsync("api", 0).ConfigureAwait(true);

		await QueueUnderAsync("api", "a", "a-2").ConfigureAwait(true);
		await QueueUnderAsync("api", "a", "a-3").ConfigureAwait(true);
		await SetLimitClockAsync("api", 5_000_000).ConfigureAwait(true);
		await QueueUnderAsync("api", "b", "b-1").ConfigureAwait(true);

		Assert.Equal(["a-1 1000000", "a-2 1000000", "a-3 2000000", "b-1 5500000"], await TagsAsync().ConfigureAwait(true));
	}

	// One call queues all three, so only the tags can put b ahead of the steps that arrived before it.
	[Fact]
	public async Task QueueingUnderALimit_TagsBeforeItAdmits()
	{
		await UseHubAsync().ConfigureAwait(true);

		await ExecuteAsync($"""
			CALL workflow.sp_set_limit('{_hub}', 'api', 1, NULL, NULL, NULL);
			CALL workflow.sp_queue_steps('{_hub}', 'instance', 'execution', ARRAY['a-1', 'a-2', 'b-1'], NULL, ARRAY['api', 'api', 'api'], NULL, NULL, ARRAY['a', 'a', 'b'], NULL);
			""").ConfigureAwait(true);

		Assert.Equal(
			["b-1"],
			await ReadAsync($"SELECT payload FROM workflow.step_messages WHERE hub = '{_hub}' AND visible_at < 'infinity'").ConfigureAwait(true));
	}

	[Fact]
	public async Task SwitchingWeightedOrderOn_TagsTheBacklog_AndSwitchingItOffTakesTheTagsAway()
	{
		await UseHubAsync().ConfigureAwait(true);
		await ExecuteAsync($"CALL workflow.sp_set_fairness_settings('{_hub}', FALSE, 1, NULL)").ConfigureAwait(true);
		await QueueAsync("a", "a-1", "a-2").ConfigureAwait(true);
		await QueueAsync("b", "b-1").ConfigureAwait(true);
		await QueueUnderAsync("undefined", "b", "b-2").ConfigureAwait(true);
		Assert.Equal(["a-1 none", "a-2 none", "b-1 none", "b-2 none"], await TagsAsync().ConfigureAwait(true));

		await ExecuteAsync($"CALL workflow.sp_set_fairness_settings('{_hub}', TRUE, 1, NULL)").ConfigureAwait(true);

		Assert.Equal(["a-1 1000000", "a-2 2000000", "b-1 500000", "b-2 500000"], await TagsAsync().ConfigureAwait(true));

		await ExecuteAsync($"CALL workflow.sp_set_fairness_settings('{_hub}', FALSE, 1, NULL)").ConfigureAwait(true);

		Assert.Equal(["a-1 none", "a-2 none", "b-1 none", "b-2 none"], await TagsAsync().ConfigureAwait(true));
	}

	// A name nobody defined keeps its steps waiting, so the change has to reach waiting steps and queued ones alike.
	[Fact]
	public async Task ChangingAWeight_RetagsTheWaitingAndTheQueuedStepsOfThatKeyOnly()
	{
		await UseHubAsync().ConfigureAwait(true);
		await QueueUnderAsync("undefined", "a", "a-1", "a-2").ConfigureAwait(true);
		await QueueAsync("a", "a-3").ConfigureAwait(true);
		await QueueUnderAsync("undefined", "b", "b-1").ConfigureAwait(true);

		await ExecuteAsync($"CALL workflow.sp_set_fairness_key('{_hub}', 'a', 4, NULL)").ConfigureAwait(true);

		Assert.Equal(["a-1 250000", "a-2 500000", "a-3 250000", "b-1 500000"], await TagsAsync().ConfigureAwait(true));
	}

	// Both steps were delayed, so neither is ready. The clock moved on while they waited.
	[Fact]
	public async Task AClaim_MovesDueStepsIntoTheReadySet_OneStrideApartBehindTheClock()
	{
		await UseHubAsync().ConfigureAwait(true);
		await ExecuteAsync($"""
			CALL workflow.sp_queue_steps('{_hub}', 'instance', 'execution', ARRAY['a-1', 'a-2'], ARRAY[CURRENT_TIMESTAMP + INTERVAL '1 hour', CURRENT_TIMESTAMP + INTERVAL '1 hour'], NULL, NULL, NULL, ARRAY['a', 'a'], NULL);
			UPDATE workflow.step_messages SET available_at = CURRENT_TIMESTAMP, visible_at = CURRENT_TIMESTAMP WHERE hub = '{_hub}';
			""").ConfigureAwait(true);
		await SetClockAsync(5_000_000).ConfigureAwait(true);

		Assert.Equal(["a-1"], await ClaimAsync().ConfigureAwait(true));

		Assert.Equal(["a-1 6000000", "a-2 7000000"], await TagsAsync().ConfigureAwait(true));
		Assert.Equal(["6000000"], await ClockAsync().ConfigureAwait(true));
		Assert.Equal(["a-2"], await ReadyAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task AClaim_OfAGivenUpStep_KeepsItsTag_AndNeverMovesTheClockBack()
	{
		await UseHubAsync().ConfigureAwait(true);
		await QueueAsync("b", "b-1").ConfigureAwait(true);
		Assert.Equal(["b-1"], await ClaimAsync().ConfigureAwait(true));
		await SetClockAsync(3_000_000).ConfigureAwait(true);
		await AbandonAsync().ConfigureAwait(true);

		Assert.Equal(["b-1"], await ClaimAsync().ConfigureAwait(true));

		Assert.Equal(["b-1 500000"], await TagsAsync().ConfigureAwait(true));
		Assert.Equal(["3000000"], await ClockAsync().ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "The statement is a literal with the generated hub name.")]
	public async Task AClaim_PassesOverAHeldClockRow()
	{
		await UseHubAsync().ConfigureAwait(true);
		await QueueAsync("a", "a-1").ConfigureAwait(true);
		NpgsqlConnection holder = await _database!.OpenConnectionAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		await using (holder.ConfigureAwait(true))
		{
			NpgsqlTransaction transaction = await holder.BeginTransactionAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
			await using (transaction.ConfigureAwait(true))
			{
				NpgsqlCommand command = new($"SELECT served_tag FROM workflow.fair_clocks WHERE hub = '{_hub}' FOR UPDATE", holder, transaction);
				await using (command.ConfigureAwait(true))
				{
					_ = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
				}

				Assert.Equal(["a-1"], await ClaimAsync().ConfigureAwait(true));
			}
		}

		Assert.Equal(["0"], await ClockAsync().ConfigureAwait(true));
	}

	// A step that was running when weighted order went on has no tag until the backstop gives it one.
	[Fact]
	public async Task TheBackstop_TagsAStepThatWasRunningWhenWeightedOrderWentOn()
	{
		await UseHubAsync().ConfigureAwait(true);
		await ExecuteAsync($"CALL workflow.sp_set_fairness_settings('{_hub}', FALSE, 1, NULL)").ConfigureAwait(true);
		await QueueAsync("a", "a-1").ConfigureAwait(true);
		Assert.Equal(["a-1"], await ClaimAsync().ConfigureAwait(true));
		await ExecuteAsync($"CALL workflow.sp_set_fairness_settings('{_hub}', TRUE, 1, NULL)").ConfigureAwait(true);
		Assert.Equal(["a-1 none"], await TagsAsync().ConfigureAwait(true));

		await ExecuteAsync($"CALL workflow.sp_admit_waiting_steps('{_hub}', NULL)").ConfigureAwait(true);

		Assert.Equal(["a-1 1000000"], await TagsAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task AClaim_TakesAStepWithoutATag_WhenNoStepOfItsLevelIsReady()
	{
		await UseHubAsync().ConfigureAwait(true);
		await ExecuteAsync($"CALL workflow.sp_set_fairness_settings('{_hub}', FALSE, 1, NULL)").ConfigureAwait(true);
		await QueueAsync("a", "a-1").ConfigureAwait(true);
		Assert.Equal(["a-1"], await ClaimAsync().ConfigureAwait(true));
		await ExecuteAsync($"CALL workflow.sp_set_fairness_settings('{_hub}', TRUE, 1, NULL)").ConfigureAwait(true);
		await AbandonAsync().ConfigureAwait(true);

		Assert.Equal(["a-1"], await ClaimAsync().ConfigureAwait(true));
	}

	// b queued first and has the smaller tag, but it fell behind the clock of the limit and competes one stride after it.
	[Fact]
	public async Task AFreedPlace_GoesToTheSmallestCompetingTag_AndMovesTheClockOfTheLimit()
	{
		await UseHubAsync().ConfigureAwait(true);
		await ExecuteAsync($"CALL workflow.sp_set_limit('{_hub}', 'api', 1, NULL, NULL, NULL)").ConfigureAwait(true);
		await QueueUnderAsync("api", "a", "a-0").ConfigureAwait(true);
		await QueueUnderAsync("api", "b", "b-1").ConfigureAwait(true);
		await QueueUnderAsync("api", "a", "a-1").ConfigureAwait(true);
		await SetLimitClockAsync("api", 1_800_000).ConfigureAwait(true);

		await ExecuteAsync($"""
			DELETE FROM workflow.step_messages WHERE hub = '{_hub}' AND payload = 'a-0';
			CALL workflow.sp_admit_waiting_steps('{_hub}', NULL);
			""").ConfigureAwait(true);

		Assert.Equal(["a-1"], await ReadyAsync().ConfigureAwait(true));
		Assert.Equal(
			["2000000"],
			await ReadAsync($"SELECT served_normal::TEXT FROM workflow.limit_keys WHERE hub = '{_hub}' AND limit_name = 'api'").ConfigureAwait(true));
	}

	// a-1 and a-2 fell behind the clock of the limit. Only a-1 was compared, and it stores the tag it lost with.
	[Fact]
	public async Task AStepBehindTheLimitClock_ThatIsPassedOver_KeepsTheTagItCompetedWith_UntilItIsTaggedAnew()
	{
		await UseHubAsync().ConfigureAwait(true);
		await ExecuteAsync($"""
			CALL workflow.sp_set_limit('{_hub}', 'api', 1, NULL, NULL, NULL);
			CALL workflow.sp_set_fairness_key('{_hub}', 'a', 1, 2);
			""").ConfigureAwait(true);
		await QueueUnderAsync("api", "a", "a-0").ConfigureAwait(true);
		await QueueUnderAsync("api", "b", "b-1", "b-2").ConfigureAwait(true);
		await QueueUnderAsync("api", "a", "a-1", "a-2").ConfigureAwait(true);
		await SetLimitClockAsync("api", 10_000_000).ConfigureAwait(true);

		await ExecuteAsync($"""
			DELETE FROM workflow.step_messages WHERE hub = '{_hub}' AND payload = 'a-0';
			CALL workflow.sp_admit_waiting_steps('{_hub}', NULL);
			""").ConfigureAwait(true);

		Assert.Equal(["b-1"], await ReadyAsync().ConfigureAwait(true));
		Assert.Equal(["a-1 11000000"], await AdmissionTagsAsync().ConfigureAwait(true));

		await ExecuteAsync($"CALL workflow.sp_set_fairness_settings('{_hub}', FALSE, 1, NULL)").ConfigureAwait(true);

		Assert.Empty(await AdmissionTagsAsync().ConfigureAwait(true));
	}

	// The limit was never used, so its tags start far behind the clock of the ready steps.
	[Fact]
	public async Task AnAdmittedStep_EntersTheReadySet_OneStrideAfterTheClockOfItsLevel()
	{
		await UseHubAsync().ConfigureAwait(true);
		await ExecuteAsync($"CALL workflow.sp_set_limit('{_hub}', 'api', 2, NULL, NULL, NULL)").ConfigureAwait(true);
		await SetClockAsync(5_000_000).ConfigureAwait(true);

		await QueueUnderAsync("api", "a", "a-1", "a-2").ConfigureAwait(true);

		Assert.Equal(["a-1 6000000", "a-2 7000000"], await TagsAsync().ConfigureAwait(true));
		Assert.Equal(["a-1", "a-2"], await ReadyAsync().ConfigureAwait(true));
	}

	// The expired lease puts the step into the ready set while b-1 is claimed; the late renewal has to take it out again.
	[Fact]
	public async Task AClaim_LeavesAStepWhoseExpiredLeaseWasRenewed()
	{
		await UseHubAsync().ConfigureAwait(true);
		await QueueAsync("a", "a-1").ConfigureAwait(true);
		Assert.Equal(["a-1"], await ReadAsync($"SELECT payload FROM workflow.fn_claim_step('{_hub}', 'worker', INTERVAL '50 milliseconds')").ConfigureAwait(true));
		await SetClockAsync(0).ConfigureAwait(true);
		await QueueAsync("b", "b-1").ConfigureAwait(true);
		await ExecuteAsync("SELECT pg_sleep(0.1)").ConfigureAwait(true);
		Assert.Equal(["b-1"], await ClaimAsync().ConfigureAwait(true));

		await ExecuteAsync($"""
			DO $BODY$
			DECLARE
				v_step RECORD;
				v_until TIMESTAMPTZ;
			BEGIN
				SELECT s.message_id, s.lock_token INTO v_step FROM workflow.step_messages AS s WHERE s.hub = '{_hub}' AND s.payload = 'a-1';
				CALL workflow.sp_renew_step_lock('{_hub}', v_step.message_id, v_step.lock_token, INTERVAL '1 minute', v_until);
			END;
			$BODY$;
			""").ConfigureAwait(true);

		Assert.Empty(await ClaimAsync().ConfigureAwait(true));
	}

	// b-1 waits first and has the smaller tag. Only the unlimited step of a is queued when the rate has a token again.
	[Fact]
	public async Task AToken_GoesToTheSmallestTagOfTheQueue_WhenAnotherStepOfOneKeyIsQueued()
	{
		await UseHubAsync().ConfigureAwait(true);
		await ExecuteAsync($"""
			CALL workflow.sp_set_fairness_key('{_hub}', 'c', 1, 5);
			CALL workflow.sp_set_limit('{_hub}', 'rated', NULL, 1, INTERVAL '1 hour', 1);
			INSERT INTO workflow.limit_keys (hub, limit_name, limit_key, next_token_at)
			VALUES ('{_hub}', 'rated', '', CURRENT_TIMESTAMP + INTERVAL '2 hours');
			""").ConfigureAwait(true);
		await QueueUnderAsync("rated", "b", "b-1").ConfigureAwait(true);
		await QueueUnderAsync("rated", "a", "a-1").ConfigureAwait(true);
		await ExecuteAsync($"UPDATE workflow.limit_keys SET next_token_at = CURRENT_TIMESTAMP, wake_at = CURRENT_TIMESTAMP WHERE hub = '{_hub}'").ConfigureAwait(true);

		await QueueAsync("a", "a-x").ConfigureAwait(true);

		Assert.Equal(
			["b-1"],
			await ReadAsync($"SELECT payload FROM workflow.step_messages WHERE hub = '{_hub}' AND limit_name = 'rated' AND visible_at < 'infinity'").ConfigureAwait(true));
	}

	// a-later is not due for a day, so it competes for nothing and leaves the one stored tag of its lane to a-1.
	[Fact]
	public async Task AStepThatIsNotDue_LeavesTheStoredTagOfItsLaneToADueOne()
	{
		await UseHubAsync().ConfigureAwait(true);
		await ExecuteAsync($"""
			CALL workflow.sp_set_fairness_key('{_hub}', 'a', 1, 5);
			CALL workflow.sp_set_limit('{_hub}', 'rated', NULL, 1, INTERVAL '1 hour', 1);
			INSERT INTO workflow.limit_keys (hub, limit_name, limit_key, next_token_at)
			VALUES ('{_hub}', 'rated', '', CURRENT_TIMESTAMP + INTERVAL '2 hours');
			CALL workflow.sp_queue_steps('{_hub}', 'instance', 'execution', ARRAY['a-later'], ARRAY[CURRENT_TIMESTAMP + INTERVAL '1 day'], ARRAY['rated'], NULL, ARRAY[1]::SMALLINT[], ARRAY['a'], NULL);
			""").ConfigureAwait(true);
		await QueueUnderAsync("rated", "b", "b-1").ConfigureAwait(true);
		await QueueUnderAsync("rated", "a", "a-1").ConfigureAwait(true);

		await ExecuteAsync($"""
			UPDATE workflow.limit_keys SET served_high = 10000000, served_normal = 10000000, next_token_at = CURRENT_TIMESTAMP WHERE hub = '{_hub}';
			CALL workflow.sp_admit_waiting_steps('{_hub}', NULL);
			""").ConfigureAwait(true);

		Assert.Equal(["b-1"], await ReadyAsync().ConfigureAwait(true));
		Assert.Equal(["a-1 11000000"], await AdmissionTagsAsync().ConfigureAwait(true));
	}

	// The largest tag stands for no place yet. a-1 arrives later and does not line up behind it.
	[Fact]
	public async Task AStepThatIsNotDue_HasNoPlace_AndNothingLinesUpBehindIt()
	{
		await UseHubAsync().ConfigureAwait(true);

		await QueueDelayedAsync("a", "a-later").ConfigureAwait(true);
		await QueueAsync("a", "a-1").ConfigureAwait(true);

		Assert.Equal(["a-1 1000000", "a-later 9223372036854775807"], await TagsAsync().ConfigureAwait(true));
	}

	// While a change holds the step lock, a claim moves no due step into the ready set and takes one as it stands.
	[Fact]
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "The statement is a literal with the generated hub name.")]
	public async Task AClaim_OfADueStepWithoutAPlace_LeavesTheClock_AndTheStepGetsOneLater()
	{
		await UseHubAsync().ConfigureAwait(true);
		await QueueDelayedAsync("a", "a-1").ConfigureAwait(true);
		await ExecuteAsync($"UPDATE workflow.step_messages SET available_at = CURRENT_TIMESTAMP, visible_at = CURRENT_TIMESTAMP WHERE hub = '{_hub}'").ConfigureAwait(true);
		NpgsqlConnection holder = await _database!.OpenConnectionAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		await using (holder.ConfigureAwait(true))
		{
			NpgsqlTransaction transaction = await holder.BeginTransactionAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
			await using (transaction.ConfigureAwait(true))
			{
				NpgsqlCommand command = new($"SELECT pg_advisory_xact_lock(2003200115, (hashtextextended('{_hub}', 0) % 2147483647)::INTEGER)", holder, transaction);
				await using (command.ConfigureAwait(true))
				{
					_ = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
				}

				Assert.Equal(["a-1"], await ClaimAsync().ConfigureAwait(true));
			}
		}

		Assert.Equal(["0"], await ClockAsync().ConfigureAwait(true));
		await AbandonAsync().ConfigureAwait(true);
		Assert.Equal(["a-1"], await ClaimAsync().ConfigureAwait(true));
		Assert.Equal(["a-1 1000000"], await TagsAsync().ConfigureAwait(true));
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

	private Task QueueAsync(string key, params string[] payloads) => QueueUnderAsync(null, key, payloads);

	// Queues and tags as the end of a checkpoint does, in one transaction.
	private Task QueueUnderAsync(string? limit, string key, params string[] payloads)
	{
		string steps = string.Join(", ", payloads.Select(static payload => $"'{payload}'"));
		string keys = string.Join(", ", payloads.Select(_ => $"'{key}'"));
		string limits = limit is null ? "NULL" : $"ARRAY[{string.Join(", ", payloads.Select(_ => $"'{limit}'"))}]";
		return ExecuteAsync($"""
			DO $BODY$
			DECLARE
				v_ids UUID[];
			BEGIN
				CALL workflow.sp_queue_steps('{_hub}', 'instance', 'execution', ARRAY[{steps}], NULL, {limits}, NULL, NULL, ARRAY[{keys}], v_ids);
				CALL workflow.sp_tag_steps('{_hub}', v_ids);
			END;
			$BODY$;
			""");
	}

	// Due in an hour.
	private Task QueueDelayedAsync(string key, string payload)
		=> ExecuteAsync($"CALL workflow.sp_queue_steps('{_hub}', 'instance', 'execution', ARRAY['{payload}'], ARRAY[CURRENT_TIMESTAMP + INTERVAL '1 hour'], NULL, NULL, NULL, ARRAY['{key}'], NULL)");

	private Task<string[]> ClaimAsync()
		=> ReadAsync($"SELECT payload FROM workflow.fn_claim_step('{_hub}', 'worker', INTERVAL '1 minute')");

	private Task<string[]> ReadyAsync()
		=> ReadAsync($"SELECT payload FROM workflow.step_messages WHERE hub = '{_hub}' AND fair_ready ORDER BY payload");

	// Gives up every claimed step of the hub for another claim at once.
	private Task AbandonAsync()
		=> ExecuteAsync($"""
			DO $BODY$
			DECLARE
				v_step RECORD;
				v_changes TEXT[];
			BEGIN
				FOR v_step IN SELECT s.message_id, s.lock_token FROM workflow.step_messages AS s WHERE s.hub = '{_hub}' AND s.lock_token IS NOT NULL LOOP
					CALL workflow.sp_abandon_step('{_hub}', v_step.message_id, v_step.lock_token, NULL, v_changes);
				END LOOP;
			END;
			$BODY$;
			""");

	// The clock of the ready steps of the Normal level.
	private Task<string[]> ClockAsync()
		=> ReadAsync($"SELECT served_tag::TEXT FROM workflow.fair_clocks WHERE hub = '{_hub}' AND priority = 2");

	private Task SetClockAsync(long tag)
		=> ExecuteAsync($"UPDATE workflow.fair_clocks SET served_tag = {tag} WHERE hub = '{_hub}' AND priority = 2");

	private Task SetLimitClockAsync(string limit, long tag)
		=> ExecuteAsync($"UPDATE workflow.limit_keys SET served_normal = {tag} WHERE hub = '{_hub}' AND limit_name = '{limit}'");

	private Task<string[]> TagsAsync()
		=> ReadAsync($"SELECT payload || ' ' || COALESCE(fair_tag::TEXT, 'none') FROM workflow.step_messages WHERE hub = '{_hub}' ORDER BY payload");

	private Task<string[]> AdmissionTagsAsync()
		=> ReadAsync($"SELECT payload || ' ' || fair_admission_tag::TEXT FROM workflow.step_messages WHERE hub = '{_hub}' AND fair_admission_tag IS NOT NULL ORDER BY payload");

	private Task ExecuteAsync(string sql)
		=> SqlStatements.ExecuteAsync(_database!, sql, TestContext.Current.CancellationToken);

	private Task<string[]> ReadAsync(string sql)
		=> SqlStatements.ReadStringsAsync(_database!, sql, TestContext.Current.CancellationToken);
}

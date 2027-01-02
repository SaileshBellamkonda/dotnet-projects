// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <content>
/// The routines that queue and admit steps. The expectations are those of the XML documentation of
/// <c>IWorkflowLimitStore</c> and of the in-memory store, which admits in the order of level and then arrival. A place is
/// freed here by deleting the step row, so that each test chooses when admission runs.
/// </content>
public sealed partial class PostgreSqlLimitRoutineTests
{
	[Fact]
	public async Task AStepUnderALimit_IsAdmittedWhileItsKeyHasRoom_AndTheRestWaitInTheirOrder()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetLimitAsync("api", "2").ConfigureAwait(true);

		await QueueStepsAsync(
			new("x-1", "api", "x"), new("x-2", "api", "x"), new("x-3", "api", "x"), new("x-4", "api", "x"), new("y-1", "api", "y"), new("free")).ConfigureAwait(true);

		Assert.Equal(["free", "x-1", "x-2", "y-1"], await AdmittedAsync().ConfigureAwait(true));
		Assert.Equal(["x-3", "x-4"], await WaitingAsync().ConfigureAwait(true));
		Assert.Equal(["api|x", "api|y"], await ReadAsync($"SELECT limit_name || '|' || limit_key FROM workflow.limit_keys WHERE hub = '{_hub}' ORDER BY 1").ConfigureAwait(true));
		Assert.Empty(await ReadAsync($"SELECT fairness_key FROM workflow.fairness_keys WHERE hub = '{_hub}'").ConfigureAwait(true));
		Assert.Equal(
			["x-1", "x-2", "x-3", "x-4", "y-1", "free"],
			await ReadAsync($"SELECT payload FROM workflow.step_messages WHERE hub = '{_hub}' ORDER BY created_at").ConfigureAwait(true));
	}

	[Fact]
	public async Task AStepWithoutALimit_InAHubWithoutCaps_TakesNoKeyRow()
	{
		await UseDatabaseAsync().ConfigureAwait(true);

		await QueueStepsAsync(new("plain"), new("keyed", Tenant: "a", Priority: 1)).ConfigureAwait(true);

		Assert.Equal(["keyed", "plain"], await AdmittedAsync().ConfigureAwait(true));
		Assert.Equal(["keyed|1|a", "plain|2|"], await ReadAsync($"SELECT format('%s|%s|%s', payload, priority, fairness_key) FROM workflow.step_messages WHERE hub = '{_hub}' ORDER BY 1").ConfigureAwait(true));
		Assert.Equal(["0"], await ReadAsync($"SELECT ((SELECT count(*) FROM workflow.fairness_keys WHERE hub = '{_hub}') + (SELECT count(*) FROM workflow.limit_keys WHERE hub = '{_hub}'))::TEXT").ConfigureAwait(true));
	}

	[Fact]
	public async Task AStepOfAnUndefinedLimit_Waits_UntilTheLimitIsSet()
	{
		await UseDatabaseAsync().ConfigureAwait(true);

		await QueueStepsAsync(new("first", "missing"), new("second", "missing")).ConfigureAwait(true);
		Assert.Equal(0, await AdmitBackstopAsync().ConfigureAwait(true));
		Assert.Equal(["first", "second"], await WaitingAsync().ConfigureAwait(true));

		await SetLimitAsync("missing", "1").ConfigureAwait(true);

		Assert.Equal(["first"], await AdmittedAsync().ConfigureAwait(true));
	}

	/// <summary>A place that is free when a step arrives goes to the oldest step of the highest level.</summary>
	[Fact]
	public async Task ANewStep_DoesNotPassAWaitingOne_ExceptFromAHigherLevel()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetLimitAsync("api", "1").ConfigureAwait(true);
		await QueueStepsAsync(new("running", "api"), new("low", "api", Priority: 3), new("normal", "api")).ConfigureAwait(true);

		await DeleteStepAsync("running").ConfigureAwait(true);
		await QueueStepsAsync(new Step("late", "api")).ConfigureAwait(true);
		Assert.Equal(["normal"], await AdmittedAsync().ConfigureAwait(true));

		await DeleteStepAsync("normal").ConfigureAwait(true);
		await QueueStepsAsync(new Step("high", "api", Priority: 1)).ConfigureAwait(true);
		Assert.Equal(["high"], await AdmittedAsync().ConfigureAwait(true));

		await DeleteStepAsync("high").ConfigureAwait(true);
		Assert.Equal(1, await AdmitBackstopAsync().ConfigureAwait(true));
		Assert.Equal(["late"], await AdmittedAsync().ConfigureAwait(true));
	}

	/// <summary>A step needs room in its limit and under its key's cap, and holds neither while it waits for the other.</summary>
	[Fact]
	public async Task ALimitAndACap_AreCheckedTogether()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetLimitAsync("api", "2").ConfigureAwait(true);
		await SetDefaultCapAsync(1).ConfigureAwait(true);

		await QueueStepsAsync(new("a-1", "api", Tenant: "a"), new("a-2", "api", Tenant: "a"), new("b-1", "api", Tenant: "b")).ConfigureAwait(true);
		Assert.Equal(["a-1", "b-1"], await AdmittedAsync().ConfigureAwait(true));

		// The freed cap of a lets the step through that the limit had room for all along.
		await DeleteStepAsync("a-1").ConfigureAwait(true);
		Assert.Equal(1, await AdmitBackstopAsync().ConfigureAwait(true));
		Assert.Equal(["a-2", "b-1"], await AdmittedAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task ACap_HoldsStepsWithoutALimit_AndTheDefaultLeavesTheEmptyKeyAlone()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetDefaultCapAsync(1).ConfigureAwait(true);
		await SetLimitAsync("api", "5").ConfigureAwait(true);

		await QueueStepsAsync(
			new("a-1", Tenant: "a"), new("a-2", "api", Tenant: "a"), new("a-3", Tenant: "a"), new("none-1"), new("none-2")).ConfigureAwait(true);
		Assert.Equal(["a-1", "none-1", "none-2"], await AdmittedAsync().ConfigureAwait(true));

		// The freed place of the key goes to its oldest waiting step, whether that step names a limit or not.
		await DeleteStepAsync("a-1").ConfigureAwait(true);
		_ = await CallAsync($"CALL workflow.sp_admit_steps('{_hub}', NULL, NULL, ARRAY['a'])").ConfigureAwait(true);
		Assert.Equal(["a-2", "none-1", "none-2"], await AdmittedAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task ARate_ReservesStartsUpToItsHorizon_AndNotesWhenToLookAgain()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		_ = await CallAsync($"CALL workflow.sp_set_limit('{_hub}', 'api', NULL, 1, INTERVAL '1 second', 2)").ConfigureAwait(true);

		await QueueStepsAsync([.. Enumerable.Range(1, 10).Select(index => new Step($"step-{index:D2}", "api"))]).ConfigureAwait(true);

		// Two start at once, the burst, and then one a second up to five seconds ahead.
		Assert.Equal(["step-08", "step-09", "step-10"], await WaitingAsync().ConfigureAwait(true));
		Assert.Equal(
			["0", "0", "1", "2", "3", "4", "5"],
			await ReadAsync($"""
				SELECT round(EXTRACT(EPOCH FROM visible_at - min(visible_at) OVER ()))::TEXT
				FROM workflow.step_messages WHERE hub = '{_hub}' AND visible_at < 'infinity' ORDER BY created_at
				""").ConfigureAwait(true));
		Assert.Equal(
			["7 1"],
			await ReadAsync($"""
				SELECT format('%s %s', round(EXTRACT(EPOCH FROM k.next_token_at - s.started)), round(EXTRACT(EPOCH FROM k.wake_at - s.started)))
				FROM workflow.limit_keys AS k,
					(SELECT min(visible_at) AS started FROM workflow.step_messages WHERE hub = '{_hub}') AS s
				WHERE k.hub = '{_hub}'
				""").ConfigureAwait(true));
	}

	/// <summary>A delayed step takes a token for its own due time, or none yet, and does not hold back the ones due now.</summary>
	[Fact]
	public async Task ADelayedStepUnderARate_DoesNotHoldBackTheStepsDueNow()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		_ = await CallAsync($"CALL workflow.sp_set_limit('{_hub}', 'api', NULL, 1, INTERVAL '1 minute', 1)").ConfigureAwait(true);

		await ExecuteAsync($"""
			CALL workflow.sp_queue_steps('{_hub}', 'instance', 'execution', ARRAY['later', 'now'],
				ARRAY[CURRENT_TIMESTAMP + INTERVAL '1 hour', CURRENT_TIMESTAMP], ARRAY['api', 'api'], NULL, NULL, NULL)
			""").ConfigureAwait(true);

		Assert.Equal(["now"], await AdmittedAsync().ConfigureAwait(true));
		Assert.Equal(["t"], await ReadAsync($"SELECT (wake_at > CURRENT_TIMESTAMP + INTERVAL '59 minutes')::TEXT::CHAR FROM workflow.limit_keys WHERE hub = '{_hub}'").ConfigureAwait(true));
	}

	/// <summary>A key another call holds is passed over without waiting, and served by a later pass.</summary>
	[Fact]
	public async Task AdmittingWaitingSteps_PassesOverAKeyThatIsHeld()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetLimitAsync("api", "1").ConfigureAwait(true);
		await SetDefaultCapAsync(1).ConfigureAwait(true);
		await QueueStepsAsync(new("running", "api", Tenant: "z"), new("a-1", "api", Tenant: "a"), new("b-1", "api", Tenant: "b")).ConfigureAwait(true);
		await DeleteStepAsync("running").ConfigureAwait(true);

		await WhileHeldAsync(
			$"SELECT 1 FROM workflow.fairness_keys WHERE hub = '{_hub}' AND fairness_key = 'a' FOR UPDATE",
			async () => Assert.Equal(1, await AdmitBackstopAsync().ConfigureAwait(false))).ConfigureAwait(true);

		Assert.Equal(["b-1"], await AdmittedAsync().ConfigureAwait(true));
		await DeleteStepAsync("b-1").ConfigureAwait(true);
		await WhileHeldAsync(
			$"SELECT 1 FROM workflow.limit_keys WHERE hub = '{_hub}' FOR UPDATE",
			async () => Assert.Equal(0, await AdmitBackstopAsync().ConfigureAwait(false))).ConfigureAwait(true);
		Assert.Equal(1, await AdmitBackstopAsync().ConfigureAwait(true));
		Assert.Equal(["a-1"], await AdmittedAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task AdmittingWaitingSteps_OfAHubWithoutLimitsCapsOrFairness_DoesNothing()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await QueueAsync("visible_at", "'infinity'", "stray").ConfigureAwait(true);

		Assert.Equal(0, await AdmitBackstopAsync().ConfigureAwait(true));
		Assert.Equal(["stray"], await WaitingAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task ParallelWriters_NeverAdmitMoreThanALimitOrACapAllows()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetLimitAsync("api", "3").ConfigureAwait(true);
		await SetDefaultCapAsync(2).ConfigureAwait(true);

		await Task.WhenAll(Enumerable.Range(0, 24).Select(index => QueueStepsAsync(
			new Step($"step-{index}", "api", index % 2 == 0 ? "even" : "odd", Tenant: $"tenant-{index % 3}")))).ConfigureAwait(true);

		string counts = $"""
			SELECT format('%s=%s', scope, count(*)) FROM (
				SELECT 'limit ' || limit_key AS scope FROM workflow.step_messages WHERE hub = '{_hub}' AND visible_at < 'infinity'
				UNION ALL
				SELECT 'tenant ' || fairness_key FROM workflow.step_messages WHERE hub = '{_hub}' AND visible_at < 'infinity') AS s
			GROUP BY scope
			""";
		string[] admitted = await ReadAsync(counts).ConfigureAwait(true);
		Assert.All(admitted, entry => Assert.True(
			int.Parse(entry.Split('=')[1], CultureInfo.InvariantCulture) <= (entry.StartsWith("limit", StringComparison.Ordinal) ? 3 : 2), entry));

		// A writer that was passed over while a key was held is served by the backstop.
		_ = await AdmitBackstopAsync().ConfigureAwait(true);
		Assert.Equal(["6"], await ReadAsync($"SELECT count(*)::TEXT FROM workflow.step_messages WHERE hub = '{_hub}' AND visible_at < 'infinity'").ConfigureAwait(true));
	}

	[Fact]
	public async Task ACheckpoint_QueuesItsStepsUnderTheirLimits_AndSignalsAsBefore()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetLimitAsync("api", "1").ConfigureAwait(true);
		await CreateInstanceAsync("instance").ConfigureAwait(true);

		await CheckpointAsync("""
			p_step_payloads => ARRAY['first', 'second', 'high'], p_step_available_ats => ARRAY[NULL, NULL, NULL]::TIMESTAMPTZ[],
			p_step_limit_names => ARRAY['api', 'api', NULL], p_step_limit_keys => ARRAY['k', 'k', 'ignored'],
			p_step_priorities => ARRAY[NULL, 3, 1]::SMALLINT[], p_step_fairness_keys => ARRAY['a', NULL, 'b']
			""").ConfigureAwait(true);

		Assert.Equal(
			["first|api|k|2|a|f", "second|api|k|3||t", "high|||1|b|f"],
			await ReadAsync($"""
				SELECT format('%s|%s|%s|%s|%s|%s', payload, limit_name, limit_key, priority, fairness_key, visible_at = 'infinity')
				FROM workflow.step_messages WHERE hub = '{_hub}' ORDER BY created_at
				""").ConfigureAwait(true));
		Assert.Equal(
			["f|first|api|a", "t|second|api|", "f|high||b"],
			await ReadAsync($"""
				SELECT format('%s|%s|%s|%s', is_waiting, payload, limit_name, fairness_key)
				FROM workflow.fn_get_step_queue('{_hub}', 'instance')
				""").ConfigureAwait(true));
	}

	/// <summary>An older worker names none of the step arrays, so its steps are unlimited, Normal and without a key.</summary>
	[Fact]
	public async Task ACheckpoint_WithoutTheStepArrays_QueuesUnlimitedSteps()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await CreateInstanceAsync("instance").ConfigureAwait(true);

		await CheckpointAsync("p_step_payloads => ARRAY['first', 'second'], p_step_available_ats => ARRAY[NULL, NULL]::TIMESTAMPTZ[]").ConfigureAwait(true);

		Assert.Equal(
			["first|t|2||f", "second|t|2||f"],
			await ReadAsync($"""
				SELECT format('%s|%s|%s|%s|%s', payload, limit_name IS NULL, priority, fairness_key, visible_at = 'infinity')
				FROM workflow.step_messages WHERE hub = '{_hub}' ORDER BY created_at
				""").ConfigureAwait(true));
	}

	/// <summary>A checkpoint that queues steps takes the hub row, so that a change of a limit and it run one at a time.</summary>
	[Fact]
	public async Task ACheckpointThatQueuesSteps_WaitsForAChangeOfALimit()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await CreateInstanceAsync("instance").ConfigureAwait(true);

		await WhileHeldAsync(
			$"SELECT 1 FROM workflow.hubs WHERE name = '{_hub}' FOR UPDATE",
			async () =>
			{
				PostgresException blocked = await Assert.ThrowsAsync<PostgresException>(
					() => CheckpointAsync("p_step_payloads => ARRAY['step'], p_step_available_ats => ARRAY[NULL]::TIMESTAMPTZ[]", "SET LOCAL lock_timeout = '200ms'; ")).ConfigureAwait(false);
				Assert.Equal(PostgresErrorCodes.LockNotAvailable, blocked.SqlState);
			}).ConfigureAwait(true);
	}

	private Task<object?> SetLimitAsync(string name, string maxConcurrent)
		=> CallAsync($"CALL workflow.sp_set_limit('{_hub}', '{name}', {maxConcurrent}, NULL, NULL, 1)");

	private Task<object?> SetDefaultCapAsync(int cap)
		=> CallAsync($"CALL workflow.sp_set_fairness_settings('{_hub}', FALSE, 1, {cap.ToString(CultureInfo.InvariantCulture)})");

	/// <summary>Queues the steps of one turn through the routine a checkpoint calls.</summary>
	private Task QueueStepsAsync(params Step[] steps)
		=> QueueStepsForAsync("instance", steps);

	/// <summary>Queues the steps of one turn of the named instance.</summary>
	private Task QueueStepsForAsync(string instanceId, params Step[] steps)
	{
		string payloads = Array(steps, step => step.Payload);
		string names = Array(steps, step => step.Limit);
		string keys = Array(steps, step => step.Key);
		string priorities = Array(steps, step => step.Priority.ToString(CultureInfo.InvariantCulture));
		string tenants = Array(steps, step => step.Tenant);
		return ExecuteAsync(
			$"CALL workflow.sp_queue_steps('{_hub}', '{instanceId}', 'execution', {payloads}, NULL::TIMESTAMPTZ[], {names}, {keys}, {priorities}::SMALLINT[], {tenants})");

		static string Array(Step[] steps, Func<Step, string?> value)
			=> $"ARRAY[{string.Join(", ", steps.Select(step => value(step) is string text ? $"'{text}'" : "NULL"))}]::TEXT[]";
	}

	/// <summary>Checkpoints the instance with the given named step arguments, under a lease taken for the call.</summary>
	private async Task CheckpointAsync(string stepArguments, string prefix = "")
	{
		string token = Guid.NewGuid().ToString();
		string createdAt = Assert.Single(await ReadAsync(
			$"UPDATE workflow.instances SET lock_token = '{token}', locked_until = CURRENT_TIMESTAMP + INTERVAL '5 minutes' WHERE hub = '{_hub}' AND instance_id = 'instance' RETURNING current_execution_created_at::TEXT").ConfigureAwait(false));
		await ExecuteAsync($"""
			{prefix}CALL workflow.sp_checkpoint_workflow(
				p_hub => '{_hub}', p_instance_id => 'instance', p_execution_id => 'execution', p_execution_created_at => '{createdAt}',
				p_lock_token => '{token}', p_history_sequence_numbers => ARRAY[]::BIGINT[], p_history_payloads => ARRAY[]::TEXT[],
				p_consumed_message_ids => ARRAY[]::UUID[], p_workflow_target_instance_ids => ARRAY[]::TEXT[], p_workflow_payloads => ARRAY[]::TEXT[],
				p_workflow_available_ats => ARRAY[]::TIMESTAMPTZ[], p_workflow_bootstrap_execution_ids => ARRAY[]::TEXT[],
				p_workflow_bootstrap_execution_created_ats => ARRAY[]::TIMESTAMPTZ[], p_workflow_bootstrap_names => ARRAY[]::TEXT[],
				p_workflow_bootstrap_versions => ARRAY[]::TEXT[], p_workflow_revives_terminal_instance => ARRAY[]::BOOLEAN[],
				p_timer_target_instance_ids => ARRAY[]::TEXT[], p_timer_payloads => ARRAY[]::TEXT[], p_timer_available_ats => ARRAY[]::TIMESTAMPTZ[],
				{stepArguments}, p_name => 'Name', p_version => '1.0',
				p_run_status => 'Running', p_input => NULL, p_output => NULL, p_custom_status => NULL, p_failure_details => NULL, p_tags => NULL,
				p_parent_instance_id => NULL, p_parent_execution_id => NULL, p_parent_task_scheduled_id => NULL, p_scheduled_start_time => NULL,
				p_completed_time => NULL, p_size_bytes => 0, p_compressed_size_bytes => 0, p_generation => 1)
			""").ConfigureAwait(false);
	}

	/// <summary>Runs an action while another transaction holds the rows a statement locks.</summary>
	private Task WhileHeldAsync(string lockStatement, Func<Task> action)
		=> WhileHeldAsync(lockStatement, _ => action());

	/// <summary>Runs an action on the connection whose transaction holds the rows a statement locks.</summary>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The text is a fixed literal with a generated hub name.")]
	private async Task WhileHeldAsync(string lockStatement, Func<NpgsqlConnection, Task> action)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		NpgsqlConnection holder = await _database!.OpenConnectionAsync(ct).ConfigureAwait(false);
		await using (holder.ConfigureAwait(false))
		{
			NpgsqlTransaction transaction = await holder.BeginTransactionAsync(ct).ConfigureAwait(false);
			await using (transaction.ConfigureAwait(false))
			{
				NpgsqlCommand hold = new(lockStatement, holder, transaction);
				await using (hold.ConfigureAwait(false))
				{
					_ = await hold.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
				}

				await action(holder).ConfigureAwait(false);
			}
		}
	}

	private async Task<int> AdmitBackstopAsync()
		=> (int)(await CallAsync($"CALL workflow.sp_admit_waiting_steps('{_hub}')").ConfigureAwait(false))!;

	private Task DeleteStepAsync(string payload)
		=> ExecuteAsync($"DELETE FROM workflow.step_messages WHERE hub = '{_hub}' AND payload = '{payload}'");

	/// <summary>Gets the payload of every admitted step, in order.</summary>
	private Task<string[]> AdmittedAsync()
		=> ReadAsync($"SELECT payload FROM workflow.step_messages WHERE hub = '{_hub}' AND visible_at < 'infinity' ORDER BY 1");

	private sealed record Step(string Payload, string? Limit = null, string? Key = null, int Priority = 2, string? Tenant = null);
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <content>
/// The fairness key an instance and a schedule keep. It is written from the create request, a bootstrap and a schedule
/// start, returned in the snapshot and replaced with the instance.
/// </content>
public sealed partial class PostgreSqlLimitRoutineTests
{
	[Fact]
	public async Task TheFairnessKeyOfACreate_IsReturnedWithEveryExecution_AndAReplacementTakesItsOwn()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await ExecuteAsync($"""
			CALL workflow.sp_ensure_hub('{_hub}');
			CALL workflow.sp_create_workflow('{_hub}', 'instance', 'first', CURRENT_TIMESTAMP, 'Name', '1.0', 'start', NULL, NULL, NULL, FALSE, NULL, 'tenant-a');
			""").ConfigureAwait(true);
		Assert.Equal(["tenant-a"], await SnapshotKeysAsync("instance").ConfigureAwait(true));

		await ExecuteAsync($"UPDATE workflow.instances SET run_status = 'Terminated' WHERE hub = '{_hub}'").ConfigureAwait(true);
		await ExecuteAsync($"CALL workflow.sp_create_workflow('{_hub}', 'instance', 'second', CURRENT_TIMESTAMP, 'Name', '1.0', 'start', NULL, NULL, ARRAY['Terminated'], p_fairness_key => '')").ConfigureAwait(true);

		Assert.Equal([""], await SnapshotKeysAsync("instance").ConfigureAwait(true));
		Assert.Equal(["true"], await ReadAsync($"SELECT (fairness_key IS NULL)::TEXT FROM workflow.instances WHERE hub = '{_hub}'").ConfigureAwait(true));
	}

	[Fact]
	public async Task TheFairnessKeyOfABootstrap_StaysOnTheInstanceASendCreates()
	{
		await UseDatabaseAsync().ConfigureAwait(true);

		await ExecuteAsync($"""
			CALL workflow.sp_ensure_hub('{_hub}');
			CALL workflow.sp_send_messages('{_hub}', ARRAY['sent', 'plain'], ARRAY['start', 'start'], ARRAY[NULL, NULL]::TIMESTAMPTZ[], ARRAY[FALSE, FALSE],
				ARRAY['one', 'two'], ARRAY[CURRENT_TIMESTAMP, CURRENT_TIMESTAMP], ARRAY['Name', 'Name'], ARRAY['1.0', '1.0'],
				p_bootstrap_fairness_keys => ARRAY['tenant-b', NULL]);
			""").ConfigureAwait(true);

		Assert.Equal(["tenant-b"], await SnapshotKeysAsync("sent").ConfigureAwait(true));
		Assert.Equal([""], await SnapshotKeysAsync("plain").ConfigureAwait(true));
	}

	[Fact]
	public async Task TheFairnessKeyOfABootstrap_StaysOnTheInstanceACheckpointCreates()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await CreateInstanceAsync("parent").ConfigureAwait(true);
		string lockToken = Assert.Single(await ReadAsync($"SELECT lock_token::TEXT FROM workflow.fn_claim_workflow('{_hub}', FALSE, 'worker', INTERVAL '1 minute')").ConfigureAwait(true));

		string createdAt = Assert.Single(await ReadAsync($"SELECT current_execution_created_at::TEXT FROM workflow.instances WHERE hub = '{_hub}' AND instance_id = 'parent'").ConfigureAwait(true));

		await ExecuteAsync($"""
			CALL workflow.sp_checkpoint_workflow(
				p_hub => '{_hub}', p_instance_id => 'parent', p_execution_id => 'execution',
				p_execution_created_at => '{createdAt}',
				p_lock_token => '{lockToken}', p_history_sequence_numbers => '{EMPTY_ARRAY}', p_history_payloads => '{EMPTY_ARRAY}', p_consumed_message_ids => '{EMPTY_ARRAY}',
				p_workflow_target_instance_ids => ARRAY['child'], p_workflow_payloads => ARRAY['start'], p_workflow_available_ats => ARRAY[NULL]::TIMESTAMPTZ[],
				p_workflow_bootstrap_execution_ids => ARRAY['child-execution'], p_workflow_bootstrap_execution_created_ats => ARRAY[CURRENT_TIMESTAMP],
				p_workflow_bootstrap_names => ARRAY['Name'], p_workflow_bootstrap_versions => ARRAY['1.0'], p_workflow_revives_terminal_instance => ARRAY[FALSE],
				p_timer_target_instance_ids => '{EMPTY_ARRAY}', p_timer_payloads => '{EMPTY_ARRAY}', p_timer_available_ats => '{EMPTY_ARRAY}',
				p_step_payloads => '{EMPTY_ARRAY}', p_step_available_ats => '{EMPTY_ARRAY}', p_name => NULL, p_version => NULL, p_run_status => NULL, p_input => NULL,
				p_output => NULL, p_custom_status => NULL, p_failure_details => NULL, p_tags => NULL, p_parent_instance_id => NULL,
				p_parent_execution_id => NULL, p_parent_task_scheduled_id => NULL, p_scheduled_start_time => NULL, p_completed_time => NULL,
				p_size_bytes => NULL, p_compressed_size_bytes => NULL, p_generation => NULL, p_workflow_bootstrap_fairness_keys => ARRAY['tenant-c']);
			""").ConfigureAwait(true);

		Assert.Equal(["tenant-c"], await SnapshotKeysAsync("child").ConfigureAwait(true));
	}

	[Fact]
	public async Task AScheduleKeepsItsFairnessKey_AndGivesItToTheInstancesItStarts()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		const string DEFINITION = "'nightly', 'Name', '1.0', 'input', NULL, FALSE, NULL, INTERVAL '1 hour', 'UTC', NULL, NULL, 'Skip', INTERVAL '1 day', NULL";
		await ExecuteAsync($"""
			CALL workflow.sp_ensure_hub('{_hub}');
			CALL workflow.sp_create_schedule('{_hub}', {DEFINITION}, CURRENT_TIMESTAMP - INTERVAL '1 minute', NULL, 'tenant-a');
			""").ConfigureAwait(true);
		string read = $"SELECT coalesce(fairness_key, '') FROM workflow.fn_get_schedule('{_hub}', 'nightly')";
		Assert.Equal(["tenant-a"], await ReadAsync(read).ConfigureAwait(true));
		Assert.Equal(["tenant-a"], await ReadAsync($"SELECT fairness_key FROM workflow.fn_query_schedules('{_hub}', NULL, NULL, NULL, NULL, NULL)").ConfigureAwait(true));
		Assert.Equal(["tenant-a"], await ReadAsync($"SELECT fairness_key FROM workflow.fn_claim_schedule('{_hub}', INTERVAL '1 minute')").ConfigureAwait(true));

		await ExecuteAsync($"CALL workflow.sp_update_schedule('{_hub}', {DEFINITION}, CURRENT_TIMESTAMP, 1, NULL, 'tenant-b')").ConfigureAwait(true);
		Assert.Equal(["tenant-b"], await ReadAsync(read).ConfigureAwait(true));
		await ExecuteAsync($"CALL workflow.sp_update_schedule('{_hub}', {DEFINITION}, CURRENT_TIMESTAMP, 2, NULL)").ConfigureAwait(true);
		Assert.Equal([""], await ReadAsync(read).ConfigureAwait(true));

		await ExecuteAsync($"""
			CALL workflow.sp_start_scheduled('{_hub}', 'nightly', ARRAY['started'], ARRAY['one'], ARRAY[CURRENT_TIMESTAMP], ARRAY['Name'], ARRAY['1.0'],
				ARRAY['start'], ARRAY[NULL]::JSONB[], ARRAY[NULL]::TIMESTAMPTZ[], ARRAY[FALSE], p_fairness_keys => ARRAY['tenant-d']);
			""").ConfigureAwait(true);
		Assert.Equal(["tenant-d"], await SnapshotKeysAsync("started").ConfigureAwait(true));
	}

	/// <summary>An empty array literal, spelled apart so that interpolation leaves its braces alone.</summary>
	private const string EMPTY_ARRAY = "{}";

	private Task<string[]> SnapshotKeysAsync(string instanceId)
		=> ReadAsync($"""
			SELECT coalesce(fairness_key, '') FROM workflow.fn_get_workflow_state('{_hub}', '{instanceId}')
			UNION
			SELECT coalesce(fairness_key, '') FROM workflow.fn_get_all_execution_states('{_hub}', '{instanceId}')
			""");
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlHiddenSchemaTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheCheckpointProcedure_TakesTheParentOfTheInstanceItStarts_AsDefaultedArrays()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		string[] arguments = await ReadStringsAsync("""
			SELECT pg_get_function_arguments(p.oid)
			FROM pg_proc AS p
			WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proname = 'sp_checkpoint_workflow'
			""", ct).ConfigureAwait(true);

		string signature = Assert.Single(arguments);
		Assert.Contains("p_workflow_bootstrap_parent_instance_ids text[] DEFAULT NULL::text[]", signature, StringComparison.Ordinal);
		Assert.Contains("p_workflow_bootstrap_parent_execution_ids text[] DEFAULT NULL::text[]", signature, StringComparison.Ordinal);
		Assert.Contains("p_workflow_bootstrap_parent_task_ids integer[] DEFAULT NULL::integer[]", signature, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACheckpoint_StoresTheParent_OnTheExecutionItCreatesForEachChild_ReadingEachArrayOnItsOwn()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		await CreateAsync("parent", hidden: false, ct).ConfigureAwait(true);

		// The task id array is absent and the parent instance array stops after one element.
		await CheckpointAsync(
			"parent",
			"Running",
			parent: null,
			["child-1", "child-2"],
			childParentInstances: ["parent-1"],
			childParentExecutions: ["parent-exec-1", "parent-exec-2"],
			childParentTasks: null,
			ct).ConfigureAwait(true);

		Assert.Equal(
			["child-1 parent-1 parent-exec-1 -", "child-2 - parent-exec-2 -", "parent - - -"],
			await ReadParentsAsync(ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheFirstCheckpoint_ReplacesThePendingParent_AllThreeColumnsTogether()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		await SendChildStartsAsync(["child-1", "child-2"], ["parent-1", "parent-1"], ["parent-exec-1", "parent-exec-1"], [11, 11], ct).ConfigureAwait(true);

		// The first names every column, the second only the instance: the columns it leaves out are replaced by NULL, not kept
		// from the parent the child was created with, so the three never come from two different parents.
		await CheckpointAsync("child-1", "Running", new ParentLink("parent-2", "parent-exec-2", 22), ct).ConfigureAwait(true);
		await CheckpointAsync("child-2", "Running", new ParentLink("parent-3", null, null), ct).ConfigureAwait(true);

		Assert.Equal(
			["child-1 parent-2 parent-exec-2 22", "child-2 parent-3 - -"],
			await ReadParentsAsync(ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ALaterCheckpoint_KeepsTheParent_OnceTheExecutionIsNoLongerPending()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		await SendChildStartsAsync(["child-1"], ["parent-1"], ["parent-exec-1"], [11], ct).ConfigureAwait(true);
		await CheckpointAsync("child-1", "Running", new ParentLink("parent-2", "parent-exec-2", 22), ct).ConfigureAwait(true);

		await CheckpointAsync("child-1", "Running", new ParentLink("parent-3", "parent-exec-3", 33), ct).ConfigureAwait(true);

		Assert.Equal(["child-1 parent-2 parent-exec-2 22"], await ReadParentsAsync(ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheFirstCheckpoint_KeepsThePendingParent_WhenItNamesNone_AndFillsOneThatIsMissing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		await SendChildStartsAsync(["child-1"], ["parent-1"], ["parent-exec-1"], [11], ct).ConfigureAwait(true);
		await CreateAsync("child-2", hidden: false, ct).ConfigureAwait(true);

		await CheckpointAsync("child-1", "Running", parent: null, ct).ConfigureAwait(true);
		await CheckpointAsync("child-2", "Running", new ParentLink("parent-2", "parent-exec-2", 22), ct).ConfigureAwait(true);

		Assert.Equal(
			["child-1 parent-1 parent-exec-1 11", "child-2 parent-2 parent-exec-2 22"],
			await ReadParentsAsync(ct).ConfigureAwait(true));
	}

	private async Task CreateAsync(string instanceId, bool hidden, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("""
			CALL workflow.sp_create_workflow(p_hub => @hub, p_instance_id => @instance, p_execution_id => 'execution',
				p_execution_created_at => CURRENT_TIMESTAMP, p_name => 'Name', p_version => '1.0',
				p_start_message_payload => 'start', p_tags => NULL, p_scheduled_start_time => NULL,
				p_dedupe_statuses => NULL, p_is_hidden => @hidden)
			""");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("instance", instanceId);
			_ = command.Parameters.AddWithValue("hidden", hidden);
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Claims <paramref name="instanceId"/> under a fresh token and checkpoints its current execution, optionally starting children.</summary>
	/// <param name="instanceId">The instance whose current execution the checkpoint publishes.</param>
	/// <param name="runStatus">The execution status the checkpoint publishes.</param>
	/// <param name="parent">The parent linkage the checkpoint publishes, or <see langword="null"/> for none.</param>
	/// <param name="childTargets">The children whose start messages the checkpoint carries.</param>
	/// <param name="childParentInstances">The parent instance array of those bootstraps.</param>
	/// <param name="childParentExecutions">The parent execution array of those bootstraps.</param>
	/// <param name="childParentTasks">The parent task array of those bootstraps.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	private async Task CheckpointAsync(
		string instanceId,
		string runStatus,
		ParentLink? parent,
		string[] childTargets,
		string?[]? childParentInstances,
		string?[]? childParentExecutions,
		int?[]? childParentTasks,
		CancellationToken cancellationToken)
	{
		Guid token = Guid.NewGuid();
		DateTime now = DateTime.UtcNow;
		NpgsqlCommand claim = fixture.DataSource.CreateCommand("""
			UPDATE workflow.instances
			SET lock_token = @token, locked_until = CURRENT_TIMESTAMP + INTERVAL '5 minutes'
			WHERE hub = @hub AND instance_id = @instance
			RETURNING current_execution_id, current_execution_created_at
			""");
		string executionId;
		DateTime executionCreatedAt;
		await using (claim.ConfigureAwait(false))
		{
			_ = claim.Parameters.AddWithValue("hub", _hub);
			_ = claim.Parameters.AddWithValue("instance", instanceId);
			_ = claim.Parameters.AddWithValue("token", token);
			NpgsqlDataReader reader = await claim.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				Assert.True(await reader.ReadAsync(cancellationToken).ConfigureAwait(false));
				executionId = reader.GetString(0);
				executionCreatedAt = reader.GetDateTime(1);
			}
		}

		NpgsqlCommand command = fixture.DataSource.CreateCommand("""
			CALL workflow.sp_checkpoint_workflow(
				p_hub => @hub,
				p_instance_id => @instance,
				p_execution_id => @execution,
				p_execution_created_at => @executionCreatedAt,
				p_lock_token => @token,
				p_history_sequence_numbers => ARRAY[]::BIGINT[],
				p_history_payloads => ARRAY[]::TEXT[],
				p_consumed_message_ids => ARRAY[]::UUID[],
				p_workflow_target_instance_ids => @targets,
				p_workflow_payloads => @payloads,
				p_workflow_available_ats => @createdAts,
				p_workflow_bootstrap_execution_ids => @executions,
				p_workflow_bootstrap_execution_created_ats => @createdAts,
				p_workflow_bootstrap_names => @names,
				p_workflow_bootstrap_versions => @versions,
				p_workflow_revives_terminal_instance => @revives,
				p_timer_target_instance_ids => ARRAY[]::TEXT[],
				p_timer_payloads => ARRAY[]::TEXT[],
				p_timer_available_ats => ARRAY[]::TIMESTAMPTZ[],
				p_step_payloads => ARRAY[]::TEXT[],
				p_step_available_ats => ARRAY[]::TIMESTAMPTZ[],
				p_name => 'Name',
				p_version => '1.0',
				p_run_status => @runStatus,
				p_input => NULL,
				p_output => NULL,
				p_custom_status => NULL,
				p_failure_details => NULL,
				p_tags => NULL,
				p_parent_instance_id => @parentInstance::TEXT,
				p_parent_execution_id => @parentExecution::TEXT,
				p_parent_task_scheduled_id => @parentTask::INTEGER,
				p_scheduled_start_time => NULL,
				p_completed_time => NULL,
				p_size_bytes => 0,
				p_compressed_size_bytes => 0,
				p_generation => 1,
				p_workflow_bootstrap_parent_instance_ids => @childParentInstances,
				p_workflow_bootstrap_parent_execution_ids => @childParentExecutions,
				p_workflow_bootstrap_parent_task_ids => @childParentTasks)
			""");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("instance", instanceId);
			_ = command.Parameters.AddWithValue("token", token);
			_ = command.Parameters.AddWithValue("execution", executionId);
			_ = command.Parameters.AddWithValue("executionCreatedAt", executionCreatedAt);
			_ = command.Parameters.AddWithValue("runStatus", runStatus);
			_ = command.Parameters.AddWithValue("targets", childTargets);
			_ = command.Parameters.AddWithValue("payloads", childTargets.Select(_ => "start").ToArray());
			_ = command.Parameters.AddWithValue("createdAts", childTargets.Select(_ => now).ToArray());
			_ = command.Parameters.AddWithValue("revives", childTargets.Select(_ => false).ToArray());
			_ = command.Parameters.AddWithValue("executions", childTargets.Select(target => $"{target}-exec").ToArray());
			_ = command.Parameters.AddWithValue("names", childTargets.Select(_ => "Name").ToArray());
			_ = command.Parameters.AddWithValue("versions", childTargets.Select(_ => "1.0").ToArray());
			_ = command.Parameters.Add(new NpgsqlParameter("parentInstance", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)parent?.Instance ?? DBNull.Value });
			_ = command.Parameters.Add(new NpgsqlParameter("parentExecution", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)parent?.Execution ?? DBNull.Value });
			_ = command.Parameters.Add(new NpgsqlParameter("parentTask", NpgsqlTypes.NpgsqlDbType.Integer) { Value = parent?.TaskId is { } taskId ? taskId : DBNull.Value });
			_ = command.Parameters.Add(new NpgsqlParameter("childParentInstances", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)childParentInstances ?? DBNull.Value });
			_ = command.Parameters.Add(new NpgsqlParameter("childParentExecutions", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)childParentExecutions ?? DBNull.Value });
			_ = command.Parameters.Add(new NpgsqlParameter("childParentTasks", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Integer) { Value = (object?)childParentTasks ?? DBNull.Value });
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Checkpoints <paramref name="instanceId"/> without starting any child.</summary>
	private Task CheckpointAsync(string instanceId, string runStatus, ParentLink? parent, CancellationToken cancellationToken) =>
		CheckpointAsync(instanceId, runStatus, parent, [], childParentInstances: null, childParentExecutions: null, childParentTasks: null, cancellationToken);

	/// <summary>The parent linkage a checkpoint publishes, each part NULL when <see langword="null"/>.</summary>
	/// <param name="Instance">The parent instance id.</param>
	/// <param name="Execution">The parent execution id.</param>
	/// <param name="TaskId">The parent's task-scheduled id.</param>
	private sealed record ParentLink(string? Instance, string? Execution, int? TaskId);
}

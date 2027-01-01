// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// What the seven routines that signal do with their trailing parameter. A call that passes an empty array
/// (<c>p_change_payloads</c>, or <c>p_signal</c> set to <c>FALSE</c> for the claim) sends nothing and returns the change
/// payloads it would have sent; a call that leaves the parameter out signals inside the transaction, as the first
/// script did. A raw listener on the hub's three channels is the witness: the notifications that reach it, and, after a
/// sentinel the test sends itself, the proof that nothing else was queued before it (notifications reach a listener in
/// commit order).
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement is a fixed literal of this class; values are bound parameters.")]
public sealed class PostgreSqlDeferredSignalTests(PostgreSqlContainerFixture fixture) : IAsyncDisposable
{
	private const string EXECUTION = "execution";

	private const string INSTANCE = "instance";

	private static readonly TimeSpan _wait = TimeSpan.FromSeconds(30);

	private readonly string _hub = $"deferred-signal-{Guid.NewGuid():N}";

	private readonly List<SignalListener> _listeners = [];

	// A parameter added later follows the signal parameter, so that a call with the older arguments by position still binds.
	[Theory]
	[InlineData("fn_claim_step", "p_signal boolean DEFAULT true, p_turn integer DEFAULT NULL::integer")]
	[InlineData("sp_checkpoint_workflow", "INOUT p_change_payloads text[] DEFAULT NULL::text[], IN p_workflow_bootstrap_fairness_keys text[] DEFAULT NULL::text[], IN p_step_limit_names text[] DEFAULT NULL::text[], IN p_step_limit_keys text[] DEFAULT NULL::text[], IN p_step_priorities smallint[] DEFAULT NULL::smallint[], IN p_step_fairness_keys text[] DEFAULT NULL::text[]")]
	[InlineData("sp_complete_step", "INOUT p_change_payloads text[] DEFAULT NULL::text[]")]
	[InlineData("sp_create_workflow", "INOUT p_change_payloads text[] DEFAULT NULL::text[], IN p_fairness_key text DEFAULT NULL::text")]
	[InlineData("sp_send_messages", "INOUT p_change_payloads text[] DEFAULT NULL::text[], IN p_bootstrap_fairness_keys text[] DEFAULT NULL::text[]")]
	[InlineData("sp_abandon_step", "INOUT p_change_payloads text[] DEFAULT NULL::text[]")]
	[InlineData("sp_resolve_approval", "INOUT p_change_payloads text[] DEFAULT NULL::text[]")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARoutine_HasOneOverload_ThatEndsFromTheSignalParameterOn(string routine, string parameters)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		string[] arguments = await ReadStringsAsync(
			"SELECT pg_get_function_arguments(p.oid) FROM pg_proc AS p WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proname = @value",
			routine,
			ct).ConfigureAwait(true);

		Assert.EndsWith(", " + parameters, Assert.Single(arguments), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACreate_WithAnArray_SendsNothingAndReturnsTheCreatedPayload_AndWithoutOneSignalsAsBefore(bool deferred)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		SignalListener listener = await StartListenerAsync(ct).ConfigureAwait(true);

		string[]? payloads = await CreateAsync(INSTANCE, deferred, ct).ConfigureAwait(true);

		string created = await PayloadAsync(INSTANCE, EXECUTION, "Created", ct).ConfigureAwait(true);
		await AssertSignalsAsync(listener, deferred, payloads, expectedPayloads: [created], expectedSignals: [$"work:{INSTANCE}", $"change:{created}"], ct).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACheckpoint_ReturnsItsOwnPayloadAndOneCreatedPayloadForEachBootstrappedInstance(bool deferred)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		_ = await CreateAsync(INSTANCE, deferred: true, ct).ConfigureAwait(true);
		SignalListener listener = await StartListenerAsync(ct).ConfigureAwait(true);

		string[]? payloads = await CheckpointAsync(INSTANCE, ["child-1", "child-2"], deferred, ct).ConfigureAwait(true);

		string checkpointed = await PayloadAsync(INSTANCE, EXECUTION, "Checkpointed", ct).ConfigureAwait(true);
		string first = await PayloadAsync("child-1", "child-1-exec", "Created", ct).ConfigureAwait(true);
		string second = await PayloadAsync("child-2", "child-2-exec", "Created", ct).ConfigureAwait(true);
		if (deferred)
		{
			Assert.Equal(checkpointed, payloads![0]);
		}

		await AssertSignalsAsync(
			listener,
			deferred,
			payloads,
			expectedPayloads: [checkpointed, first, second],
			expectedSignals: [$"work:{INSTANCE}", $"change:{checkpointed}", $"change:{first}", $"change:{second}"],
			ct).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACheckpoint_ThatCreatesNothing_ReturnsOnlyItsOwnPayload(bool deferred)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		_ = await CreateAsync(INSTANCE, deferred: true, ct).ConfigureAwait(true);
		SignalListener listener = await StartListenerAsync(ct).ConfigureAwait(true);

		string[]? payloads = await CheckpointAsync(INSTANCE, [], deferred, ct).ConfigureAwait(true);

		string checkpointed = await PayloadAsync(INSTANCE, EXECUTION, "Checkpointed", ct).ConfigureAwait(true);
		await AssertSignalsAsync(listener, deferred, payloads, expectedPayloads: [checkpointed], expectedSignals: [$"work:{INSTANCE}", $"change:{checkpointed}"], ct).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACompletedStep_WithAnArray_SendsNothingAndReturnsTheStepPayload_AndWithoutOneSignalsAsBefore(bool deferred)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		_ = await CreateAsync(INSTANCE, deferred: true, ct).ConfigureAwait(true);
		(Guid message, Guid token) = await ClaimStepSilentlyAsync(ct).ConfigureAwait(true);
		SignalListener listener = await StartListenerAsync(ct).ConfigureAwait(true);

		string[]? payloads = await CallAsync(
			$"CALL workflow.sp_complete_step(p_hub => @hub, p_message_id => @message, p_lock_token => @token, p_response_target_instance_id => @instance, p_response_payload => 'response'{Tail(deferred)})",
			ct,
			("message", message),
			("token", token),
			("instance", INSTANCE)).ConfigureAwait(true);

		string completed = await PayloadAsync(INSTANCE, EXECUTION, "StepCompleted", ct).ConfigureAwait(true);
		await AssertSignalsAsync(listener, deferred, payloads, expectedPayloads: [completed], expectedSignals: [$"work:{INSTANCE}", $"change:{completed}"], ct).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AClaim_WithSignalFalse_SendsNothing_AndWithoutItSignalsAsBefore(bool signal)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		_ = await CreateAsync(INSTANCE, deferred: true, ct).ConfigureAwait(true);
		await InsertStepAsync(ct).ConfigureAwait(true);
		SignalListener listener = await StartListenerAsync(ct).ConfigureAwait(true);

		NpgsqlCommand claim = fixture.DataSource.CreateCommand(
			$"SELECT instance_id, execution_id FROM workflow.fn_claim_step(p_hub => @hub, p_locked_by => 'worker', p_lease_duration => INTERVAL '1 minute'{(signal ? string.Empty : ", p_signal => FALSE")})");
		await using (claim.ConfigureAwait(true))
		{
			_ = claim.Parameters.AddWithValue("hub", _hub);
			NpgsqlDataReader reader = await claim.ExecuteReaderAsync(ct).ConfigureAwait(true);
			await using (reader.ConfigureAwait(true))
			{
				Assert.True(await reader.ReadAsync(ct).ConfigureAwait(true));
				Assert.Equal((INSTANCE, EXECUTION), (reader.GetString(0), reader.GetString(1)));
			}
		}

		string claimed = await PayloadAsync(INSTANCE, EXECUTION, "StepClaimed", ct).ConfigureAwait(true);
		string[] expected = signal ? [$"change:{claimed}"] : [];
		Assert.Equal(expected, await listener.DrainAsync(ct).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnAbandonedStep_WithAnArray_SendsNothingAndReturnsTheStepPayload_AndWithoutOneSignalsAsBefore(bool deferred)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		_ = await CreateAsync(INSTANCE, deferred: true, ct).ConfigureAwait(true);
		(Guid message, Guid token) = await ClaimStepSilentlyAsync(ct).ConfigureAwait(true);
		SignalListener listener = await StartListenerAsync(ct).ConfigureAwait(true);

		string[]? payloads = await AbandonAsync(message, token, deferred, ct).ConfigureAwait(true);

		string abandoned = await PayloadAsync(INSTANCE, EXECUTION, "StepAbandoned", ct).ConfigureAwait(true);
		await AssertSignalsAsync(listener, deferred, payloads, expectedPayloads: [abandoned], expectedSignals: [$"change:{abandoned}"], ct).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnAbandon_WithAStaleToken_ReturnsAnEmptyArray_AndSignalsNothing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		_ = await CreateAsync(INSTANCE, deferred: true, ct).ConfigureAwait(true);
		(Guid message, _) = await ClaimStepSilentlyAsync(ct).ConfigureAwait(true);
		SignalListener listener = await StartListenerAsync(ct).ConfigureAwait(true);

		string[]? returned = await AbandonAsync(message, Guid.NewGuid(), deferred: true, ct).ConfigureAwait(true);

		Assert.Empty(Assert.IsType<string[]>(returned));
		Assert.Empty(await listener.DrainAsync(ct).ConfigureAwait(true));

		string[]? withoutArray = await AbandonAsync(message, Guid.NewGuid(), deferred: false, ct).ConfigureAwait(true);

		Assert.Null(withoutArray);
		Assert.Empty(await listener.DrainAsync(ct).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASend_ThatStartsAnInstance_ReturnsItsCreatedPayload_AndWithoutAnArraySignalsAsBefore(bool deferred)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		SignalListener listener = await StartListenerAsync(ct).ConfigureAwait(true);

		string[]? payloads = await SendAsync(["child-1"], bootstrap: true, deferred, ct).ConfigureAwait(true);

		string created = await PayloadAsync("child-1", "child-1-exec", "Created", ct).ConfigureAwait(true);
		await AssertSignalsAsync(listener, deferred, payloads, expectedPayloads: [created], expectedSignals: ["work:child-1", $"change:{created}"], ct).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASend_ToAnExistingInstance_ReturnsNoPayload_AndWithoutAnArraySignalsOnlyTheWorkChannel(bool deferred)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		_ = await CreateAsync(INSTANCE, deferred: true, ct).ConfigureAwait(true);
		SignalListener listener = await StartListenerAsync(ct).ConfigureAwait(true);

		string[]? payloads = await SendAsync([INSTANCE], bootstrap: false, deferred, ct).ConfigureAwait(true);

		await AssertSignalsAsync(listener, deferred, payloads, expectedPayloads: [], expectedSignals: [$"work:{INSTANCE}"], ct).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnAcceptedDecision_WithAnArray_SendsNothingAndReturnsTheDecisionPayload_AndWithoutOneSignalsAsBefore(bool deferred)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		_ = await CreateAsync(INSTANCE, deferred: true, ct).ConfigureAwait(true);
		await InsertApprovalAsync(ct).ConfigureAwait(true);
		SignalListener listener = await StartListenerAsync(ct).ConfigureAwait(true);

		string[]? payloads = await ResolveAsync("approval", deferred, ct).ConfigureAwait(true);

		string resolved = await PayloadAsync(INSTANCE, EXECUTION, "ApprovalResolved", ct).ConfigureAwait(true);
		await AssertSignalsAsync(listener, deferred, payloads, expectedPayloads: [resolved], expectedSignals: [$"work:{INSTANCE}", $"change:{resolved}"], ct).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARefusedDecision_ReturnsNoPayload_AndSignalsNothing(bool deferred)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		await EnsurePartitionsAsync(ct).ConfigureAwait(true);
		_ = await CreateAsync(INSTANCE, deferred: true, ct).ConfigureAwait(true);
		SignalListener listener = await StartListenerAsync(ct).ConfigureAwait(true);

		string[]? payloads = await ResolveAsync("no-such-approval", deferred, ct).ConfigureAwait(true);

		await AssertSignalsAsync(listener, deferred, payloads, expectedPayloads: [], expectedSignals: [], ct).ConfigureAwait(true);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		foreach (SignalListener listener in _listeners)
		{
			await listener.DisposeAsync().ConfigureAwait(false);
		}
	}

	private static string Tail(bool deferred) => deferred ? ", p_change_payloads => ARRAY[]::TEXT[]" : string.Empty;

	/// <summary>Checks the payloads a call returned and the notifications that reached the listener, for a call with or without the array.</summary>
	private static async Task AssertSignalsAsync(
		SignalListener listener,
		bool deferred,
		string[]? returned,
		string[] expectedPayloads,
		string[] expectedSignals,
		CancellationToken cancellationToken)
	{
		string[] signals = await listener.DrainAsync(cancellationToken).ConfigureAwait(false);

		if (deferred)
		{
			// The created payloads leave the routine in no promised order (a DISTINCT over the created executions), as the
			// notifications did before; only the set is compared.
			Assert.Equal([.. expectedPayloads.Order(StringComparer.Ordinal)], [.. returned!.Order(StringComparer.Ordinal)]);
			Assert.Empty(signals);
		}
		else
		{
			Assert.Null(returned);
			Assert.Equal([.. expectedSignals.Order(StringComparer.Ordinal)], signals);
		}
	}

	private async Task<SignalListener> StartListenerAsync(CancellationToken cancellationToken)
	{
		SignalListener listener = await SignalListener.StartAsync(fixture, _hub, cancellationToken).ConfigureAwait(false);
		_listeners.Add(listener);
		return listener;
	}

	private Task<string[]?> CreateAsync(string instanceId, bool deferred, CancellationToken cancellationToken) => CallAsync(
		$"""
		CALL workflow.sp_create_workflow(p_hub => @hub, p_instance_id => @instance, p_execution_id => '{EXECUTION}',
			p_execution_created_at => CURRENT_TIMESTAMP, p_name => 'Name', p_version => '1.0',
			p_start_message_payload => 'start', p_tags => NULL, p_scheduled_start_time => NULL,
			p_dedupe_statuses => NULL{Tail(deferred)})
		""",
		cancellationToken,
		("instance", instanceId));

	private Task<string[]?> AbandonAsync(Guid message, Guid token, bool deferred, CancellationToken cancellationToken) => CallAsync(
		$"CALL workflow.sp_abandon_step(p_hub => @hub, p_message_id => @message, p_lock_token => @token{Tail(deferred)})",
		cancellationToken,
		("message", message),
		("token", token));

	private Task<string[]?> ResolveAsync(string approvalId, bool deferred, CancellationToken cancellationToken) => CallAsync(
		$"""
		CALL workflow.sp_resolve_approval(p_hub => @hub, p_approval_id => @approval, p_decision => 'Approve', p_reason => NULL,
			p_decided_by => NULL, p_target_instance_id => @instance, p_payload => 'decision', p_available_at => NULL{Tail(deferred)})
		""",
		cancellationToken,
		("approval", approvalId),
		("instance", INSTANCE));

	/// <summary>Sends one start message per target; with <paramref name="bootstrap"/> each message also creates the instance it names.</summary>
	private Task<string[]?> SendAsync(string[] targets, bool bootstrap, bool deferred, CancellationToken cancellationToken)
	{
		DateTime now = DateTime.UtcNow;
		return CallAsync(
			$"""
			CALL workflow.sp_send_messages(p_hub => @hub, p_target_instance_ids => @targets, p_payloads => @payloads,
				p_available_ats => @availableAts, p_revives_terminal_instance => @revives, p_bootstrap_execution_ids => @executions,
				p_bootstrap_execution_created_ats => @availableAts, p_bootstrap_names => @names, p_bootstrap_versions => @versions{Tail(deferred)})
			""",
			cancellationToken,
			("targets", targets),
			("payloads", targets.Select(static _ => "message").ToArray()),
			("availableAts", targets.Select(_ => now).ToArray()),
			("revives", targets.Select(static _ => false).ToArray()),
			("executions", targets.Select(target => bootstrap ? $"{target}-exec" : null).ToArray()),
			("names", targets.Select(static _ => "Name").ToArray()),
			("versions", targets.Select(static _ => "1.0").ToArray()));
	}

	/// <summary>Claims <paramref name="instanceId"/> under a fresh token and checkpoints its current execution, starting the given children.</summary>
	private async Task<string[]?> CheckpointAsync(string instanceId, string[] children, bool deferred, CancellationToken cancellationToken)
	{
		Guid token = Guid.NewGuid();
		DateTime now = DateTime.UtcNow;
		NpgsqlCommand claim = fixture.DataSource.CreateCommand(
			"UPDATE workflow.instances SET lock_token = @token, locked_until = CURRENT_TIMESTAMP + INTERVAL '5 minutes' WHERE hub = @hub AND instance_id = @instance RETURNING current_execution_created_at");
		DateTime executionCreatedAt;
		await using (claim.ConfigureAwait(false))
		{
			_ = claim.Parameters.AddWithValue("hub", _hub);
			_ = claim.Parameters.AddWithValue("instance", instanceId);
			_ = claim.Parameters.AddWithValue("token", token);
			executionCreatedAt = (DateTime)(await claim.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
		}

		return await CallAsync(
			$"""
			CALL workflow.sp_checkpoint_workflow(
				p_hub => @hub, p_instance_id => @instance, p_execution_id => '{EXECUTION}', p_execution_created_at => @executionCreatedAt,
				p_lock_token => @token, p_history_sequence_numbers => ARRAY[]::BIGINT[], p_history_payloads => ARRAY[]::TEXT[],
				p_consumed_message_ids => ARRAY[]::UUID[], p_workflow_target_instance_ids => @targets, p_workflow_payloads => @payloads,
				p_workflow_available_ats => @availableAts, p_workflow_bootstrap_execution_ids => @executions,
				p_workflow_bootstrap_execution_created_ats => @availableAts, p_workflow_bootstrap_names => @names,
				p_workflow_bootstrap_versions => @versions, p_workflow_revives_terminal_instance => @revives,
				p_timer_target_instance_ids => ARRAY[]::TEXT[], p_timer_payloads => ARRAY[]::TEXT[], p_timer_available_ats => ARRAY[]::TIMESTAMPTZ[],
				p_step_payloads => ARRAY[]::TEXT[], p_step_available_ats => ARRAY[]::TIMESTAMPTZ[], p_name => 'Name', p_version => '1.0',
				p_run_status => 'Running', p_input => NULL, p_output => NULL, p_custom_status => NULL, p_failure_details => NULL, p_tags => NULL,
				p_parent_instance_id => NULL, p_parent_execution_id => NULL, p_parent_task_scheduled_id => NULL, p_scheduled_start_time => NULL,
				p_completed_time => NULL, p_size_bytes => 0, p_compressed_size_bytes => 0, p_generation => 1{Tail(deferred)})
			""",
			cancellationToken,
			("instance", instanceId),
			("token", token),
			("executionCreatedAt", executionCreatedAt),
			("targets", children),
			("payloads", children.Select(static _ => "start").ToArray()),
			("availableAts", children.Select(_ => now).ToArray()),
			("executions", children.Select(child => $"{child}-exec").ToArray()),
			("names", children.Select(static _ => "Name").ToArray()),
			("versions", children.Select(static _ => "1.0").ToArray()),
			("revives", children.Select(static _ => false).ToArray())).ConfigureAwait(false);
	}

	/// <summary>Runs a <c>CALL</c> and returns its last result column, the change payloads, or <see langword="null"/> when that column is NULL.</summary>
	private async Task<string[]?> CallAsync(string sql, CancellationToken cancellationToken, params (string Name, object? Value)[] parameters)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			foreach ((string name, object? value) in parameters)
			{
				_ = command.Parameters.AddWithValue(name, value ?? DBNull.Value);
			}

			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				Assert.True(await reader.ReadAsync(cancellationToken).ConfigureAwait(false));
				int column = reader.FieldCount - 1;
				if (await reader.IsDBNullAsync(column, cancellationToken).ConfigureAwait(false))
				{
					return null;
				}

				return await reader.GetFieldValueAsync<string[]>(column, cancellationToken).ConfigureAwait(false);
			}
		}
	}

	/// <summary>Inserts one step message for the instance, claims it without a signal and returns its id and fencing token.</summary>
	private async Task<(Guid Message, Guid Token)> ClaimStepSilentlyAsync(CancellationToken cancellationToken)
	{
		await InsertStepAsync(cancellationToken).ConfigureAwait(false);
		NpgsqlCommand command = fixture.DataSource.CreateCommand(
			"SELECT message_id, lock_token FROM workflow.fn_claim_step(p_hub => @hub, p_locked_by => 'worker', p_lease_duration => INTERVAL '1 minute', p_signal => FALSE)");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				Assert.True(await reader.ReadAsync(cancellationToken).ConfigureAwait(false));
				return (reader.GetGuid(0), reader.GetGuid(1));
			}
		}
	}

	private Task InsertStepAsync(CancellationToken cancellationToken) => ExecuteAsync(
		$"INSERT INTO workflow.step_messages (hub, instance_id, execution_id, payload) VALUES (@hub, '{INSTANCE}', '{EXECUTION}', 'step')",
		cancellationToken);

	private Task InsertApprovalAsync(CancellationToken cancellationToken) => ExecuteAsync(
		$"""
		INSERT INTO workflow.approvals (hub, approval_id, instance_id, execution_id, task_scheduled_id, group_name, description, requested_at, expires_at)
		VALUES (@hub, 'approval', '{INSTANCE}', '{EXECUTION}', 1, 'group', 'description', CURRENT_TIMESTAMP, CURRENT_TIMESTAMP + INTERVAL '1 hour')
		""",
		cancellationToken);

	private Task EnsurePartitionsAsync(CancellationToken cancellationToken) => ExecuteAsync("CALL workflow.sp_ensure_partitions()", cancellationToken);

	private async Task ExecuteAsync(string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			if (sql.Contains("@hub", StringComparison.Ordinal))
			{
				_ = command.Parameters.AddWithValue("hub", _hub);
			}

			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task<string> PayloadAsync(string instanceId, string executionId, string kind, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT workflow.fn_change_payload(@instance, @execution, @kind)");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("instance", instanceId);
			_ = command.Parameters.AddWithValue("execution", executionId);
			_ = command.Parameters.AddWithValue("kind", kind);
			return (string)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
		}
	}

	private async Task<string[]> ReadStringsAsync(string sql, string value, CancellationToken cancellationToken)
	{
		List<string> rows = [];
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("value", value);
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					rows.Add(reader.GetString(0));
				}
			}
		}

		return [.. rows];
	}

	/// <summary>
	/// A raw connection that listens on the hub's change channel and on both work channels. <see cref="DrainAsync"/> sends a
	/// sentinel on the change channel and reads until it arrives: every notification committed before it has arrived by then.
	/// </summary>
	private sealed class SignalListener : IAsyncDisposable
	{
		private const string SENTINEL = "sentinel";

		private readonly NpgsqlConnection _connection;

		private readonly NpgsqlDataSource _writer;

		private readonly string _changeChannel;

		private readonly Dictionary<string, string> _kinds;

		private readonly List<string> _signals = [];

		private bool _sentinelSeen;

		private SignalListener(NpgsqlConnection connection, NpgsqlDataSource writer, string changeChannel, Dictionary<string, string> kinds)
		{
			_connection = connection;
			_writer = writer;
			_changeChannel = changeChannel;
			_kinds = kinds;
			_connection.Notification += OnNotification;
		}

		public static async Task<SignalListener> StartAsync(PostgreSqlContainerFixture fixture, string hub, CancellationToken cancellationToken)
		{
			NpgsqlCommand names = fixture.DataSource.CreateCommand(
				"SELECT workflow.fn_change_channel(@hub), workflow.fn_notify_channel(@hub, FALSE), workflow.fn_notify_channel(@hub, TRUE)");
			Dictionary<string, string> kinds = [];
			await using (names.ConfigureAwait(false))
			{
				_ = names.Parameters.AddWithValue("hub", hub);
				NpgsqlDataReader reader = await names.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					Assert.True(await reader.ReadAsync(cancellationToken).ConfigureAwait(false));
					kinds[reader.GetString(0)] = "change";
					kinds[reader.GetString(1)] = "work";
					kinds[reader.GetString(2)] = "work";
				}
			}

			NpgsqlConnection connection = new(fixture.ConnectionString);
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
			foreach (string channel in kinds.Keys)
			{
				NpgsqlCommand listen = connection.CreateCommand();
				await using (listen.ConfigureAwait(false))
				{
					listen.CommandText = $"LISTEN \"{channel.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
					_ = await listen.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
				}
			}

			return new SignalListener(connection, fixture.DataSource, kinds.Single(static pair => pair.Value == "change").Key, kinds);
		}

		/// <summary>Reads what arrived since the last call, as <c>kind:payload</c> sorted ordinally, up to a sentinel sent now.</summary>
		public async Task<string[]> DrainAsync(CancellationToken cancellationToken)
		{
			NpgsqlCommand sentinel = _writer.CreateCommand("SELECT pg_notify(@channel, @payload)");
			await using (sentinel.ConfigureAwait(false))
			{
				_ = sentinel.Parameters.AddWithValue("channel", _changeChannel);
				_ = sentinel.Parameters.AddWithValue("payload", SENTINEL);
				_ = await sentinel.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}

			using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			timeout.CancelAfter(_wait);
			while (!Volatile.Read(ref _sentinelSeen))
			{
				await _connection.WaitAsync(timeout.Token).ConfigureAwait(false);
			}

			Volatile.Write(ref _sentinelSeen, false);
			string[] seen = [.. _signals.Order(StringComparer.Ordinal)];
			_signals.Clear();
			return seen;
		}

		public async ValueTask DisposeAsync()
		{
			_connection.Notification -= OnNotification;
			await _connection.DisposeAsync().ConfigureAwait(false);
		}

		private void OnNotification(object sender, NpgsqlNotificationEventArgs e)
		{
			if (e.Channel == _changeChannel && e.Payload == SENTINEL)
			{
				Volatile.Write(ref _sentinelSeen, true);
				return;
			}

			_signals.Add($"{_kinds[e.Channel]}:{e.Payload}");
		}
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <content>
/// The routines that remove steps and give their places away: completing a step, replacing an instance, and purging or
/// cleaning up instances. The expectations are those of the XML documentation of <c>IWorkflowLimitStore</c> and of the
/// in-memory store, which admits the next waiting step as soon as one is removed, and the row lock order of the script.
/// </content>
public sealed partial class PostgreSqlLimitRoutineTests
{
	[Fact]
	public async Task CompletingAStep_AdmitsTheNextWaitingStepOfItsLimit()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetLimitAsync("api", "1").ConfigureAwait(true);
		await CreateInstanceAsync("instance").ConfigureAwait(true);
		await QueueStepsAsync(new("first", "api"), new("second", "api"), new("third", "api")).ConfigureAwait(true);

		await ExecuteAsync(await CompletionAsync("first").ConfigureAwait(true)).ConfigureAwait(true);

		Assert.Equal(["second"], await AdmittedAsync().ConfigureAwait(true));
		Assert.Equal(["third"], await WaitingAsync().ConfigureAwait(true));
	}

	[Fact]
	public async Task CompletingAStep_AdmitsTheNextWaitingStepUnderItsCap()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetDefaultCapAsync(1).ConfigureAwait(true);
		await CreateInstanceAsync("instance").ConfigureAwait(true);
		await QueueStepsAsync(new("a-1", Tenant: "a"), new("a-2", Tenant: "a"), new("b-1", Tenant: "b"), new("b-2", Tenant: "b")).ConfigureAwait(true);

		await ExecuteAsync(await CompletionAsync("a-1").ConfigureAwait(true)).ConfigureAwait(true);

		Assert.Equal(["a-2", "b-1"], await AdmittedAsync().ConfigureAwait(true));
		Assert.Equal(["b-2"], await WaitingAsync().ConfigureAwait(true));
	}

	/// <summary>A replacement discards the steps of the instance, and their places go to the steps of others.</summary>
	[Fact]
	public async Task ReplacingAnInstance_FreesThePlacesOfItsSteps()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetLimitAsync("api", "1").ConfigureAwait(true);
		await SetDefaultCapAsync(1).ConfigureAwait(true);
		await CreateInstanceAsync("instance").ConfigureAwait(true);
		await QueueStepsAsync(new("old-limit", "api"), new("old-cap", Tenant: "a"), new("old-waiting", "api")).ConfigureAwait(true);
		await QueueStepsForAsync("other", new("next-limit", "api"), new("next-cap", Tenant: "a")).ConfigureAwait(true);
		await FinishInstanceAsync("instance").ConfigureAwait(true);

		await ExecuteAsync(ReplacementOf("instance")).ConfigureAwait(true);

		Assert.Equal(["next-cap", "next-limit"], await AdmittedAsync().ConfigureAwait(true));
		Assert.Empty(await WaitingAsync().ConfigureAwait(true));
	}

	/// <summary>The steps a purge removes, waiting or admitted, leave their places to the steps of other instances.</summary>
	[Theory]
	[InlineData("purge")]
	[InlineData("purge-named")]
	[InlineData("partition")]
	[InlineData("headless")]
	public async Task RemovingAnInstance_FreesThePlacesOfItsSteps(string removal)
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetLimitAsync("api", "1").ConfigureAwait(true);
		await SetDefaultCapAsync(1).ConfigureAwait(true);
		await CreateInstanceAsync("instance").ConfigureAwait(true);
		await QueueStepsAsync(new("old-limit", "api"), new("old-cap", Tenant: "a"), new("old-waiting", "api")).ConfigureAwait(true);
		await QueueStepsForAsync("other", new("next-limit", "api"), new("next-cap", Tenant: "a")).ConfigureAwait(true);

		await ExecuteAsync(await RemovalAsync(removal).ConfigureAwait(true)).ConfigureAwait(true);

		Assert.Equal(["next-cap", "next-limit"], await AdmittedAsync().ConfigureAwait(true));
		Assert.Empty(await WaitingAsync().ConfigureAwait(true));
	}

	/// <summary>A partition is a time range that every hub shares, so one purge gives places away in several of them.</summary>
	[Fact]
	public async Task APartitionPurge_FreesThePlacesOfEveryHubItReaches()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		string[] hubs = [$"{_hub}-b", $"{_hub}-a"];
		foreach (string hub in hubs)
		{
			await ExecuteAsync($"""
				CALL workflow.sp_set_limit('{hub}', 'api', 1, NULL, NULL, 1);
				CALL workflow.sp_create_workflow('{hub}', 'instance', 'execution', CURRENT_TIMESTAMP, 'Name', '1.0', 'start', NULL, NULL, NULL);
				CALL workflow.sp_queue_steps('{hub}', 'instance', 'execution', ARRAY['removed'], NULL, ARRAY['api'], NULL, NULL, NULL);
				CALL workflow.sp_queue_steps('{hub}', 'other', 'execution', ARRAY['next'], NULL, ARRAY['api'], NULL, NULL, NULL);
				UPDATE workflow.instances SET run_status = 'Completed', visible_at = NULL, pending_at = NULL,
					current_execution_created_at = '2001-07-05+00' WHERE hub = '{hub}';
				""").ConfigureAwait(true);
		}

		await ExecuteAsync("CALL workflow.sp_purge_partition_instances('2001-07-01+00', '2001-08-01+00', 100)").ConfigureAwait(true);

		Assert.Equal(
			[$"{_hub}-a|next|f", $"{_hub}-b|next|f"],
			await ReadAsync($"""
				SELECT format('%s|%s|%s', hub, payload, visible_at = 'infinity')
				FROM workflow.step_messages WHERE hub IN ('{hubs[0]}', '{hubs[1]}') ORDER BY hub COLLATE "C"
				""").ConfigureAwait(true));
	}

	/// <summary>A purge sends no change payloads, so it wakes the step workers itself for the steps it admits.</summary>
	[Theory]
	[InlineData("purge")]
	[InlineData("partition")]
	[InlineData("headless")]
	public async Task APurgeThatAdmitsAStep_SignalsTheStepWorkers(string removal)
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetLimitAsync("api", "1").ConfigureAwait(true);
		await CreateInstanceAsync("instance").ConfigureAwait(true);
		await QueueStepsAsync(new Step("removed", "api")).ConfigureAwait(true);
		await QueueStepsForAsync("other", new Step("next", "api")).ConfigureAwait(true);

		string[] signals = await StepSignalsOfAsync(await RemovalAsync(removal).ConfigureAwait(true)).ConfigureAwait(true);

		Assert.Equal([""], signals);
	}

	/// <summary>
	/// A call that removes a step waits for the key while it holds no step row, so that it cannot cross a call that holds the
	/// key and goes on to the steps.
	/// </summary>
	[Theory]
	[InlineData("complete")]
	[InlineData("replace")]
	[InlineData("purge")]
	[InlineData("purge-named")]
	[InlineData("partition")]
	[InlineData("headless")]
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The text is a fixed literal with a generated hub name.")]
	public async Task ARemovalOfAStep_TakesItsKeyBeforeItsRow(string kind)
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetLimitAsync("api", "1").ConfigureAwait(true);
		await CreateInstanceAsync("instance").ConfigureAwait(true);
		await QueueStepsAsync(new Step("running", "api")).ConfigureAwait(true);
		string removal = await RemovalAsync(kind, "running").ConfigureAwait(true);

		Task? call = null;
		await WhileHeldAsync(
			$"SELECT 1 FROM workflow.limit_keys WHERE hub = '{_hub}' FOR UPDATE",
			async holder =>
			{
				call = ExecuteAsync(removal);
				await WaitUntilBlockedByAsync(holder.ProcessID, call).ConfigureAwait(false);

				NpgsqlCommand probe = new($"SELECT 1 FROM workflow.step_messages WHERE hub = '{_hub}' AND payload = 'running' FOR UPDATE NOWAIT", holder);
				await using (probe.ConfigureAwait(false))
				{
					Assert.Equal(1, await probe.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
				}
			}).ConfigureAwait(true);

		await call!.ConfigureAwait(true);
		Assert.Empty(await AdmittedAsync().ConfigureAwait(true));
	}

	/// <summary>
	/// The hub row is before the instance rows in the lock order, so a removal that may give places away waits for a change
	/// of a limit while it holds no instance row.
	/// </summary>
	[Theory]
	[InlineData("purge", "instance")]
	[InlineData("purge-named", "instance")]
	[InlineData("partition", "instance")]
	[InlineData("headless", "instance")]
	[InlineData("cleanup", "@counter@key")]
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The text is a fixed literal with a generated hub name.")]
	public async Task ARemovalOfInstances_TakesTheHubRowBeforeAnInstanceRow(string kind, string instanceId)
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetLimitAsync("api", "1").ConfigureAwait(true);
		await CreateInstanceAsync(instanceId).ConfigureAwait(true);
		string removal = await RemovalAsync(kind).ConfigureAwait(true);

		Task? call = null;
		await WhileHeldAsync(
			$"SELECT 1 FROM workflow.hubs WHERE name = '{_hub}' FOR UPDATE",
			async holder =>
			{
				call = ExecuteAsync(removal);
				await WaitUntilBlockedByAsync(holder.ProcessID, call).ConfigureAwait(false);

				NpgsqlCommand probe = new($"SELECT 1 FROM workflow.instances WHERE hub = '{_hub}' AND instance_id = '{instanceId}' FOR UPDATE NOWAIT", holder);
				await using (probe.ConfigureAwait(false))
				{
					Assert.Equal(1, await probe.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
				}
			}).ConfigureAwait(true);

		await call!.ConfigureAwait(true);
		Assert.Empty(await ReadAsync($"SELECT instance_id FROM workflow.instances WHERE hub = '{_hub}'").ConfigureAwait(true));
	}

	/// <summary>A purge in a hub with no limit, cap or weighted order has nothing to admit, and takes no further lock.</summary>
	[Theory]
	[InlineData("purge")]
	[InlineData("purge-named")]
	[InlineData("partition")]
	[InlineData("headless")]
	public async Task APurgeInAHubNothingBounds_DoesNotTakeTheHubRow(string kind)
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await CreateInstanceAsync("instance").ConfigureAwait(true);
		await QueueStepsAsync(new Step("plain")).ConfigureAwait(true);
		string removal = await RemovalAsync(kind).ConfigureAwait(true);

		await WhileHeldAsync(
			$"SELECT 1 FROM workflow.hubs WHERE name = '{_hub}' FOR UPDATE",
			() => ExecuteAsync($"SET LOCAL lock_timeout = '200ms'; {removal}")).ConfigureAwait(true);

		Assert.Empty(await AdmittedAsync().ConfigureAwait(true));
	}

	/// <summary>A completion that admits takes the hub row, so that it and a change of a limit run one at a time.</summary>
	[Fact]
	public async Task CompletingALimitedStep_WaitsForAChangeOfALimit()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetLimitAsync("api", "1").ConfigureAwait(true);
		await CreateInstanceAsync("instance").ConfigureAwait(true);
		await QueueStepsAsync(new Step("running", "api")).ConfigureAwait(true);
		string completion = await CompletionAsync("running").ConfigureAwait(true);

		await WhileHeldAsync(
			$"SELECT 1 FROM workflow.hubs WHERE name = '{_hub}' FOR UPDATE",
			async () =>
			{
				PostgresException blocked = await Assert.ThrowsAsync<PostgresException>(
					() => ExecuteAsync($"SET LOCAL lock_timeout = '200ms'; {completion}")).ConfigureAwait(false);
				Assert.Equal(PostgresErrorCodes.LockNotAvailable, blocked.SqlState);
			}).ConfigureAwait(true);
	}

	/// <summary>A step with no limit in a hub without caps has nothing to admit, and completing it takes no further lock.</summary>
	[Fact]
	public async Task CompletingAStepNothingBounds_DoesNotTakeTheHubRow()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await CreateInstanceAsync("instance").ConfigureAwait(true);
		await QueueStepsAsync(new Step("plain")).ConfigureAwait(true);
		string completion = await CompletionAsync("plain").ConfigureAwait(true);

		await WhileHeldAsync(
			$"SELECT 1 FROM workflow.hubs WHERE name = '{_hub}' FOR UPDATE",
			() => ExecuteAsync($"SET LOCAL lock_timeout = '200ms'; {completion}")).ConfigureAwait(true);

		Assert.Empty(await AdmittedAsync().ConfigureAwait(true));
	}

	/// <summary>
	/// A caller that sends the signals after its commit wakes the channel of the response target, which is the one step
	/// workers wait on unless the target is an entity. Only then does the completion signal them itself.
	/// </summary>
	[Theory]
	[InlineData("instance", false)]
	[InlineData("@counter@key", true)]
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The text is a fixed literal with a generated hub name.")]
	public async Task ACompletionThatAdmitsAStep_SignalsTheStepWorkersTheResponseDoesNotWake(string target, bool isSignaled)
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetLimitAsync("api", "1").ConfigureAwait(true);
		await CreateInstanceAsync("instance").ConfigureAwait(true);
		await QueueStepsAsync(new("first", "api"), new("second", "api")).ConfigureAwait(true);
		string completion = await CompletionAsync("first", target, ", p_change_payloads => ARRAY[]::TEXT[]").ConfigureAwait(true);

		string[] signals = await StepSignalsOfAsync(completion).ConfigureAwait(true);

		Assert.Equal(isSignaled ? [""] : [], signals);
	}

	/// <summary>Runs a statement and returns what it sent on the channel the step workers of the hub wait on.</summary>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The text is a fixed literal with a generated hub name.")]
	private async Task<string[]> StepSignalsOfAsync(string statement)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string channel = Assert.Single(await ReadAsync($"SELECT workflow.fn_notify_channel('{_hub}', FALSE)").ConfigureAwait(false));

		List<string> signals = [];
		NpgsqlConnection listener = await _database!.OpenConnectionAsync(ct).ConfigureAwait(false);
		await using (listener.ConfigureAwait(false))
		{
			listener.Notification += (_, e) => signals.Add(e.Payload);
			NpgsqlCommand listen = new($"LISTEN \"{channel}\"", listener);
			await using (listen.ConfigureAwait(false))
			{
				_ = await listen.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
			}

			await ExecuteAsync(statement).ConfigureAwait(false);
			await ExecuteAsync($"SELECT pg_notify('{channel}', 'sentinel')").ConfigureAwait(false);
			while (!signals.Contains("sentinel"))
			{
				_ = await listener.WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(false);
			}
		}

		return [.. signals.TakeWhile(signal => signal != "sentinel")];
	}

	/// <summary>
	/// Makes the instance ready for one way of removing a step and returns the call that does it: a completion or a
	/// replacement of the named step's instance, a purge over a range or by id, a partition purge, a delete of an instance
	/// whose execution is gone, or the cleanup of an empty entity.
	/// </summary>
	private async Task<string> RemovalAsync(string kind, string payload = "")
	{
		switch (kind)
		{
			case "complete":
				return await CompletionAsync(payload).ConfigureAwait(false);
			case "replace":
				await FinishInstanceAsync("instance").ConfigureAwait(false);
				return ReplacementOf("instance");
			case "purge":
				await FinishInstanceAsync("instance").ConfigureAwait(false);
				return $"CALL workflow.sp_purge_instances('{_hub}', TIMESTAMPTZ '2000-01-01')";
			case "purge-named":
				await FinishInstanceAsync("instance").ConfigureAwait(false);
				return $"CALL workflow.sp_purge_instances('{_hub}', TIMESTAMPTZ '2000-01-01', p_instance_ids => ARRAY['instance'])";
			case "partition":
				await FinishInstanceAsync("instance").ConfigureAwait(false);
				await ExecuteAsync($"UPDATE workflow.instances SET current_execution_created_at = '2001-06-05+00' WHERE hub = '{_hub}'").ConfigureAwait(false);
				return "CALL workflow.sp_purge_partition_instances('2001-06-01+00', '2001-07-01+00', 100)";
			case "headless":
				await ExecuteAsync($"DELETE FROM workflow.executions WHERE hub = '{_hub}'").ConfigureAwait(false);
				return "CALL workflow.sp_delete_headless_instances(NULL, 0, TRUE)";
			case "cleanup":
				// The start message would keep the entity in use.
				await ExecuteAsync($"DELETE FROM workflow.messages WHERE hub = '{_hub}'").ConfigureAwait(false);
				return $"CALL workflow.sp_apply_entity_cleanup('{_hub}')";
			default:
				throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown removal.");
		}
	}

	/// <summary>Leases the step, as a claim of it would, and returns the call that completes it.</summary>
	private async Task<string> CompletionAsync(string payload, string target = "instance", string arguments = "")
	{
		string leased = Assert.Single(await ReadAsync($"""
			UPDATE workflow.step_messages SET lock_token = gen_random_uuid(), locked_until = CURRENT_TIMESTAMP + INTERVAL '5 minutes'
			WHERE hub = '{_hub}' AND payload = '{payload}' RETURNING message_id || ' ' || lock_token
			""").ConfigureAwait(false));
		string[] ids = leased.Split(' ');
		return $"CALL workflow.sp_complete_step('{_hub}', '{ids[0]}', '{ids[1]}', '{target}', 'response'{arguments})";
	}

	private Task FinishInstanceAsync(string instanceId)
		=> ExecuteAsync($"UPDATE workflow.instances SET run_status = 'Completed', visible_at = NULL, pending_at = NULL WHERE hub = '{_hub}' AND instance_id = '{instanceId}'");

	private string ReplacementOf(string instanceId)
		=> $"CALL workflow.sp_create_workflow('{_hub}', '{instanceId}', 'replacement', CURRENT_TIMESTAMP, 'Name', '1.0', 'start', NULL, NULL, ARRAY['Completed'])";

	private async Task WaitUntilBlockedByAsync(int processId, Task call)
	{
		string query = $"SELECT count(*)::TEXT FROM pg_stat_activity WHERE {processId.ToString(CultureInfo.InvariantCulture)} = ANY(pg_blocking_pids(pid))";
		DateTime deadline = DateTime.UtcNow.AddSeconds(30);
		while (Assert.Single(await ReadAsync(query).ConfigureAwait(false)) == "0")
		{
			Assert.False(call.IsCompleted, "The call finished without waiting for the held row.");
			Assert.True(DateTime.UtcNow < deadline, "The call did not wait for the held row in time.");
			await Task.Delay(20, TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}
}

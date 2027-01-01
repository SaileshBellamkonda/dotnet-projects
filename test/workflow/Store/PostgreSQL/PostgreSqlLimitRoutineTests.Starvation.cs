// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <content>
/// A change of a limit, of the fairness settings or keys, or of a whole hub must not wait for as long as the hub has
/// traffic. The traffic here is a relay: the next call asks for its locks before the one that holds them commits, so that
/// unless a waiting change holds new calls back, the hub is never free. PostgreSQL grants a new <c>FOR KEY SHARE</c> past
/// a waiting <c>FOR UPDATE</c>, so the lock on the hub row cannot do that alone.
/// </content>
public sealed partial class PostgreSqlLimitRoutineTests
{
	/// <summary>A call that queues, releases or admits steps.</summary>
	private const string STEP_CALL = "CALL workflow.sp_admit_waiting_steps('@hub', 0)";

	/// <summary>The first statement of a call that writes rows of a hub and touches no step, such as a send.</summary>
	private const string WRITER_CALL = "CALL workflow.sp_lock_hub('@hub')";

	/// <summary>The first statement of a call that queues, releases or admits steps.</summary>
	private const string STEP_LOCK_CALL = "CALL workflow.sp_lock_step_hub('@hub')";

	[Theory]
	[InlineData("CALL workflow.sp_set_limit('@hub', 'api', 2, NULL, NULL, 1)", STEP_CALL)]
	[InlineData("CALL workflow.sp_delete_limit('@hub', 'api')", STEP_CALL)]
	[InlineData("CALL workflow.sp_set_fairness_settings('@hub', TRUE, 1, 2)", STEP_CALL)]
	[InlineData("CALL workflow.sp_set_fairness_key('@hub', 'a', 3, 1)", STEP_CALL)]
	[InlineData("CALL workflow.sp_delete_fairness_key('@hub', 'a')", STEP_CALL)]
	[InlineData("CALL workflow.sp_delete_hub('@hub')", STEP_CALL)]
	[InlineData("CALL workflow.sp_delete_hub('@hub')", WRITER_CALL)]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Each held call is disposed in the relay, and the last one in the finally block.")]
	public async Task AChange_IsNotStarvedByCallsThatOverlapWithoutAGap(string change, string traffic)
	{
		ArgumentNullException.ThrowIfNull(change);
		await UseDatabaseAsync().ConfigureAwait(true);
		CancellationToken ct = TestContext.Current.CancellationToken;
		_ = await CallAsync($"CALL workflow.sp_set_limit('{_hub}', 'api', 1, NULL, NULL, 1)").ConfigureAwait(true);
		_ = await CallAsync($"CALL workflow.sp_set_fairness_key('{_hub}', 'a', 2, NULL)").ConfigureAwait(true);
		bool isDelete = change.Contains("sp_delete_hub", StringComparison.Ordinal);
		bool isRefused = false;

		HeldCall? held = await HoldAsync(traffic).ConfigureAwait(true);
		Task changed = Task.CompletedTask;
		try
		{
			changed = ExecuteAsync($"SET LOCAL lock_timeout = '20s'; {OfHub(change)}");
			await WaitUntilBlockedAsync(changed).ConfigureAwait(true);

			for (int round = 0; round < 3 && held is not null && !changed.IsCompleted; round++)
			{
				Task<HeldCall> next = HoldAsync(traffic);
				// A call that passes the waiting change has its locks at once.
				_ = await Task.WhenAny(next, Task.Delay(500, ct)).ConfigureAwait(true);
				await held.DisposeAsync().ConfigureAwait(true);
				held = null;
				try
				{
					held = await next.ConfigureAwait(true);
				}
				catch (PostgresException exception) when (string.Equals(exception.SqlState, "DT003", StringComparison.Ordinal))
				{
					// It waited for the deletion of its hub, so it writes nothing under the name.
					isRefused = true;
				}

				_ = await Task.WhenAny(changed, Task.Delay(2000, ct)).ConfigureAwait(true);
			}

			Assert.True(changed.IsCompletedSuccessfully, "The change waited for as long as calls overlapped.");
			Assert.Equal(isDelete, isRefused);
		}
		finally
		{
			if (held is not null)
			{
				await held.DisposeAsync().ConfigureAwait(true);
			}

			await changed.ConfigureAwait(true);
		}
	}

	/// <summary>A send, a log append or a heartbeat queues no step, so a change of limits does not wait for it.</summary>
	[Fact]
	public async Task AChangeOfALimit_DoesNotWaitForACallThatQueuesNoStep()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await ExecuteAsync($"CALL workflow.sp_ensure_hub('{_hub}')").ConfigureAwait(true);

		HeldCall held = await HoldAsync(WRITER_CALL).ConfigureAwait(true);
		await using (held.ConfigureAwait(true))
		{
			await ExecuteAsync($"SET LOCAL lock_timeout = '2s'; CALL workflow.sp_set_limit('{_hub}', 'api', 1, NULL, NULL, 1)").ConfigureAwait(true);
		}

		Assert.Equal(["api"], await ReadAsync($"SELECT name FROM workflow.limits WHERE hub = '{_hub}'").ConfigureAwait(true));
	}

	/// <summary>While a change waits or runs, a claim neither waits for it nor refills the rates.</summary>
	[Fact]
	public async Task AClaim_WaitsForNoChange_AndLeavesTheRefillToALaterOne()
	{
		await UseDatabaseAsync().ConfigureAwait(true);
		await SetRateAsync(burst: 1).ConfigureAwait(true);
		await QueueDueUnderRateAsync("rated").ConfigureAwait(true);
		await QueueStepsAsync(new Step("plain")).ConfigureAwait(true);
		string claim = $"SET LOCAL lock_timeout = '200ms'; SELECT payload FROM workflow.fn_claim_step('{_hub}', 'worker', INTERVAL '1 minute')";

		HeldCall held = await HoldAsync(STEP_LOCK_CALL).ConfigureAwait(true);
		Task changed = Task.CompletedTask;
		try
		{
			changed = ExecuteAsync($"SET LOCAL lock_timeout = '20s'; CALL workflow.sp_set_limit('{_hub}', 'other', 1, NULL, NULL, 1)");
			await WaitUntilBlockedAsync(changed).ConfigureAwait(true);

			Assert.Equal(["plain"], await ReadAsync(claim).ConfigureAwait(true));
			Assert.Equal(["rated"], await WaitingAsync().ConfigureAwait(true));
		}
		finally
		{
			await held.DisposeAsync().ConfigureAwait(true);
			await changed.ConfigureAwait(true);
		}

		Assert.Equal(["rated"], await ReadAsync(claim).ConfigureAwait(true));
	}

	private string OfHub(string sql) => sql.Replace("@hub", _hub, StringComparison.Ordinal);

	/// <summary>Runs a statement in a transaction of its own and keeps the transaction, and so its locks, open.</summary>
	/// <param name="sql">The statement, with <c>@hub</c> for the hub of the test.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the open call once the statement has run.</returns>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The text is a fixed literal with a generated hub name.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned call owns the connection and the transaction.")]
	private async Task<HeldCall> HoldAsync(string sql)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		NpgsqlConnection connection = await _database!.OpenConnectionAsync(ct).ConfigureAwait(false);
		try
		{
			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
			NpgsqlCommand command = new(OfHub(sql), connection, transaction);
			await using (command.ConfigureAwait(false))
			{
				_ = await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
			}

			return new HeldCall(connection, transaction);
		}
		catch
		{
			await connection.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>Waits until a statement that names the hub of the test waits for a lock.</summary>
	private async Task WaitUntilBlockedAsync(Task waiting)
	{
		string blocked = $"SELECT count(*)::TEXT FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock' AND strpos(query, '{_hub}') > 0";
		long deadline = Environment.TickCount64 + 10_000;
		while (string.Equals((await ReadAsync(blocked).ConfigureAwait(false))[0], "0", StringComparison.Ordinal))
		{
			Assert.False(waiting.IsCompleted, "The change did not wait for the call that holds the hub.");
			Assert.True(Environment.TickCount64 < deadline, "The change never waited for a lock.");
			await Task.Delay(10, TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>A call whose transaction is still open. Disposing it commits.</summary>
	private sealed class HeldCall(NpgsqlConnection connection, NpgsqlTransaction transaction) : IAsyncDisposable
	{
		public async ValueTask DisposeAsync()
		{
			await using (connection.ConfigureAwait(false))
			{
				await using (transaction.ConfigureAwait(false))
				{
					await transaction.CommitAsync().ConfigureAwait(false);
				}
			}
		}
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

using NpgsqlTypes;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlLimitStressTests
{
	/// <summary>Queues steps as the end of a checkpoint does, some under a limit and some due a little later.</summary>
	private Task QueueAsync(string instanceId, CancellationToken cancellationToken)
		=> RepeatAsync("queue", () => !_isDraining, async () =>
		{
			if (_backlog >= BACKLOG_BOUND)
			{
				await Task.Delay(5, cancellationToken).ConfigureAwait(false);
				return;
			}

			int count = Random.Shared.Next(1, 7);
			string?[] limitNames = new string?[count];
			DateTime?[] availableAts = new DateTime?[count];
			short[] priorities = new short[count];
			string[] keys = new string[count];
			for (int index = 0; index < count; index++)
			{
				limitNames[index] = Random.Shared.Next(4) switch
				{
					0 => SHARED_LIMIT,
					1 => RATED_LIMIT,
					_ => null,
				};
				availableAts[index] = Random.Shared.Next(8) == 0 ? DateTime.UtcNow.AddMilliseconds(Random.Shared.Next(10, 200)) : null;
				priorities[index] = (short)Random.Shared.Next(1, 4);
				keys[index] = _keys[Random.Shared.Next(_keys.Length)];
			}

			NpgsqlConnection connection = await _dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
			await using (connection.ConfigureAwait(false))
			{
				NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
				await using (transaction.ConfigureAwait(false))
				{
					NpgsqlCommand hubLock = new($"CALL workflow.sp_lock_step_hub('{HUB}')", connection, transaction);
					await using (hubLock.ConfigureAwait(false))
					{
						_ = await hubLock.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
					}

					NpgsqlCommand command = new(
						$"CALL workflow.sp_queue_steps('{HUB}', @instance, 'execution', @payloads, @available, @limits, NULL, @priorities, @keys, NULL)",
						connection,
						transaction);
					await using (command.ConfigureAwait(false))
					{
						_ = command.Parameters.AddWithValue("instance", instanceId);
						_ = command.Parameters.AddWithValue("payloads", Enumerable.Repeat("step", count).ToArray());
						_ = command.Parameters.AddWithValue("available", NpgsqlDbType.Array | NpgsqlDbType.TimestampTz, availableAts);
						_ = command.Parameters.AddWithValue("limits", NpgsqlDbType.Array | NpgsqlDbType.Text, limitNames);
						_ = command.Parameters.AddWithValue("priorities", priorities);
						_ = command.Parameters.AddWithValue("keys", keys);
						Guid[] ids = (Guid[])(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;

						await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
						foreach (Guid id in ids)
						{
							_queued[id] = true;
						}

						Count("step queued", ids.Length);
					}
				}
			}
		});

	/// <summary>Claims steps and completes them, or gives some up at once or for a while.</summary>
	private Task ClaimStepsAsync(PostgreSqlWorkflowStore store, CancellationToken cancellationToken)
		=> RepeatAsync("step", () => !_isFinished, async () =>
		{
			IWorkflowStore engine = store;
			StepClaim? claim = await engine.TryClaimStepAsync(TimeSpan.Zero, cancellationToken).ConfigureAwait(false);
			if (claim is null)
			{
				await Task.Delay(3, cancellationToken).ConfigureAwait(false);
				return;
			}

			Guid id = Guid.Parse(claim.MessageId);
			if (!_held.TryAdd(id, true))
			{
				_violations[claim.MessageId] = $"{claim.MessageId}: claimed while another claimer holds its lease";
			}

			await Task.Delay(Random.Shared.Next(0, 4), cancellationToken).ConfigureAwait(false);

			// Released before the call, after whose commit another claim may have the step.
			_ = _held.TryRemove(id, out _);
			switch (_isDraining ? 0 : Random.Shared.Next(100))
			{
				case >= 92:
					await engine.AbandonStepAsync(claim.MessageId, claim.LockToken, cancellationToken).ConfigureAwait(false);
					Count("step abandoned");
					break;
				case >= 88:
					await engine.AbandonStepAsync(claim.MessageId, claim.LockToken, TimeSpan.FromMilliseconds(Random.Shared.Next(5, 60)), cancellationToken).ConfigureAwait(false);
					Count("step abandoned with delay");
					break;
				default:
					await CompleteAsync(engine, claim, cancellationToken).ConfigureAwait(false);
					break;
			}
		});

	/// <summary>
	/// Lets a short lease expire and renews it late, which succeeds only while no other claim has the step, or walks away.
	/// A step that was renewed must not be claimed again.
	/// </summary>
	private Task RenewLateAsync(PostgreSqlWorkflowStore shortLeases, PostgreSqlWorkflowStore store, CancellationToken cancellationToken)
		=> RepeatAsync("late step", () => !_isFinished, async () =>
		{
			IWorkflowStore engine = store;
			StepClaim? claim = _isDraining
				? null
				: await ((IWorkflowStore)shortLeases).TryClaimStepAsync(TimeSpan.Zero, cancellationToken).ConfigureAwait(false);
			if (claim is null)
			{
				await Task.Delay(20, cancellationToken).ConfigureAwait(false);
				return;
			}

			await Task.Delay(Random.Shared.Next(101, 130), cancellationToken).ConfigureAwait(false);
			if (Random.Shared.Next(4) == 0)
			{
				Count("step left to expire");
				return;
			}

			// Throws LeaseLostException when another claim took the expired step, which is what an expired lease allows.
			_ = await engine.RenewStepLockAsync(claim.MessageId, claim.LockToken, cancellationToken).ConfigureAwait(false);
			Guid id = Guid.Parse(claim.MessageId);
			_ = _held.TryAdd(id, true);
			await Task.Delay(Random.Shared.Next(5, 40), cancellationToken).ConfigureAwait(false);
			_ = _held.TryRemove(id, out _);
			try
			{
				await CompleteAsync(engine, claim, cancellationToken).ConfigureAwait(false);
				Count("lease renewed late");
			}
			catch (LeaseLostException)
			{
				_violations[claim.MessageId] = $"{claim.MessageId}: a renewed lease was taken away";
			}
		});

	private async Task CompleteAsync(IWorkflowStore engine, StepClaim claim, CancellationToken cancellationToken)
	{
		await engine.CompleteStepAsync(
			new StepCompletion
			{
				MessageId = claim.MessageId,
				LockToken = claim.LockToken,
				Response = new WorkflowOutboundMessage { TargetInstanceId = claim.InstanceId, Payload = "completed" },
			},
			cancellationToken).ConfigureAwait(false);
		_ = _completed.AddOrUpdate(Guid.Parse(claim.MessageId), 1, static (_, times) => times + 1);
		Count("step completed");
	}

	private Task BackstopAsync(PostgreSqlWorkflowStore store, CancellationToken cancellationToken)
		=> RepeatAsync("backstop", () => !_isFinished, async () =>
		{
			IWorkflowLimitStore limits = store;
			Count("admitted by the backstop", await limits.AdmitWaitingStepsAsync(cancellationToken).ConfigureAwait(false));
			await Task.Delay(25, cancellationToken).ConfigureAwait(false);
		});

	/// <summary>Changes weights, caps, limits and the order, none above the bound the sampler checks.</summary>
	private Task ChangeAsync(PostgreSqlWorkflowStore store, CancellationToken cancellationToken)
		=> RepeatAsync("change", () => !_isDraining, async () =>
		{
			IWorkflowLimitStore limits = store;
			Stopwatch clock = Stopwatch.StartNew();
			switch (Random.Shared.Next(8))
			{
				case 0:
				case 1:
				case 2:
					_ = await limits.SetFairnessKeyAsync(
						new WorkflowFairnessKey { Key = _keys[Random.Shared.Next(2, _keys.Length)], Weight = Random.Shared.Next(1, 1001) },
						cancellationToken: cancellationToken).ConfigureAwait(false);
					Count("weight changed");
					break;
				case 3:
					_ = await limits.SetFairnessKeyAsync(
						new WorkflowFairnessKey { Key = CAPPED_KEY, MaxRunning = Random.Shared.Next(1, CAPPED_KEY_MAX + 1), Weight = Random.Shared.Next(1, 5) },
						cancellationToken: cancellationToken).ConfigureAwait(false);
					Count("cap changed");
					break;
				case 4:
					_ = await limits.SetLimitAsync(Shared(Random.Shared.Next(1, SHARED_MAX + 1)), cancellationToken: cancellationToken).ConfigureAwait(false);
					Count("limit changed");
					break;
				case 5:
					_ = await limits.SetLimitAsync(Rated(Random.Shared.Next(100, 600)), cancellationToken: cancellationToken).ConfigureAwait(false);
					Count("limit changed");
					break;
				default:
					// On two times in three, so that most of the run is in weighted order.
					_ = await limits.SetFairnessSettingsAsync(
						Settings(Random.Shared.Next(3) > 0, Random.Shared.Next(4, DEFAULT_CAP_MAX + 1)),
						cancellationToken: cancellationToken).ConfigureAwait(false);
					Count("order switched");
					break;
			}

			int elapsed = (int)clock.ElapsedMilliseconds;
			_ = _tally.AddOrUpdate("slowest change in ms", elapsed, (_, slowest) => Math.Max(slowest, elapsed));
			await Task.Delay(60, cancellationToken).ConfigureAwait(false);
		});

	/// <summary>Restores the limits and the order and waits until no step is left.</summary>
	private static async Task<long> DrainAsync(NpgsqlDataSource observer, PostgreSqlWorkflowStore store, CancellationToken cancellationToken)
	{
		IWorkflowLimitStore limits = store;
		_ = await limits.SetLimitAsync(Shared(SHARED_MAX), cancellationToken: cancellationToken).ConfigureAwait(false);
		_ = await limits.SetLimitAsync(Rated(permits: 500), cancellationToken: cancellationToken).ConfigureAwait(false);
		_ = await limits.SetFairnessSettingsAsync(Settings(isEnabled: true, DEFAULT_CAP_MAX), cancellationToken: cancellationToken).ConfigureAwait(false);

		long deadline = Environment.TickCount64 + (DRAIN_SECONDS * 1000);
		long remaining;
		do
		{
			await Task.Delay(100, cancellationToken).ConfigureAwait(false);
			remaining = (long)(await SqlStatements.ReadValueAsync(observer, "SELECT count(*) FROM workflow.step_messages", cancellationToken).ConfigureAwait(false))!;
		}
		while (remaining > 0 && Environment.TickCount64 < deadline);

		return remaining;
	}

	/// <summary>
	/// Reads the admitted steps of every limit and key, the clocks and the claims that wait for a lock while the roles run.
	/// Each read is one statement, so it sees one committed state.
	/// </summary>
	private async Task SampleAsync(NpgsqlDataSource observer, CancellationToken cancellationToken)
	{
		// A claim passes over every row and advisory lock that is taken, but PostgreSQL has waits it cannot pass over. A
		// commit that sends a notification waits on an object lock, the table grows under an extend lock, and autovacuum
		// takes a table for itself while it cuts off its empty end, which it gives up as soon as it sees a waiter. The last
		// is counted apart, by its holder: a wait on a table that any other session holds is a violation.
		// The waits come from pg_locks and are read first. pg_stat_activity copies the statement of a session once but reads
		// its wait when asked, so a claim it shows can be paired with the wait of the completion sent after it. A wait seen
		// before the copy, which began after the start of the claim the copy shows, is a wait of that claim. OFFSET 0 keeps
		// the planner from reading the sessions first.
		const string sql = """
			SELECT 'limit ' || limit_name, count(*) FILTER (WHERE visible_at < 'infinity'), count(*), NULL::TEXT
			FROM workflow.step_messages WHERE limit_name IS NOT NULL GROUP BY limit_name
			UNION ALL
			SELECT 'key ' || fairness_key, count(*) FILTER (WHERE visible_at < 'infinity'), count(*), NULL
			FROM workflow.step_messages GROUP BY fairness_key
			UNION ALL
			SELECT 'clock ' || priority::TEXT, served_tag, 0, NULL FROM workflow.fair_clocks
			UNION ALL
			SELECT 'claim waiting',
				count(*) FILTER (WHERE w.locktype <> 'relation' OR w.is_held_by_other),
				count(*) FILTER (WHERE w.locktype = 'relation' AND NOT w.is_held_by_other),
				string_agg(w.detail, '; ') FILTER (WHERE w.locktype <> 'relation' OR w.is_held_by_other)
			FROM (
				SELECT l.locktype, b.is_held_by_other,
					format('wait_event_type %s, wait_event %s, %s on %s %s, blocked by %s',
						a.wait_event_type, a.wait_event, l.mode, l.locktype, l.relation::regclass, b.blockers) AS detail
				FROM (
					SELECT pid, locktype, mode, relation, waitstart FROM pg_locks
					WHERE NOT granted AND locktype NOT IN ('object', 'extend')
				) AS l
				CROSS JOIN LATERAL (
					SELECT wait_event_type, wait_event FROM pg_stat_activity
					WHERE pid = l.pid AND pid <> pg_backend_pid() AND datname = current_database()
						AND query ILIKE '%fn_claim_step(%' AND query_start <= l.waitstart
					OFFSET 0
				) AS a
				CROSS JOIN LATERAL (
					SELECT COALESCE(bool_or(s.backend_type <> 'autovacuum worker'), FALSE) AS is_held_by_other,
						COALESCE(string_agg(format('%s: %s', s.backend_type, left(s.query, 300)), ' | '), 'no session at the time of the read') AS blockers
					FROM pg_stat_activity AS s
					WHERE s.pid = ANY(pg_blocking_pids(l.pid))
				) AS b
			) AS w
			""";

		Dictionary<string, long> clocks = new(StringComparer.Ordinal);
		while (!_isFinished)
		{
			long backlog = 0;
			NpgsqlCommand command = observer.CreateCommand(sql);
			await using (command.ConfigureAwait(false))
			{
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						string scope = reader.GetString(0);
						long value = reader.GetInt64(1);
						if (scope.StartsWith("clock ", StringComparison.Ordinal))
						{
							ObserveClock(clocks, scope, value);
						}
						else
						{
							bool isPlain = await reader.IsDBNullAsync(3, cancellationToken).ConfigureAwait(false);
							Observe(scope, (int)value, isPlain ? null : reader.GetString(3));
							backlog += scope.StartsWith("key ", StringComparison.Ordinal) ? reader.GetInt64(2) : 0;
							if (scope == "claim waiting" && reader.GetInt64(2) > 0)
							{
								Count("claim waiting on autovacuum", (int)reader.GetInt64(2));
							}
						}
					}
				}
			}

			_backlog = (int)backlog;
			Count("samples");
			await Task.Delay(2, cancellationToken).ConfigureAwait(false);
		}
	}

	private void ObserveClock(Dictionary<string, long> clocks, string scope, long tag)
	{
		long last = clocks.GetValueOrDefault(scope);
		if (tag < last)
		{
			_violations[scope] = $"{scope}: went back from {last} to {tag}";
		}
		else if (tag > last)
		{
			Count("clock moved");
		}

		clocks[scope] = tag;
	}

	private void Observe(string scope, int admitted, string? detail)
	{
		int bound = scope switch
		{
			"limit " + SHARED_LIMIT => SHARED_MAX,
			"limit " + RATED_LIMIT => RATED_MAX,
			"key " + CAPPED_KEY => CAPPED_KEY_MAX,
			"key " => int.MaxValue,
			"claim waiting" => 0,
			_ => DEFAULT_CAP_MAX,
		};

		_ = _peaks.AddOrUpdate(scope, admitted, (_, peak) => Math.Max(peak, admitted));
		if (admitted > bound)
		{
			_violations[scope] = detail is null ? $"{scope}: {admitted}, bound {bound}" : $"{scope}: {admitted}, bound {bound}: {detail}";
		}
	}

	/// <summary>Repeats one role until it is told to stop, recording every error it is not meant to meet.</summary>
	private async Task RepeatAsync(string role, Func<bool> isWanted, Func<Task> action)
	{
		await Task.Yield();
		while (isWanted())
		{
			try
			{
				await action().ConfigureAwait(false);
			}
			catch (LeaseLostException)
			{
				Count("lease lost");
			}
			catch (WorkflowStoreException exception)
			{
				_failures.Enqueue($"{role}: {Describe(exception)}");
			}
			catch (PostgresException exception)
			{
				_failures.Enqueue($"{role}: {Describe(exception)}");
			}
		}
	}

	private static string Describe(Exception exception)
		=> (exception as PostgresException ?? exception.InnerException as PostgresException) is { } postgres
			? $"{postgres.SqlState} {postgres.MessageText} {postgres.Detail} {postgres.Where}"
			: exception.ToString();
}

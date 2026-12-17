// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlLockOrderTests
{
	#region Raw sessions and probes

	/// <summary>
	/// Makes one write of a hub through the store: a new instance, a message to an ID with no instance, log entries of the
	/// existing instance, an API key, or a worker registration.
	/// </summary>
	private Task WriteThroughStoreAsync(string writer, CreateWorkflowRequest existing, CancellationToken cancellationToken)
		=> writer switch
		{
			"create" => Store.CreateWorkflowAsync(NewCreateRequest("hub-writer"), cancellationToken),
			"send" => Store.SendMessagesAsync([EventMessage("hub-unknown", PastInstant())], cancellationToken),
			"logs" => ((IWorkflowLogStore)_store!).AppendLogsAsync(
				new WorkflowLogAppendRequest
				{
					InstanceId = existing.InstanceId,
					ExecutionId = existing.ExecutionId,
					Entries = [new WorkflowLogEntry { Timestamp = PastInstant(), Level = WorkflowLogLevel.Information, Category = "category", Message = "message" }],
				},
				cancellationToken),
			"key" => ApiKeyStoreTestPlatform.CreateStore(_dataSource!).CreateKeyAsync(_hub, "hub-writer", "scope", cancellationToken),
			_ => ((IWorkflowWorkerRegistry)_store!).RegisterWorkerAsync(
				new WorkflowWorkerRegistration { WorkerId = "hub-writer", HeartbeatInterval = TimeSpan.FromSeconds(30) },
				cancellationToken),
		};

	/// <summary>Creates rows of the test's hub in the session's open transaction, through one of the routines that do so.</summary>
	private async Task WriteToHubAsync(RawSession session, string writer, CancellationToken cancellationToken)
	{
		string sql = writer switch
		{
			"create" => "CALL workflow.sp_create_workflow(@hub, 'hub-writer', 'execution', CURRENT_TIMESTAMP, 'Name', '1.0', 'start', NULL, NULL, ARRAY[]::TEXT[])",
			"send" => """
				CALL workflow.sp_send_messages(@hub, ARRAY['hub-writer'], ARRAY['event'], ARRAY[CURRENT_TIMESTAMP], ARRAY[FALSE],
					ARRAY[NULL]::TEXT[], ARRAY[NULL]::TIMESTAMPTZ[], ARRAY[NULL]::TEXT[], ARRAY[NULL]::TEXT[])
				""",
			"key" => "CALL workflow.sp_create_api_key(@hub, 'hub-writer', 'scope', left(md5(@hub), 12), sha256('hub-writer'), 1::SMALLINT, NULL, NULL, NULL)",
			_ => "CALL workflow.sp_register_worker(@hub, 'hub-writer', INTERVAL '30 seconds', '[]'::JSONB)",
		};

		NpgsqlCommand command = session.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <returns><see langword="true"/> once the backend waits for the blocker; <see langword="false"/> when the call finished first.</returns>
	private async Task<bool> WaitUntilBlockedByAsync(Task call, int processId, int blockerProcessId, CancellationToken cancellationToken)
	{
		DateTime deadline = DateTime.UtcNow.AddSeconds(WAIT_SECONDS);
		while (!call.IsCompleted)
		{
			NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT @blocker = ANY(pg_blocking_pids(@pid))");
			await using (command.ConfigureAwait(false))
			{
				_ = command.Parameters.AddWithValue("blocker", blockerProcessId);
				_ = command.Parameters.AddWithValue("pid", processId);
				if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true)
				{
					return true;
				}
			}

			if (DateTime.UtcNow > deadline)
			{
				throw new TimeoutException($"The call neither waited for process {blockerProcessId} nor finished within {WAIT_SECONDS} s.");
			}

			await Task.Delay(POLL_MILLISECONDS, cancellationToken).ConfigureAwait(false);
		}

		return false;
	}

	private async Task<RawSession> OpenSessionAsync(CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = await fixture.DataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		RawSession session = new(connection);
		await session.BeginAsync(cancellationToken).ConfigureAwait(false);
		return session;
	}

	/// <summary>Takes the row of an instance with <c>FOR UPDATE</c> in the session's transaction, and keeps it until the session ends the transaction.</summary>
	private async Task HoldInstanceAsync(RawSession session, string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = session.CreateCommand("SELECT 1 FROM WORKFLOW.INSTANCES WHERE HUB = @hub AND INSTANCE_ID = @id FOR UPDATE");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("id", instanceId);
			if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is null)
			{
				throw new InvalidOperationException($"Setup meant to hold the row of '{instanceId}', which does not exist.");
			}
		}
	}

	/// <summary>
	/// Takes the row of an instance with <c>FOR NO KEY UPDATE</c> in the session's transaction, the lock a checkpoint takes on
	/// every instance it addresses but its own, and keeps it until the session ends the transaction.
	/// </summary>
	private async Task HoldInstanceWithoutKeyChangeAsync(RawSession session, string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = session.CreateCommand("SELECT 1 FROM WORKFLOW.INSTANCES WHERE HUB = @hub AND INSTANCE_ID = @id FOR NO KEY UPDATE");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("id", instanceId);
			if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is null)
			{
				throw new InvalidOperationException($"Setup meant to hold the row of '{instanceId}', which does not exist.");
			}
		}
	}

	/// <summary>
	/// Writes the execution row of an instance the way a checkpoint does after its pass: an upsert on the execution's key, run in
	/// the session's open transaction. The key is read by the statement itself, so that no client-side time has to equal what the
	/// database stored.
	/// </summary>
	private async Task UpsertExecutionAsync(RawSession session, string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = session.CreateCommand("""
			INSERT INTO WORKFLOW.EXECUTIONS AS E (HUB, INSTANCE_ID, EXECUTION_ID, EXECUTION_CREATED_AT, NAME, VERSION, RUN_STATUS, TAGS, LAST_UPDATED_AT)
			SELECT S.HUB, S.INSTANCE_ID, S.EXECUTION_ID, S.EXECUTION_CREATED_AT, S.NAME, S.VERSION, S.RUN_STATUS, S.TAGS, CURRENT_TIMESTAMP
			FROM WORKFLOW.EXECUTIONS S
			WHERE S.HUB = @hub AND S.INSTANCE_ID = @id
			ON CONFLICT (HUB, INSTANCE_ID, EXECUTION_ID, EXECUTION_CREATED_AT)
			DO UPDATE SET RUN_STATUS = EXCLUDED.RUN_STATUS, LAST_UPDATED_AT = CURRENT_TIMESTAMP
			""");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _hub);
			_ = command.Parameters.AddWithValue("id", instanceId);
			int written = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			if (written != 1)
			{
				throw new InvalidOperationException($"Setup meant to write the execution row of '{instanceId}' and wrote {written} rows.");
			}
		}
	}

	/// <summary>Inserts the rows that starting an instance inserts, in the session's open transaction, without committing them.</summary>
	private async Task InsertInstanceAsync(RawSession session, string instanceId, string executionId, CancellationToken cancellationToken)
	{
		DateTime createdAt = DateTime.UtcNow;
		NpgsqlCommand instance = session.CreateCommand("""
			INSERT INTO WORKFLOW.INSTANCES (HUB, INSTANCE_ID, CURRENT_EXECUTION_ID, CURRENT_EXECUTION_CREATED_AT, RUN_STATUS)
			VALUES (@hub, @id, @execution, @created, 'Pending')
			""");
		await using (instance.ConfigureAwait(false))
		{
			_ = instance.Parameters.AddWithValue("hub", _hub);
			_ = instance.Parameters.AddWithValue("id", instanceId);
			_ = instance.Parameters.AddWithValue("execution", executionId);
			_ = instance.Parameters.AddWithValue("created", createdAt);
			_ = await instance.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}

		NpgsqlCommand execution = session.CreateCommand("""
			INSERT INTO WORKFLOW.EXECUTIONS (HUB, INSTANCE_ID, EXECUTION_ID, EXECUTION_CREATED_AT, NAME, VERSION, RUN_STATUS, TAGS)
			VALUES (@hub, @id, @execution, @created, @name, @version, 'Pending', '{}'::JSONB)
			""");
		await using (execution.ConfigureAwait(false))
		{
			_ = execution.Parameters.AddWithValue("hub", _hub);
			_ = execution.Parameters.AddWithValue("id", instanceId);
			_ = execution.Parameters.AddWithValue("execution", executionId);
			_ = execution.Parameters.AddWithValue("created", createdAt);
			_ = execution.Parameters.AddWithValue("name", WORKFLOW_NAME);
			_ = execution.Parameters.AddWithValue("version", VERSION);
			_ = await execution.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Waits until the backend that runs <paramref name="procedure"/> for this class's data source waits for a lock, and, when
	/// <paramref name="blockerProcessId"/> is not zero, is blocked by that backend.
	/// </summary>
	/// <returns>The call's process id, or <see langword="null"/> when <paramref name="call"/> finished without ever waiting.</returns>
	/// <exception cref="TimeoutException">The call neither waited nor finished in time.</exception>
	private async Task<int?> WaitUntilBlockedAsync(Task call, string procedure, int blockerProcessId, CancellationToken cancellationToken)
	{
		DateTime deadline = DateTime.UtcNow.AddSeconds(WAIT_SECONDS);
		while (true)
		{
			int? processId = await FindBlockedBackendAsync(procedure, blockerProcessId, cancellationToken).ConfigureAwait(false);
			if (processId is not null)
			{
				return processId;
			}

			if (call.IsCompleted)
			{
				return null;
			}

			if (DateTime.UtcNow > deadline)
			{
				throw new TimeoutException($"{procedure} neither waited for a lock held by process {blockerProcessId} nor finished within {WAIT_SECONDS} s.");
			}

			await Task.Delay(POLL_MILLISECONDS, cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task<int?> FindBlockedBackendAsync(string procedure, int blockerProcessId, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("""
			SELECT A.PID
			FROM PG_STAT_ACTIVITY A
			WHERE A.APPLICATION_NAME = @application
				AND A.QUERY LIKE @pattern
				AND A.WAIT_EVENT_TYPE = 'Lock'
				AND (@blocker = 0 OR @blocker = ANY (PG_BLOCKING_PIDS(A.PID)))
			LIMIT 1
			""");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("application", _applicationName);
			_ = command.Parameters.AddWithValue("pattern", $"%CALL WORKFLOW.{procedure}(%");
			_ = command.Parameters.AddWithValue("blocker", blockerProcessId);
			object? processId = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
			return processId is null ? null : Convert.ToInt32(processId, CultureInfo.InvariantCulture);
		}
	}

	/// <summary>Tries to take a row with a statement that ends in <c>NOWAIT</c>, in a session of its own, and gives it back at once.</summary>
	/// <returns><see langword="true"/> when the row was free; <see langword="false"/> when another transaction held it.</returns>
	private async Task<bool> IsFreeAsync(string nowaitSql, Action<NpgsqlParameterCollection> parameters, CancellationToken cancellationToken)
	{
		RawSession probe = await OpenSessionAsync(cancellationToken).ConfigureAwait(false);
		await using (probe.ConfigureAwait(false))
		{
			NpgsqlCommand command = probe.CreateCommand(nowaitSql);
			await using (command.ConfigureAwait(false))
			{
				parameters(command.Parameters);
				try
				{
					_ = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
					return true;
				}
				catch (PostgresException ex) when (string.Equals(ex.SqlState, LOCK_NOT_AVAILABLE_SQL_STATE, StringComparison.Ordinal))
				{
					return false;
				}
				finally
				{
					await probe.RollbackAsync(cancellationToken).ConfigureAwait(false);
				}
			}
		}
	}

	/// <summary>Tries to take the row of an instance with <c>FOR UPDATE NOWAIT</c>, in a session of its own, and gives it back at once.</summary>
	/// <returns><see langword="true"/> when the row was free; <see langword="false"/> when another transaction held it.</returns>
	private Task<bool> IsInstanceFreeAsync(string instanceId, CancellationToken cancellationToken)
		=> IsFreeAsync(
			"SELECT 1 FROM WORKFLOW.INSTANCES WHERE HUB = @hub AND INSTANCE_ID = @id FOR UPDATE NOWAIT",
			parameters =>
			{
				_ = parameters.AddWithValue("hub", _hub);
				_ = parameters.AddWithValue("id", instanceId);
			},
			cancellationToken);

	/// <summary>Returns the instances among <paramref name="instanceIds"/> that a <c>FOR UPDATE SKIP LOCKED</c> takes, which are those nobody holds.</summary>
	private async Task<string[]> FreeInstancesAsync(string[] instanceIds, CancellationToken cancellationToken)
	{
		RawSession probe = await OpenSessionAsync(cancellationToken).ConfigureAwait(false);
		await using (probe.ConfigureAwait(false))
		{
			NpgsqlCommand command = probe.CreateCommand("SELECT INSTANCE_ID FROM WORKFLOW.INSTANCES WHERE HUB = @hub AND INSTANCE_ID = ANY (@ids) ORDER BY INSTANCE_ID FOR UPDATE SKIP LOCKED");
			await using (command.ConfigureAwait(false))
			{
				_ = command.Parameters.AddWithValue("hub", _hub);
				_ = command.Parameters.AddWithValue("ids", instanceIds);
				List<string> free = [];
				try
				{
					NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
					await using (reader.ConfigureAwait(false))
					{
						while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
						{
							free.Add(reader.GetString(0));
						}
					}
				}
				finally
				{
					await probe.RollbackAsync(cancellationToken).ConfigureAwait(false);
				}

				return [.. free];
			}
		}
	}

	/// <summary>
	/// Waits, for a bounded time, for a call that may still be running when a test ends early, so that nothing is left behind. What
	/// the call ends with is observed and not rethrown: the test has already reported what matters, or does not care.
	/// </summary>
	private static async Task ObserveAsync(Task? call)
	{
		if (call is null)
		{
			return;
		}

		_ = await Task.WhenAny(call, Task.Delay(TimeSpan.FromSeconds(WAIT_SECONDS))).ConfigureAwait(false);
		if (call.IsFaulted)
		{
			_ = call.Exception;
		}
	}

	/// <summary>Checks, in the server, that the first id sorts before the second in the database's default collation, which is the order the routines take locks in.</summary>
	private async Task AssertAscendingAsync(string smaller, string larger, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT @smaller::VARCHAR < @larger::VARCHAR");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("smaller", smaller);
			_ = command.Parameters.AddWithValue("larger", larger);
			object? ascending = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
			Assert.True(ascending is true, $"'{smaller}' does not sort before '{larger}' in the database's default collation: the test's ids are not in the order it assumes.");
		}
	}

	/// <summary>Checks, in the server, that every id sorts before the next one in the database's default collation.</summary>
	private async Task AssertAscendingAsync(string[] ids, CancellationToken cancellationToken)
	{
		for (int index = 1; index < ids.Length; index++)
		{
			await AssertAscendingAsync(ids[index - 1], ids[index], cancellationToken).ConfigureAwait(false);
		}
	}

	#endregion
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlPartitionMaintenanceTests
{
	/// <summary>Computes a UTC instant a number of whole months before now, truncated to the start of that month plus one day — safely inside the resulting partition's range regardless of today's day-of-month.</summary>
	private static DateTime MonthsAgo(int months) => new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-months).AddDays(1);

	/// <summary>Builds a store whose <see cref="PostgreSqlWorkflowStoreOptions"/> ensure the partition covering <paramref name="targetExecutionCreatedAt"/> exists and is old enough to be retention-eligible.</summary>
	private async Task<PostgreSqlWorkflowStore> CreateStoreAsync(DateTime targetExecutionCreatedAt, CancellationToken cancellationToken)
	{
		PostgreSqlWorkflowStore store = new(fixture.DataSource, Options.Create(RetentionOptions(targetExecutionCreatedAt)), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await store.CreateIfNotExistsAsync(cancellationToken).ConfigureAwait(false);
		return store;
	}

	/// <summary>The options of a store under which the month of <paramref name="targetExecutionCreatedAt"/> exists and is past retention.</summary>
	private static PostgreSqlWorkflowStoreOptions RetentionOptions(DateTime targetExecutionCreatedAt) => new()
	{
		HubName = $"partition-maintenance-{Guid.NewGuid():N}",
		EnableListenNotify = false,
		PartitionMonthsBack = (int)Math.Ceiling((DateTime.UtcNow - targetExecutionCreatedAt).TotalDays / 28) + 1,

		// Comfortably shorter than every target month above (14 months and older) so each is unambiguously eligible.
		PartitionRetention = TimeSpan.FromDays(300),
	};

	/// <summary>A data source whose sessions act as the given role from their start.</summary>
	private NpgsqlDataSource DataSourceFor(string role) => NpgsqlDataSource.Create($"{fixture.ConnectionString};Options=-c role={role}");

	/// <summary>Seeds a new instance, claims its start message, and checkpoints it straight to <see cref="WorkflowStatus.Failed"/> — mirroring <c>PostgreSqlPurgeInstancesTests.SeedFailedInstanceAsync</c>'s shape.</summary>
	private static async Task<(string InstanceId, string ExecutionId)> SeedFailedInstanceAsync(PostgreSqlWorkflowStore store, DateTime executionCreatedAt, CancellationToken cancellationToken)
	{
		string instanceId = $"partition-maintenance-failed-{Guid.NewGuid():N}";
		string executionId = Guid.NewGuid().ToString("N");
		IWorkflowStore seeder = store;

		await seeder.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			Name = "PartitionMaintenanceFailedTestWorkflow",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = [],
		}, cancellationToken).ConfigureAwait(false);

		WorkflowClaim claim = (await seeder.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false))!;

		WorkflowSnapshot state = new()
		{
			Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = executionId },
			Name = "PartitionMaintenanceFailedTestWorkflow",
			Version = "1.0",
			Status = WorkflowStatus.Failed,
			CreatedTime = executionCreatedAt,
			LastUpdatedTime = DateTime.UtcNow,
			CompletedTime = DateTime.UtcNow,
		};

		await seeder.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(m => m.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			State = state,
		}, cancellationToken).ConfigureAwait(false);

		return (instanceId, executionId);
	}

	/// <summary>Directly recomputes visibility on a terminal instance, mirroring what <c>SP_SEND_MESSAGES</c>'s rewind path does on revival without touching <c>RUN_STATUS</c>.</summary>
	private async Task MarkVisibleAsync(string hubName, string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new(
				"UPDATE WORKFLOW.INSTANCES SET VISIBLE_AT = CURRENT_TIMESTAMP WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID",
				connection);
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("HUB", hubName);
				command.Parameters.AddWithValue("INSTANCE_ID", instanceId);
				await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}
		}
	}

	/// <summary>Inserts an <c>INSTANCES</c> row directly, with a <c>CURRENT_EXECUTION_ID</c> that has no matching <c>EXECUTIONS</c> row.</summary>
	private async Task InsertHeadlessInstanceAsync(string hubName, string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new(
				"""
				INSERT INTO WORKFLOW.INSTANCES (HUB, INSTANCE_ID, CURRENT_EXECUTION_ID, CURRENT_EXECUTION_CREATED_AT, RUN_STATUS)
				VALUES (@HUB, @INSTANCE_ID, @EXECUTION_ID, CURRENT_TIMESTAMP, 'Completed')
				""",
				connection);
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("HUB", hubName);
				command.Parameters.AddWithValue("INSTANCE_ID", instanceId);
				command.Parameters.AddWithValue("EXECUTION_ID", Guid.NewGuid().ToString("N"));
				await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}
		}
	}

	/// <summary>Checks whether an instance row still physically exists.</summary>
	private async Task<bool> InstanceRowExistsAsync(string hubName, string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new(
				"SELECT COUNT(*) FROM WORKFLOW.INSTANCES WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID",
				connection);
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("HUB", hubName);
				command.Parameters.AddWithValue("INSTANCE_ID", instanceId);
				long count = (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
				return count > 0;
			}
		}
	}

	/// <summary>Checks whether an <c>EXECUTIONS_*</c>/<c>HISTORY_*</c> partition table covering <paramref name="executionCreatedAt"/> still exists.</summary>
	private async Task<bool> PartitionExistsAsync(string parentTable, DateTime executionCreatedAt, CancellationToken cancellationToken)
	{
		string tableName = $"{parentTable}_{executionCreatedAt:yyyy_MM}";

		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new("SELECT TO_REGCLASS(@name)::TEXT", connection);
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("name", $"workflow.{tableName}");
				object? result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
				return result is not (null or DBNull);
			}
		}
	}

	/// <summary>Calls <c>workflow.sp_ensure_partitions</c> for a month window on the given connection.</summary>
	private static async Task EnsurePartitionsAsync(NpgsqlConnection connection, int monthsBack, int monthsAhead, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new("CALL workflow.sp_ensure_partitions(@P_MONTHS_BACK, @P_MONTHS_AHEAD)", connection);
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("P_MONTHS_BACK", monthsBack);
			command.Parameters.AddWithValue("P_MONTHS_AHEAD", monthsAhead);
			await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Calls <c>workflow.sp_ensure_partitions</c> on a connection of its own.</summary>
	private async Task EnsurePartitionsOnNewConnectionAsync(int monthsBack, int monthsAhead, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = await fixture.DataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			await EnsurePartitionsAsync(connection, monthsBack, monthsAhead, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Waits until the given number of partition calls wait for a lock.</summary>
	private async Task WaitForBlockedCallersAsync(int callers, CancellationToken cancellationToken)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(30));

		NpgsqlCommand command = fixture.DataSource.CreateCommand(
			"SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND query LIKE 'CALL workflow.sp_ensure_partitions(%'");
		await using (command.ConfigureAwait(false))
		{
			while ((long)(await command.ExecuteScalarAsync(timeout.Token).ConfigureAwait(false))! < callers)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(50), timeout.Token).ConfigureAwait(false);
			}
		}
	}

	/// <summary>
	/// Creates the two probe roles (idempotent): one with the grants the setup guide gives the application, and a
	/// maintenance role that is a member of the owner role.
	/// </summary>
	private Task EnsureProbeRolesAsync(CancellationToken cancellationToken) => ExecuteAsRoleAsync(
		null,
		$$"""
		DO $BODY$
		BEGIN
			IF to_regrole('{{APPLICATION_ROLE}}') IS NULL THEN
				CREATE ROLE {{APPLICATION_ROLE}} NOLOGIN;
			END IF;
			IF to_regrole('{{MAINTENANCE_ROLE}}') IS NULL THEN
				CREATE ROLE {{MAINTENANCE_ROLE}} NOLOGIN;
			END IF;
		END
		$BODY$;
		GRANT USAGE ON SCHEMA core, workflow TO {{APPLICATION_ROLE}};
		GRANT EXECUTE ON ALL ROUTINES IN SCHEMA core, workflow TO {{APPLICATION_ROLE}};
		GRANT goldbull_owner TO {{MAINTENANCE_ROLE}};
		""",
		cancellationToken);

	/// <summary>Creates a throwaway <c>executions</c> partition for one month, owned by the owner role as its parent is.</summary>
	private Task CreateProbePartitionAsync(string suffix, string from, string to, CancellationToken cancellationToken) => ExecuteAsRoleAsync(
		null,
		$"""
		CREATE TABLE workflow.executions_{suffix} PARTITION OF workflow.executions FOR VALUES FROM ('{from}+00') TO ('{to}+00');
		ALTER TABLE workflow.executions_{suffix} OWNER TO goldbull_owner;
		""",
		cancellationToken);

	/// <summary>
	/// Leaves a concurrent detach pending, as a killed process would: a reader of the parent keeps the second phase of
	/// the detach waiting until the statement is cancelled by its timeout.
	/// </summary>
	private async Task InterruptDetachAsync(string suffix, CancellationToken cancellationToken)
	{
		NpgsqlConnection reader = await fixture.DataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (reader.ConfigureAwait(false))
		{
			NpgsqlTransaction transaction = await reader.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
			await using (transaction.ConfigureAwait(false))
			{
				NpgsqlCommand read = new("SELECT count(*) FROM workflow.executions", reader);
				await using (read.ConfigureAwait(false))
				{
					await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
				}

				NpgsqlConnection detacher = await fixture.DataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
				await using (detacher.ConfigureAwait(false))
				{
					await ExecuteAsync(detacher, $"SET ROLE {MAINTENANCE_ROLE}", cancellationToken).ConfigureAwait(false);
					await ExecuteAsync(detacher, "SET statement_timeout = '1s'", cancellationToken).ConfigureAwait(false);

					PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
						() => ExecuteAsync(detacher, $"ALTER TABLE workflow.executions DETACH PARTITION workflow.executions_{suffix} CONCURRENTLY", cancellationToken)).ConfigureAwait(false);
					Assert.Equal(PostgresErrorCodes.QueryCanceled, exception.SqlState);
				}
			}
		}
	}

	/// <summary>Runs one statement on a connection of its own, optionally after <c>SET ROLE</c> to the given role.</summary>
	private async Task ExecuteAsRoleAsync(string? role, string sql, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = await fixture.DataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			if (role is not null)
			{
				await ExecuteAsync(connection, $"SET ROLE {role}", cancellationToken).ConfigureAwait(false);
			}

			await ExecuteAsync(connection, sql, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Runs one statement on the given connection.</summary>
	private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = new(sql, connection);
		await using (command.ConfigureAwait(false))
		{
			await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}

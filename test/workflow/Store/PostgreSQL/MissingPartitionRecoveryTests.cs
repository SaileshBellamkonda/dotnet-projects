// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Exercises <c>PostgreSqlPartitionErrors</c>'s <c>23514</c> ("no partition found for row") handling: the one
/// SQLSTATE this provider recovers from transparently rather than merely translating. <c>DT001</c>/<c>DT002</c>
/// are already covered indirectly by the lease and dedupe-conflict conformance tests elsewhere in this project.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is a fixed, literal procedure call with parameterized input.")]
public sealed class MissingPartitionRecoveryTests(PostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateWorkflowAsync_WhenNoPartitionCoversTheExecution_EnsuresPartitionsAndSucceedsOnRetry()
	{
		string hubName = $"conformance-errortranslation-{Guid.NewGuid():N}";

		// Creates only the hub's row — deliberately skips PostgreSqlWorkflowStore.CreateIfNotExistsAsync, which
		// would also call SP_ENSURE_PARTITIONS and pre-create the very partition this test needs to be missing.
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(TestContext.Current.CancellationToken);

			NpgsqlCommand command = new("CALL WORKFLOW.SP_ENSURE_HUB(@P_NAME)", connection);
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("P_NAME", hubName);
				await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
			}
		}

		PostgreSqlWorkflowStoreOptions options = new() { HubName = hubName, EnableListenNotify = false };
		PostgreSqlWorkflowStore store = new(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await using (store.ConfigureAwait(false))
		{
			string instanceId = $"{nameof(CreateWorkflowAsync_WhenNoPartitionCoversTheExecution_EnsuresPartitionsAndSucceedsOnRetry)}-{Guid.NewGuid():N}";
			string executionId = Guid.NewGuid().ToString("N");

			// No partition exists for "now" yet — the first attempt must hit 23514, transparently ensure
			// partitions, and retry successfully, rather than surfacing a raw, untranslated partition error to
			// the caller.
			await ((IWorkflowStore)store).CreateWorkflowAsync(new CreateWorkflowRequest
			{
				InstanceId = instanceId,
				ExecutionId = executionId,
				ExecutionCreatedAt = DateTime.UtcNow,
				Name = "ErrorTranslationTestWorkflow",
				Version = "1.0",
				StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
				DedupeStatuses = [],
			}, TestContext.Current.CancellationToken);

			WorkflowSnapshot? state = await ((IWorkflowStateStore)store).GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken);
			Assert.NotNull(state);
			Assert.Equal(executionId, state.Instance.ExecutionId);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendMessagesAsync_BootstrapIntoMissingPartition_EnsuresAndSucceedsOnRetry()
	{
		// A bootstrap message (one starting a sub-workflow whose target does not exist yet) inserts a fresh
		// EXECUTIONS row -- the same partitioned table SP_CHECKPOINT_WORKFLOW/SP_CREATE_WORKFLOW write to -- so
		// SP_SEND_MESSAGES can hit "no partition found for row" exactly as they can. Before this fix, SendMessagesAsync
		// had no ExecuteWritePathAsync wrapping, so this case surfaced the raw, untranslated partition error.
		string hubName = $"conformance-sendmessages-partition-{Guid.NewGuid():N}";
		DateTime executionCreatedAt = DateTime.UtcNow.AddMonths(20);
		string partitionTableName = $"executions_{executionCreatedAt:yyyy_MM}";

		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(TestContext.Current.CancellationToken);

			// Deliberately skips PostgreSqlWorkflowStore.CreateIfNotExistsAsync, which would also call
			// SP_ENSURE_PARTITIONS and pre-create the very partition this test needs to be missing.
			NpgsqlCommand ensureHub = new("CALL WORKFLOW.SP_ENSURE_HUB(@P_NAME)", connection);
			await using (ensureHub.ConfigureAwait(false))
			{
				ensureHub.Parameters.AddWithValue("P_NAME", hubName);
				await ensureHub.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
			}

			NpgsqlCommand checkPartition = new("SELECT TO_REGCLASS(@name)::TEXT", connection);
			await using (checkPartition.ConfigureAwait(false))
			{
				checkPartition.Parameters.AddWithValue("name", $"workflow.{partitionTableName}");
				object? result = await checkPartition.ExecuteScalarAsync(TestContext.Current.CancellationToken);
				Assert.True(result is null or DBNull, $"Precondition failed: WORKFLOW.{partitionTableName} already exists.");
			}
		}

		// A generous PartitionMonthsAhead so the retry's own SP_ENSURE_PARTITIONS call actually reaches 20 months
		// out -- the default (3) would ensure partitions that still miss this test's target month.
		PostgreSqlWorkflowStoreOptions options = new() { HubName = hubName, EnableListenNotify = false, PartitionMonthsAhead = 24 };
		PostgreSqlWorkflowStore store = new(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await using (store.ConfigureAwait(false))
		{
			string instanceId = $"{nameof(SendMessagesAsync_BootstrapIntoMissingPartition_EnsuresAndSucceedsOnRetry)}-{Guid.NewGuid():N}";
			string executionId = Guid.NewGuid().ToString("N");

			await ((IWorkflowMessageTransport)store).SendMessagesAsync(
				[
					new WorkflowOutboundMessage
					{
						TargetInstanceId = instanceId,
						Payload = """{"eventType":"ExecutionStarted"}""",
						TargetInstanceBootstrap = new WorkflowInstanceBootstrap
						{
							ExecutionId = executionId,
							ExecutionCreatedAt = executionCreatedAt,
							Name = "SendMessagesPartitionTestWorkflow",
							Version = "1.0",
						},
					},
				],
				TestContext.Current.CancellationToken);

			WorkflowSnapshot? state = await ((IWorkflowStateStore)store).GetWorkflowStateAsync(instanceId, null, TestContext.Current.CancellationToken);
			Assert.NotNull(state);
			Assert.Equal(executionId, state.Instance.ExecutionId);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task IsMissingPartition_RealNoPartitionError_IsRecognized()
	{
		// A raw INSERT far outside any provisioned month, independent of PostgreSqlWorkflowStore, to pin the real
		// server's error shape: SQLSTATE 23514 with NO constraint name -- the property this fix now keys off, not
		// just the SQLSTATE alone.
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(TestContext.Current.CancellationToken);

			NpgsqlCommand command = new(
				"INSERT INTO WORKFLOW.EXECUTIONS (HUB, INSTANCE_ID, EXECUTION_ID, NAME, VERSION, RUN_STATUS, EXECUTION_CREATED_AT) " +
					"VALUES ('missing-partition-test', 'i', 'e', 'n', 'v', 'Pending', '2199-01-01T00:00:00Z')",
				connection);
			await using (command.ConfigureAwait(false))
			{
				PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
					() => command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));

				Assert.Equal(PostgreSqlPartitionErrors.MISSING_PARTITION_SQL_STATE, exception.SqlState);
				Assert.Null(exception.ConstraintName);
				Assert.True(PostgreSqlPartitionErrors.IsMissingPartition(exception));
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task IsMissingPartition_OrdinaryCheckViolation_IsNotRecognized()
	{
		// CHK_API_KEYS_NAME also raises SQLSTATE 23514 -- the same code the partition-routing failure above uses --
		// but carries a real constraint name, which is exactly the property that must tell the two apart.
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(TestContext.Current.CancellationToken);

			NpgsqlCommand command = new(
				"INSERT INTO WORKFLOW.API_KEYS (HUB_NAME, NAME, KEY_PREFIX, KEY_DIGEST, PEPPER_VERSION, SCOPES) " +
					"VALUES ('missing-partition-test', '', 'prefix-12345', SHA256('digest'), 1, 'scope')",
				connection);
			await using (command.ConfigureAwait(false))
			{
				PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
					() => command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));

				Assert.Equal(PostgreSqlPartitionErrors.MISSING_PARTITION_SQL_STATE, exception.SqlState);
				Assert.NotNull(exception.ConstraintName);
				Assert.False(PostgreSqlPartitionErrors.IsMissingPartition(exception));
			}
		}
	}
}

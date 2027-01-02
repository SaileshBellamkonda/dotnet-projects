// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// The parts of the connector store that the conformance kit cannot reach: what the lock on the hub row holds up and what
/// it lets pass, between two connections, and the row access that the reads record.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is fixed and literal; every value is parameterized.")]
public sealed class PostgreSqlConnectorStoreTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private const int TIMEOUT_SECONDS = 60;

	private const string PUBLISH_SQL = "CALL workflow.sp_publish_connector(@hub, 'first', 1, '{}', 3, 0, 5, 5, 'holder')";

	private string _hub = string.Empty;
	private PostgreSqlWorkflowStore? _store;

	private IWorkflowConnectorPublishingStore Connectors => _store!;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		_hub = $"connectors-{Guid.NewGuid():N}";
		_store = CreateStore(_hub);
		await _store.CreateIfNotExistsAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_store is not null)
		{
			await _store.DeleteAsync().ConfigureAwait(false);
			await _store.DisposeAsync().ConfigureAwait(false);
		}

		GC.SuppressFinalize(this);
	}

	// The lock on the hub row is FOR NO KEY UPDATE: a second publisher has to wait for the first and count what it wrote,
	// while the writers that share the row FOR KEY SHARE, a worker registration and a new instance, pass.
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task APublicationInFlight_HoldsUpAnotherPublisher_AndNoOtherWriter()
	{
		using CancellationTokenSource limit = Limit();
		CancellationToken ct = limit.Token;

		Task<WorkflowConnectorVersion> second = null!;
		await WhileHoldingAsync(PUBLISH_SQL, async holder =>
		{
			second = Task.Run(() => Connectors.PublishConnectorAsync(Publication("second"), "late", ct), ct);
			await WaitUntilBlockedAsync(holder, second, ct).ConfigureAwait(false);

			await ((IWorkflowWorkerRegistry)_store!).RegisterWorkerAsync(
				new WorkflowWorkerRegistration { WorkerId = "worker", HeartbeatInterval = TimeSpan.FromMinutes(1), Definitions = [] }, ct).ConfigureAwait(false);
			await ((IWorkflowStore)_store!).CreateWorkflowAsync(new CreateWorkflowRequest
			{
				InstanceId = "beside-a-publication",
				ExecutionId = Guid.NewGuid().ToString("N"),
				ExecutionCreatedAt = DateTime.UtcNow,
				Name = "ConnectorWorkflow",
				Version = "1.0",
				StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
				DedupeStatuses = [],
			}, ct).ConfigureAwait(false);

			Assert.False(second.IsCompleted);
		}, ct).ConfigureAwait(true);

		_ = await Assert.ThrowsAsync<WorkflowConnectorLimitExceededException>(() => second).ConfigureAwait(true);
		WorkflowConnectorVersion kept = Assert.Single(await Connectors.ListConnectorsAsync(ct).ConfigureAwait(true));
		Assert.Equal("first", kept.Name);
		Assert.Equal("holder", kept.CreatedBy);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeletingTheHub_WaitsForAPublicationInFlight_AndDeletesIt()
	{
		using CancellationTokenSource limit = Limit();
		CancellationToken ct = limit.Token;

		Task delete = null!;
		await WhileHoldingAsync(PUBLISH_SQL, async holder =>
		{
			delete = Task.Run(() => _store!.DeleteAsync(ct), ct);
			await WaitUntilBlockedAsync(holder, delete, ct).ConfigureAwait(false);
		}, ct).ConfigureAwait(true);
		await delete.ConfigureAwait(true);

		Assert.Equal(0L, await CountAsync("SELECT count(*) FROM workflow.connector_definitions WHERE hub = @hub", ct).ConfigureAwait(true));
		Assert.Equal(0L, await CountAsync("SELECT count(*) FROM workflow.hubs WHERE name = @hub", ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PublishingWhileTheHubIsBeingDeleted_IsRefused_AndDoesNotBringTheHubBack()
	{
		using CancellationTokenSource limit = Limit();
		CancellationToken ct = limit.Token;

		Task<WorkflowConnectorVersion> publish = null!;
		await WhileHoldingAsync("CALL workflow.sp_delete_hub(@hub)", async holder =>
		{
			publish = Task.Run(() => Connectors.PublishConnectorAsync(Publication("second"), "late", ct), ct);
			await WaitUntilBlockedAsync(holder, publish, ct).ConfigureAwait(false);
		}, ct).ConfigureAwait(true);

		_ = await Assert.ThrowsAsync<HubNotFoundException>(() => publish).ConfigureAwait(true);
		Assert.Equal(0L, await CountAsync("SELECT count(*) FROM workflow.connector_definitions WHERE hub = @hub", ct).ConfigureAwait(true));
		Assert.Equal(0L, await CountAsync("SELECT count(*) FROM workflow.hubs WHERE name = @hub", ct).ConfigureAwait(true));
	}

	// Not every process registers its hub before it writes, and there has to be a row to lock.
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PublishingToAHubWithNoRow_RegistersIt()
	{
		using CancellationTokenSource limit = Limit();
		CancellationToken ct = limit.Token;
		PostgreSqlWorkflowStore unregistered = CreateStore($"connectors-{Guid.NewGuid():N}");
		await using (unregistered.ConfigureAwait(true))
		{
			try
			{
				_ = await ((IWorkflowConnectorPublishingStore)unregistered).PublishConnectorAsync(Publication("first"), "ann", ct).ConfigureAwait(true);

				NpgsqlCommand command = fixture.DataSource.CreateCommand("SELECT count(*) FROM workflow.hubs WHERE name = @hub");
				await using (command.ConfigureAwait(true))
				{
					command.Parameters.AddWithValue("hub", unregistered.HubName);
					Assert.Equal(1L, await command.ExecuteScalarAsync(ct).ConfigureAwait(true));
				}
			}
			finally
			{
				await unregistered.DeleteAsync(CancellationToken.None).ConfigureAwait(true);
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetAndList_RecordTheAccessOfTheRowsTheyReturn()
	{
		using CancellationTokenSource limit = Limit();
		CancellationToken ct = limit.Token;
		const string accessed = "SELECT count(*) FROM core.audit_table_row_last_accessed WHERE table_schema = 'workflow' AND table_name = 'connector_definitions' AND primary_key_data ->> 'hub' = @hub";
		_ = await Connectors.PublishConnectorAsync(Publication("first") with { StepCount = 1 }, "ann", ct).ConfigureAwait(true);
		_ = await Connectors.PublishConnectorAsync(Publication("second") with { StepCount = 1 }, "ann", ct).ConfigureAwait(true);
		_ = await Connectors.PublishConnectorAsync(Publication("third") with { StepCount = 1 }, "ann", ct).ConfigureAwait(true);

		// Publishing reads the version back, which records it.
		Assert.Equal(3L, await CountAsync(accessed, ct).ConfigureAwait(true));
		_ = await ExecuteAsync("DELETE FROM core.audit_table_row_last_accessed WHERE table_schema = 'workflow' AND primary_key_data ->> 'hub' = @hub", ct).ConfigureAwait(true);

		Assert.NotNull(await Connectors.GetConnectorAsync("first", 1, cancellationToken: ct).ConfigureAwait(true));
		Assert.Equal(1L, await CountAsync(accessed, ct).ConfigureAwait(true));

		Assert.Equal(3, (await Connectors.ListConnectorsAsync(ct).ConfigureAwait(true)).Count);
		Assert.Equal(3L, await CountAsync(accessed, ct).ConfigureAwait(true));
	}

	private static CancellationTokenSource Limit()
	{
		CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(TIMEOUT_SECONDS));
		return limit;
	}

	// Three steps each in a hub that has room for five.
	private static WorkflowConnectorPublication Publication(string name) => new()
	{
		Name = name,
		Version = 1,
		Document = "{}",
		StepCount = 3,
		SchemaBytes = 0,
		MaxActiveSteps = 5,
		MaxActiveSchemaBytes = 5,
	};

	private PostgreSqlWorkflowStore CreateStore(string hub) => new(
		fixture.DataSource,
		Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = hub, EnableListenNotify = false }),
		NullLogger<PostgreSqlWorkflowStore>.Instance);

	/// <summary>Runs a call in a transaction of its own connection, and commits once <paramref name="meanwhile"/> is done.</summary>
	private async Task WhileHoldingAsync(string sql, Func<NpgsqlConnection, Task> meanwhile, CancellationToken cancellationToken)
	{
		NpgsqlConnection holder = await fixture.DataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (holder.ConfigureAwait(false))
		{
			NpgsqlTransaction transaction = await holder.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
			await using (transaction.ConfigureAwait(false))
			{
				NpgsqlCommand command = new(sql, holder, transaction);
				await using (command.ConfigureAwait(false))
				{
					command.Parameters.AddWithValue("hub", _hub);
					_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
				}

				await meanwhile(holder).ConfigureAwait(false);
				await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
			}
		}
	}

	private async Task WaitUntilBlockedAsync(NpgsqlConnection holder, Task call, CancellationToken cancellationToken)
	{
		while (!call.IsCompleted
			&& await CountAsync($"SELECT count(*) FROM pg_stat_activity WHERE {holder.ProcessID} = ANY(pg_blocking_pids(pid)) AND @hub <> ''", cancellationToken).ConfigureAwait(false) == 0)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken).ConfigureAwait(false);
		}

		Assert.False(call.IsCompleted, "The call did not wait for the transaction that holds the hub's row.");
	}

	private async Task<long> CountAsync(string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("hub", _hub);
			return (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
		}
	}

	private async Task<int> ExecuteAsync(string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("hub", _hub);
			return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}

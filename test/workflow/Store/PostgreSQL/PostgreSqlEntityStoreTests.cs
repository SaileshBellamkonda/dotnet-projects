// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves this provider's <see cref="IWorkflowEntityStore"/> surface against a real PostgreSQL container: the three
/// entity routines, and the custom-status token contract they are built on.
/// </summary>
/// <remarks>
/// <strong>Not in the conformance kit, deliberately.</strong> The kit's optional-facet idiom is a silent early
/// return when a store does not implement the facet under test, so an entity suite written there would pass
/// vacuously against any provider that never implemented it — including this one, if the implementation were
/// removed. These assertions therefore live provider-side, where the facet is not optional; the first test below
/// makes that non-optional-ness explicit rather than assumed.
/// <para>
/// Entities are seeded through the ordinary write path, because that is how the entity dispatcher will create them
/// too: an instance whose id follows <c>@name@key</c>, whose custom status carries the tokens, and whose input
/// carries the state the perpetual continue-as-new rotation would have written.
/// </para>
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is fixed and literal; every value is parameterized.")]
public sealed partial class PostgreSqlEntityStoreTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private PostgreSqlWorkflowStore _store = null!;

	private IWorkflowEntityStore Entities => _store;

	/// <summary>Gets the seeding surface. Every SPI member is implemented explicitly, so it is only reachable through the interface.</summary>
	private IWorkflowStore Seeder => _store;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		PostgreSqlWorkflowStoreOptions options = new()
		{
			HubName = $"entity-{Guid.NewGuid():N}",
			EnableListenNotify = false,
		};

		_store = new PostgreSqlWorkflowStore(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await _store.CreateIfNotExistsAsync().ConfigureAwait(false);
		await _store.StartAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _store.StopAsync(isForced: true).ConfigureAwait(false);
		await _store.DeleteAsync().ConfigureAwait(false);
		await _store.DisposeAsync().ConfigureAwait(false);
		GC.SuppressFinalize(this);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Store_ImplementsTheEntityFacet()
	{
		// The guard against a vacuous suite: every test below would pass by doing nothing if this were false.
		Assert.IsAssignableFrom<IWorkflowEntityStore>(_store);
	}

	private Task InsertEntityAsync(string instanceId, string customStatus, CancellationToken cancellationToken)
		=> ExecuteAsync(
			"""
			WITH instance AS (
				INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status)
				VALUES (@hub, @id, 'current', CURRENT_TIMESTAMP, 'Running')
				RETURNING hub, instance_id, current_execution_id, current_execution_created_at
			)
			INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status, custom_status)
			SELECT hub, instance_id, current_execution_id, current_execution_created_at, 'EntityHost', 'Running', @status FROM instance
			""",
			cancellationToken,
			("id", instanceId),
			("status", customStatus));

	private Task InsertEntitiesAsync(string prefix, string customStatus, int count, CancellationToken cancellationToken)
		=> ExecuteAsync(
			"""
			WITH instance AS (
				INSERT INTO workflow.instances (hub, instance_id, current_execution_id, current_execution_created_at, run_status)
				SELECT @hub, @prefix || g, 'current', CURRENT_TIMESTAMP, 'Running' FROM generate_series(1, @count) AS g
				RETURNING hub, instance_id, current_execution_id, current_execution_created_at
			)
			INSERT INTO workflow.executions (hub, instance_id, execution_id, execution_created_at, name, run_status, custom_status)
			SELECT hub, instance_id, current_execution_id, current_execution_created_at, 'EntityHost', 'Running', @status FROM instance
			""",
			cancellationToken,
			("prefix", prefix),
			("status", customStatus),
			("count", count));

	private async Task ExecuteAsync(string sql, CancellationToken cancellationToken, params (string Name, object Value)[] values)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _store.HubName);
			foreach ((string name, object value) in values)
			{
				_ = command.Parameters.AddWithValue(name, value);
			}

			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task<long> CountAsync(string source, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand($"SELECT count(*) FROM {source}");
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", _store.HubName);
			return (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
		}
	}

	private async Task<bool> WaitForABlockedLockAsync(CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			DateTime deadline = DateTime.UtcNow.AddSeconds(10);
			while (DateTime.UtcNow < deadline)
			{
				NpgsqlCommand command = new("SELECT COUNT(*) FROM pg_locks WHERE NOT GRANTED", connection);
				await using (command.ConfigureAwait(false))
				{
					long waiting = (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
					if (waiting > 0)
					{
						return true;
					}
				}

				await Task.Delay(TimeSpan.FromMilliseconds(25), cancellationToken).ConfigureAwait(false);
			}

			return false;
		}
	}

	/// <summary>Checks whether any message is still queued for a target instance.</summary>
	private async Task<bool> MessageExistsForTargetAsync(string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new(
				"SELECT COUNT(*) FROM WORKFLOW.MESSAGES WHERE HUB = @HUB AND TARGET_INSTANCE_ID = @INSTANCE_ID",
				connection);
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("HUB", _store.HubName);
				command.Parameters.AddWithValue("INSTANCE_ID", instanceId);
				long count = (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
				return count > 0;
			}
		}
	}

	/// <summary>Checks whether an instance row still physically exists, independent of the entity-exists token.</summary>
	/// <remarks>
	/// <see cref="IWorkflowEntityStore.GetEntityAsync"/> cannot answer this: it returns <see langword="null"/> for
	/// an entity with no exists token whether or not the row itself was ever deleted (see
	/// <see cref="GetEntity_WithoutTheExistsToken_ReturnsNull_SoExistenceIsDecidedInSql"/>), so an apply test needs
	/// a check that reads the table directly instead.
	/// </remarks>
	private async Task<bool> InstanceRowExistsAsync(string instanceId, CancellationToken cancellationToken)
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
				command.Parameters.AddWithValue("HUB", _store.HubName);
				command.Parameters.AddWithValue("INSTANCE_ID", instanceId);
				long count = (long)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
				return count > 0;
			}
		}
	}

	/// <summary>
	/// Sets an instance's <c>LOCK_TOKEN</c> directly, simulating a claim that outlived its checkpoint — the one
	/// state <see cref="SeedEntityAsync"/> cannot produce, since its own checkpoint always clears the token it
	/// claims with.
	/// </summary>
	private async Task SetLockTokenAsync(string instanceId, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new(
				"""
				UPDATE WORKFLOW.INSTANCES SET LOCK_TOKEN = @LOCK_TOKEN, LOCKED_UNTIL = CURRENT_TIMESTAMP + INTERVAL '5 minutes'
				WHERE HUB = @HUB AND INSTANCE_ID = @INSTANCE_ID
				""",
				connection);
			await using (command.ConfigureAwait(false))
			{
				command.Parameters.AddWithValue("LOCK_TOKEN", Guid.NewGuid());
				command.Parameters.AddWithValue("HUB", _store.HubName);
				command.Parameters.AddWithValue("INSTANCE_ID", instanceId);
				await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}
		}
	}

	private async Task SeedEntityAsync(string instanceId, string? state, bool exists, string? lockedBy = null, int backlog = 0)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string executionId = Guid.NewGuid().ToString("N");
		DateTime executionCreatedAt = DateTime.UtcNow;

		List<string> fields = [];
		if (exists)
		{
			fields.Add(EntityStatusTokens.EXISTS);
		}

		if (lockedBy is not null)
		{
			fields.Add(EntityStatusTokens.LOCKED_BY + lockedBy + "\"");
		}

		if (backlog > 0)
		{
			fields.Add(EntityStatusTokens.BACKLOG + backlog.ToString(System.Globalization.CultureInfo.InvariantCulture));
		}

		string customStatus = "{" + string.Join(',', fields) + "}";

		await Seeder.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			ExecutionCreatedAt = executionCreatedAt,
			Name = "EntityHost",
			Version = "1.0",
			StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
			DedupeStatuses = [],
		}, ct).ConfigureAwait(false);

		WorkflowWorkItemKind claimKind = EntityInstanceId.IsEntity(instanceId) ? WorkflowWorkItemKind.Entity : WorkflowWorkItemKind.Workflow;
		WorkflowClaim claim = (await Seeder.TryClaimWorkflowAsync(claimKind, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false))!;

		// ONE checkpoint, which is itself the rotation: a continue-as-new mints the next execution inside the same
		// claim it was decided in. Splitting it in two would release the lease on the first and fail the second.
		string nextExecutionId = Guid.NewGuid().ToString("N");
		DateTime nextCreatedAt = DateTime.UtcNow;

		await Seeder.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = instanceId,
			ExecutionId = nextExecutionId,
			ExecutionCreatedAt = nextCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(m => m.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [],
			ContinuedFrom = new PriorWorkflowExecution { ExecutionId = executionId, ExecutionCreatedAt = executionCreatedAt },
			State = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = nextExecutionId },
				Name = "EntityHost",
				Version = "1.0",
				Status = WorkflowStatus.Running,
				CreatedTime = nextCreatedAt,
				LastUpdatedTime = DateTime.UtcNow,
				CustomStatus = customStatus,
				Input = state,
			},
		}, ct).ConfigureAwait(false);
	}
}

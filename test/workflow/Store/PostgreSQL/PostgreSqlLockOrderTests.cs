// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves, with raw PostgreSQL sessions that hold rows while the store's calls wait for them, the order in which the schema's
/// write routines take their row locks, and how a call ends when it meets a row it cannot wait for.
/// </summary>
/// <remarks>
/// <para>
/// Every test follows one shape. A raw session holds a row, the call under test is started through the store, and the test
/// waits until the call's own backend is blocked by that session, found through <c>pg_stat_activity</c> and
/// <c>pg_blocking_pids</c> by the application name of this class's data source, before it looks at anything: a probe made
/// earlier would find the rows free because the call had not got there yet, and a test that passes for that reason proves
/// nothing. The call is then released, and the test reads what it left. Every wait is bounded, every session is disposed
/// before the test ends, and a call still running then is awaited so that nothing is left behind.
/// </para>
/// <para>
/// Row locks are probed from a third session with <c>FOR UPDATE NOWAIT</c> or <c>FOR UPDATE SKIP LOCKED</c>, which never
/// wait and which the probe rolls back before the held row is released, so that the probe cannot hold a row the call needs.
/// </para>
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is fixed and literal; every value is parameterized.")]
public sealed partial class PostgreSqlLockOrderTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
	private const string WORKFLOW_NAME = "LockOrderWorkflow";
	private const string ENTITY_TYPE_NAME = "LockOrderEntity";
	private const string VERSION = "1.0";
	private const string START_PAYLOAD = """{"eventType":"ExecutionStarted"}""";
	private const string EVENT_PAYLOAD = """{"eventType":"EventRaised","probe":"lock-order"}""";
	private const string STEP_SCHEDULED_PAYLOAD = """{"eventType":"StepScheduled"}""";
	private const string STEP_COMPLETED_PAYLOAD = """{"eventType":"StepCompleted"}""";

	private const string LOCK_NOT_AVAILABLE_SQL_STATE = "55P03";

	private const string SEND_PROCEDURE = "SP_SEND_MESSAGES";
	private const string CHECKPOINT_PROCEDURE = "SP_CHECKPOINT_WORKFLOW";
	private const string COMPLETE_STEP_PROCEDURE = "SP_COMPLETE_STEP";
	private const string DELETE_HUB_PROCEDURE = "SP_DELETE_HUB";
	private const string DEADLOCK_SQL_STATE = "40P01";

	private const int WAIT_SECONDS = 30;
	private const int POLL_MILLISECONDS = 25;
	private const int CLAIM_TIMEOUT_SECONDS = 10;
	private const int MAX_POOL_SIZE = 20;
	private const int ORDERED_SEND_TARGETS = 9;
	private const int CHECKPOINT_PLAIN_TARGETS = 8;

	private NpgsqlDataSource? _dataSource;
	private PostgreSqlWorkflowStore? _store;
	private string _applicationName = string.Empty;
	private string _hub = string.Empty;

	/// <summary>The visibility columns of an instance, which a call that touched the instance moves.</summary>
	/// <param name="PendingAt">The earliest undelivered message, or <see langword="null"/>.</param>
	/// <param name="VisibleAt">When the instance can next be claimed, or <see langword="null"/>.</param>
	private sealed record Visibility(DateTime? PendingAt, DateTime? VisibleAt);

	/// <summary>What deleting a hub did while a session that behaves like a checkpoint held one of its instances.</summary>
	/// <param name="ExecutionRowFreeWhileWaiting">Whether the instance's execution row could be taken without waiting while the deletion waited for the instance row.</param>
	/// <param name="UpsertAbort">The error the session's write to the execution row ended with, or <see langword="null"/> when it succeeded.</param>
	/// <param name="DeleteAbort">The error the hub deletion ended with, or <see langword="null"/> when it succeeded.</param>
	/// <param name="RowsLeft">How many rows of the hub, and the hub's own row, remain after both calls.</param>
	private sealed record HubDeleteOutcome(bool ExecutionRowFreeWhileWaiting, Exception? UpsertAbort, Exception? DeleteAbort, long RowsLeft)
	{
		/// <summary>Gets a value indicating whether either call ended in a deadlock.</summary>
		public bool Deadlocked => IsDeadlock(UpsertAbort) || IsDeadlock(DeleteAbort);

		/// <summary>Formats the outcome as the one line the report file gets.</summary>
		public string Describe() => string.Create(
			CultureInfo.InvariantCulture,
			$"LockOrder DeleteHub while a checkpoint holds an instance: execution row free while waiting {ExecutionRowFreeWhileWaiting}; checkpoint write {(UpsertAbort is null ? "done" : UpsertAbort.GetType().Name)}; hub deletion {(DeleteAbort is null ? "done" : DeleteAbort.GetType().Name)}; deadlock {Deadlocked}; rows left {RowsLeft}.");

		private static bool IsDeadlock(Exception? exception)
		{
			PostgresException? postgres = exception as PostgresException ?? exception?.InnerException as PostgresException;
			string? sqlState = (exception as WorkflowStoreException)?.ProviderErrorCode ?? postgres?.SqlState;
			return string.Equals(sqlState, DEADLOCK_SQL_STATE, StringComparison.Ordinal);
		}
	}

	/// <summary>What the rows looked like while a call, which had met a key that appeared during its wait and was held, waited for that key.</summary>
	/// <param name="EventMessages">How many messages of the call were in the hub, as a third session sees it.</param>
	/// <param name="Held">The visibility of the key the first raw session had held, as a third session sees it.</param>
	/// <param name="Late">The visibility of the key that appeared, as a third session sees it.</param>
	/// <param name="HeldRowFree">Whether a <c>FOR UPDATE NOWAIT</c> on the key the first raw session had held took it.</param>
	/// <param name="OwnRowFree">Whether a <c>FOR UPDATE NOWAIT</c> on the row of the instance the call checkpoints took it, or <see langword="null"/> for a send.</param>
	private sealed record BlockedObservation(long EventMessages, Visibility Held, Visibility Late, bool HeldRowFree, bool? OwnRowFree);

	/// <summary>What a call did while a key appeared during its wait, and what the rows looked like before, during the wait for that key, and after.</summary>
	/// <param name="Abort">The exception the call ended with, or <see langword="null"/> when it succeeded.</param>
	/// <param name="WhileBlocked">What the rows looked like while the call waited for the holder of the key that appeared, or <see langword="null"/> when it never waited for it.</param>
	/// <param name="HeldBefore">The visibility of the key the raw session held, before the call.</param>
	/// <param name="HeldAfter">The visibility of the key the raw session held, after the call.</param>
	/// <param name="LateBefore">The visibility of the key that appeared, as created.</param>
	/// <param name="LateAfter">The visibility of the key that appeared, after the call.</param>
	/// <param name="EventMessages">How many messages the call left in the hub.</param>
	/// <param name="EventAt">The availability time the call gave its messages.</param>
	private sealed record LateKeyOutcome(
		Exception? Abort,
		BlockedObservation? WhileBlocked,
		Visibility HeldBefore,
		Visibility HeldAfter,
		Visibility LateBefore,
		Visibility LateAfter,
		long EventMessages,
		DateTime EventAt);

	/// <summary>A raw connection with an open transaction, whose process id the test uses to recognise what it blocks.</summary>
	/// <param name="connection">The open connection, which the session owns from now on.</param>
	private sealed class RawSession(NpgsqlConnection connection) : IAsyncDisposable
	{
		private NpgsqlTransaction? _transaction;

		/// <summary>Gets the process id of the session's backend, once <see cref="BeginAsync"/> has run.</summary>
		public int ProcessId { get; private set; }

		public async Task BeginAsync(CancellationToken cancellationToken)
		{
			NpgsqlCommand command = new("SELECT PG_BACKEND_PID()", connection);
			await using (command.ConfigureAwait(false))
			{
				object? processId = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
				ProcessId = Convert.ToInt32(processId, CultureInfo.InvariantCulture);
			}

			_transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
		}

		public NpgsqlCommand CreateCommand(string sql) => new(sql, connection, _transaction);

		public async Task CommitAsync(CancellationToken cancellationToken)
		{
			if (_transaction is not null)
			{
				await _transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
				await _transaction.DisposeAsync().ConfigureAwait(false);
				_transaction = null;
			}
		}

		public async Task RollbackAsync(CancellationToken cancellationToken)
		{
			if (_transaction is not null)
			{
				await _transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
				await _transaction.DisposeAsync().ConfigureAwait(false);
				_transaction = null;
			}
		}

		public async ValueTask DisposeAsync()
		{
			if (_transaction is not null)
			{
				try
				{
					await _transaction.RollbackAsync().ConfigureAwait(false);
				}
				catch (NpgsqlException)
				{
					// The connection is gone, and with it the transaction and its locks.
				}

				await _transaction.DisposeAsync().ConfigureAwait(false);
				_transaction = null;
			}

			await connection.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		_applicationName = $"lockorder-{Guid.NewGuid():N}";
		NpgsqlConnectionStringBuilder builder = new(fixture.ConnectionString)
		{
			ApplicationName = _applicationName,
			IncludeErrorDetail = true,
			MaxPoolSize = MAX_POOL_SIZE,
		};

		_dataSource = new NpgsqlDataSourceBuilder(builder.ConnectionString).Build();
		_hub = $"lockorder-{Guid.NewGuid():N}";
		PostgreSqlWorkflowStoreOptions options = new()
		{
			HubName = _hub,
			EnableListenNotify = false,

			// Every claim made in setup is held for the whole test.
			LeaseDuration = TimeSpan.FromMinutes(10),
		};

		_store = new PostgreSqlWorkflowStore(_dataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await _store.CreateIfNotExistsAsync().ConfigureAwait(false);
		await _store.StartAsync().ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_store is not null)
		{
			await _store.StopAsync(isForced: true).ConfigureAwait(false);
			await _store.DeleteAsync().ConfigureAwait(false);
			await _store.DisposeAsync().ConfigureAwait(false);
		}

		if (_dataSource is not null)
		{
			await _dataSource.DisposeAsync().ConfigureAwait(false);
		}

		GC.SuppressFinalize(this);
	}

	/// <summary>Gets the store under test. Every SPI member is implemented explicitly, so it is only reachable through the interface.</summary>
	private IWorkflowStore Store => _store!;

	private IWorkflowEntityStore Entities => _store!;
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Data;
using System.Diagnostics;

namespace GoldBull.PostgreSQL;

/// <summary>
/// Tests of the advisory lock helpers against a real PostgreSQL server. Each test uses keys of its own and a data source of its own, and reads
/// the server's lock table through a connection that is in no pool.
/// </summary>
/// <param name="fixture">The shared PostgreSQL server.</param>
[Trait("Category", "Docker")]
[Collection(nameof(PostgreSqlCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AdvisoryLockDockerTests(PostgreSqlContainerFixture fixture)
{
	/// <summary>The resource type of every composite key the tests use.</summary>
	private const int RESOURCE_TYPE = 7;

	/// <summary>How long a test waits for the server to show an expected state before it fails.</summary>
	private static readonly TimeSpan _conditionTimeout = TimeSpan.FromSeconds(10);

	/// <summary>
	/// A disposed session lock is gone from the server at once, although its pooled connection stays open and is reset only when it is next used.
	/// </summary>
	[Theory]
	[InlineData(1001L, false)]
	[InlineData(1002L, true)]
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The synchronous disposal is what is tested.")]
	public async Task Dispose_ReleasesTheSessionLockOnTheServerAtOnce(long key, bool asynchronously)
	{
		string connectionString = fixture.RequireConnectionString();
		await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(connectionString);
		AdvisoryLock advisoryLock = await dataSource.AcquireAdvisoryLockAsync(key, TestContext.Current.CancellationToken);
		Assert.Equal(1L, await CountHoldersAsync(connectionString, key));

		if (asynchronously)
		{
			await advisoryLock.DisposeAsync();
		}
		else
		{
			advisoryLock.Dispose();
		}

		Assert.Equal(0L, await CountHoldersAsync(connectionString, key));
	}

	/// <summary>
	/// Disposing a transaction lock, whose transaction ends before the explicit release runs, releases the lock and does not throw.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_OfATransactionLock_ReleasesTheLock()
	{
		const long key = 1003L;
		string connectionString = fixture.RequireConnectionString();
		await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(connectionString);
		AdvisoryTransactionLock transactionLock = await dataSource.AcquireAdvisoryTransactionLockAsync(key, TestContext.Current.CancellationToken);
		Assert.Equal(1L, await CountHoldersAsync(connectionString, key));

		await transactionLock.DisposeAsync();

		Assert.Equal(0L, await CountHoldersAsync(connectionString, key));
	}

	/// <summary>
	/// A release that the server refuses (the session is in an aborted transaction) is reported, and the connection is disposed anyway.
	/// </summary>
	[Theory]
	[InlineData(1004L, false)]
	[InlineData(1005L, true)]
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The synchronous disposal is what is tested.")]
	public async Task Dispose_WhenTheReleaseFails_StillDisposesTheConnection(long key, bool asynchronously)
	{
		string connectionString = new NpgsqlConnectionStringBuilder(fixture.RequireConnectionString()) { NoResetOnClose = true }.ConnectionString;
		await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(connectionString);
		AdvisoryLock advisoryLock = await dataSource.AcquireAdvisoryLockAsync(key, TestContext.Current.CancellationToken);
		NpgsqlConnection connection = advisoryLock.Connection;
		using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
		using NpgsqlCommand failing = new("SELECT 1 / 0", connection, transaction);
		await Assert.ThrowsAsync<PostgresException>(() => failing.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));

		PostgresException failure = asynchronously
			? await Assert.ThrowsAsync<PostgresException>(() => advisoryLock.DisposeAsync().AsTask())
			: Assert.Throws<PostgresException>(advisoryLock.Dispose);

		Assert.Equal(PostgresErrorCodes.InFailedSqlTransaction, failure.SqlState);
		Assert.Equal(ConnectionState.Closed, connection.State);
		Assert.Throws<ObjectDisposedException>(() => advisoryLock.Connection);
		advisoryLock.Dispose();
	}

	/// <summary>
	/// A committed operation is not reported as failed: the server process ends after the commit, so the release at disposal cannot run.
	/// </summary>
	[Theory]
	[InlineData(1006L, false)]
	[InlineData(1007L, true)]
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The synchronous disposal is what is tested.")]
	public async Task Dispose_OfACommittedTransactionLock_WhenTheSessionIsGone_DoesNotThrow(long key, bool asynchronously)
	{
		string connectionString = fixture.RequireConnectionString();
		await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(connectionString);
		AdvisoryTransactionLock transactionLock = await dataSource.AcquireAdvisoryTransactionLockAsync(key, TestContext.Current.CancellationToken);
		NpgsqlConnection connection = transactionLock.Connection;
		await transactionLock.CommitAsync(TestContext.Current.CancellationToken);
		await TerminateAsync(connectionString, connection.ProcessID);

		Exception? failure = asynchronously
			? await Record.ExceptionAsync(() => transactionLock.DisposeAsync().AsTask())
			: Record.Exception(transactionLock.Dispose);

		Assert.Null(failure);
		Assert.Equal(ConnectionState.Closed, connection.State);
	}

	/// <summary>
	/// A release the server refuses after the commit is not reported either, and the session lock taken through the same connection does not
	/// stay behind in the pool.
	/// </summary>
	[Theory]
	[InlineData(1008L, 1009L, false)]
	[InlineData(1010L, 1011L, true)]
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The synchronous disposal is what is tested.")]
	public async Task Dispose_OfACommittedTransactionLock_WhenTheServerRefusesTheRelease_DoesNotThrowOrKeepALock(long key, long sessionKey, bool asynchronously)
	{
		string connectionString = await CreateDatabaseThatRefusesTheReleaseAsync(fixture.RequireConnectionString(), $"refused_{key}");
		await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(connectionString);
		AdvisoryTransactionLock transactionLock = await dataSource.AcquireAdvisoryTransactionLockAsync(key, TestContext.Current.CancellationToken);
		NpgsqlConnection connection = transactionLock.Connection;
		await transactionLock.CommitAsync(TestContext.Current.CancellationToken);
		await connection.AcquireAdvisoryLockAsync(sessionKey, TestContext.Current.CancellationToken);

		Exception? failure = asynchronously
			? await Record.ExceptionAsync(() => transactionLock.DisposeAsync().AsTask())
			: Record.Exception(transactionLock.Dispose);

		Assert.Null(failure);
		await WaitForNoHolderAsync(connectionString, sessionKey);
	}

	/// <summary>
	/// A transaction lock on a connection the caller created from a connection string clears that connection's pool too.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_OfATransactionLockOnTheCallersConnection_WhenTheServerRefusesTheRelease_KeepsNoLock()
	{
		const long key = 1014L;
		const long sessionKey = 1015L;
		string connectionString = await CreateDatabaseThatRefusesTheReleaseAsync(fixture.RequireConnectionString(), $"refused_{key}");
		using NpgsqlConnection connection = new(connectionString);
		await connection.OpenAsync(TestContext.Current.CancellationToken);
		AdvisoryTransactionLock transactionLock = await connection.AcquireAdvisoryTransactionLockAsync(key, TestContext.Current.CancellationToken);
		await transactionLock.CommitAsync(TestContext.Current.CancellationToken);
		await connection.AcquireAdvisoryLockAsync(sessionKey, TestContext.Current.CancellationToken);

		await transactionLock.DisposeAsync();

		await WaitForNoHolderAsync(connectionString, sessionKey);
	}

	/// <summary>
	/// A session lock still reports a refused release, and its connection does not go back to the pool with the lock held.
	/// </summary>
	[Theory]
	[InlineData(1012L, false)]
	[InlineData(1013L, true)]
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "The synchronous disposal is what is tested.")]
	public async Task Dispose_WhenTheServerRefusesTheRelease_LeavesNoLockOnAPooledConnection(long key, bool asynchronously)
	{
		string connectionString = new NpgsqlConnectionStringBuilder(fixture.RequireConnectionString()) { NoResetOnClose = true }.ConnectionString;
		await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(connectionString);
		AdvisoryLock advisoryLock = await dataSource.AcquireAdvisoryLockAsync(key, TestContext.Current.CancellationToken);
		using NpgsqlTransaction transaction = await AbortATransactionAsync(advisoryLock.Connection);

		if (asynchronously)
		{
			await Assert.ThrowsAsync<PostgresException>(() => advisoryLock.DisposeAsync().AsTask());
		}
		else
		{
			Assert.Throws<PostgresException>(advisoryLock.Dispose);
		}

		await WaitForNoHolderAsync(connectionString, key);
	}

	/// <summary>
	/// Creates a database in which the release is refused with a permission error, which leaves the session healthy, and a login for it
	/// whose pooled sessions are not reset.
	/// </summary>
	/// <param name="connectionString">The connection string of the server's administrator.</param>
	/// <param name="name">The name of the database and of the login.</param>
	/// <returns>The connection string of the login to the database.</returns>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The name is built from a number of the test.")]
	private static async Task<string> CreateDatabaseThatRefusesTheReleaseAsync(string connectionString, string name)
	{
		NpgsqlConnectionStringBuilder administrator = new(connectionString) { Pooling = false };
		await ExecuteAsync(administrator.ConnectionString, $"CREATE DATABASE {name}").ConfigureAwait(false);
		await ExecuteAsync(administrator.ConnectionString, $"CREATE ROLE {name} LOGIN PASSWORD '{name}'").ConfigureAwait(false);
		administrator.Database = name;
		await ExecuteAsync(administrator.ConnectionString, "REVOKE EXECUTE ON FUNCTION pg_advisory_unlock_all() FROM PUBLIC").ConfigureAwait(false);

		return new NpgsqlConnectionStringBuilder(connectionString) { Database = name, Username = name, Password = name, NoResetOnClose = true }.ConnectionString;

		static async Task ExecuteAsync(string target, string sql)
		{
			NpgsqlConnection connection = new(target);
			await using (connection.ConfigureAwait(false))
			{
				await connection.OpenAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
				NpgsqlCommand command = new(sql, connection);
				await using (command.ConfigureAwait(false))
				{
					_ = await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
				}
			}
		}
	}

	/// <summary>Begins a transaction and fails a statement in it, so that the server refuses every later command of the session.</summary>
	/// <param name="connection">The connection to use.</param>
	/// <returns>The aborted transaction.</returns>
	private static async Task<NpgsqlTransaction> AbortATransactionAsync(NpgsqlConnection connection)
	{
		NpgsqlTransaction transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		NpgsqlCommand failing = new("SELECT 1 / 0", connection, transaction);
		await using (failing.ConfigureAwait(false))
		{
			await Assert.ThrowsAsync<PostgresException>(() => failing.ExecuteNonQueryAsync(TestContext.Current.CancellationToken)).ConfigureAwait(false);
		}

		return transaction;
	}

	/// <summary>Ends a server process and waits until it is gone.</summary>
	/// <param name="connectionString">The connection string of the server.</param>
	/// <param name="processId">The process id of the session to end.</param>
	/// <returns>A task that completes when the server no longer lists the process.</returns>
	private static async Task TerminateAsync(string connectionString, int processId)
	{
		NpgsqlConnection observer = new(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
		await using (observer.ConfigureAwait(false))
		{
			await observer.OpenAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			NpgsqlCommand command = new("SELECT pg_terminate_backend(@pid, 10000)", observer);
			await using (command.ConfigureAwait(false))
			{
				_ = command.Parameters.AddWithValue("pid", processId);
				Assert.True((bool)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))!);
			}
		}
	}

	/// <summary>Waits until no session holds the advisory lock of a key: a closed session releases its locks a moment later.</summary>
	/// <param name="connectionString">The connection string of the server.</param>
	/// <param name="key">The lock key.</param>
	/// <returns>A task that completes when the lock is free.</returns>
	private static async Task WaitForNoHolderAsync(string connectionString, long key)
	{
		Stopwatch waited = Stopwatch.StartNew();
		while (await CountHoldersAsync(connectionString, key).ConfigureAwait(false) != 0)
		{
			Assert.True(waited.Elapsed < _conditionTimeout, $"The advisory lock {key} was still held after {_conditionTimeout}.");
			await Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// A refused attempt to take a transaction lock gives the connection it opened back to the pool.
	/// </summary>
	[Theory]
	[InlineData(2001, false, false)]
	[InlineData(2002, true, false)]
	[InlineData(2003, false, true)]
	[InlineData(2004, true, true)]
	public async Task TryAcquireTransactionLockAsync_WhenTheLockIsHeld_LeavesNoBusyConnection(int key, bool shared, bool composite)
	{
		string connectionString = fixture.RequireConnectionString();
		using NpgsqlConnection holder = await HoldAsync(connectionString, key, composite);
		using NpgsqlDataSource dataSource = CreateSingleConnectionDataSource(connectionString);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		Task<AdvisoryTransactionLock?> attempt = (shared, composite) switch
		{
			(false, false) => dataSource.TryAcquireAdvisoryTransactionLockAsync(key, cancellationToken),
			(true, false) => dataSource.TryAcquireSharedAdvisoryTransactionLockAsync(key, cancellationToken),
			(false, true) => dataSource.TryAcquireAdvisoryTransactionLockAsync(RESOURCE_TYPE, key, cancellationToken),
			(true, true) => dataSource.TryAcquireSharedAdvisoryTransactionLockAsync(RESOURCE_TYPE, key, cancellationToken)
		};
		AdvisoryTransactionLock? refused = await attempt.ConfigureAwait(true);

		Assert.Null(refused);
		await AssertTheConnectionIsFreeAsync(dataSource);
	}

	/// <summary>
	/// A blocking acquisition of a transaction lock that is canceled while it waits gives the connection it opened back to the pool.
	/// </summary>
	[Theory]
	[InlineData(2011, false, false)]
	[InlineData(2012, true, false)]
	[InlineData(2013, false, true)]
	[InlineData(2014, true, true)]
	public async Task AcquireTransactionLockAsync_WhenCanceledWhileWaiting_LeavesNoBusyConnection(int key, bool shared, bool composite)
	{
		string connectionString = fixture.RequireConnectionString();
		using NpgsqlConnection holder = await HoldAsync(connectionString, key, composite);
		using NpgsqlDataSource dataSource = CreateSingleConnectionDataSource(connectionString);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

		Task<AdvisoryTransactionLock> pending = (shared, composite) switch
		{
			(false, false) => dataSource.AcquireAdvisoryTransactionLockAsync(key, cancellation.Token),
			(true, false) => dataSource.AcquireSharedAdvisoryTransactionLockAsync(key, cancellation.Token),
			(false, true) => dataSource.AcquireAdvisoryTransactionLockAsync(RESOURCE_TYPE, key, cancellation.Token),
			(true, true) => dataSource.AcquireSharedAdvisoryTransactionLockAsync(RESOURCE_TYPE, key, cancellation.Token)
		};
		await WaitForAWaiterAsync(connectionString, key);
		await cancellation.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
		await AssertTheConnectionIsFreeAsync(dataSource);
	}

	/// <summary>
	/// A blocking lock command waits past the command timeout of its connection and completes when the holder releases the key.
	/// </summary>
	[Theory]
	[InlineData(3001, false, false, false)]
	[InlineData(3002, false, true, false)]
	[InlineData(3003, false, false, true)]
	[InlineData(3004, false, true, true)]
	[InlineData(3005, true, false, false)]
	[InlineData(3006, true, true, false)]
	[InlineData(3007, true, false, true)]
	[InlineData(3008, true, true, true)]
	public async Task AcquireAdvisoryLockAsync_WhenTheLockIsHeldPastTheCommandTimeout_KeepsWaiting(int key, bool transactional, bool shared, bool composite)
	{
		string connectionString = fixture.RequireConnectionString();
		using NpgsqlConnection holder = await HoldAsync(connectionString, key, composite);
		using NpgsqlConnection waiter = new(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false, CommandTimeout = 1 }.ConnectionString);
		await waiter.OpenAsync(TestContext.Current.CancellationToken);
		using NpgsqlTransaction? transaction = transactional ? await waiter.BeginTransactionAsync(TestContext.Current.CancellationToken) : null;
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		Task pending = (shared, composite) switch
		{
			(false, false) => transaction?.AcquireAdvisoryLockAsync(key, cancellationToken) ?? waiter.AcquireAdvisoryLockAsync(key, cancellationToken),
			(true, false) => transaction?.AcquireSharedAdvisoryLockAsync(key, cancellationToken) ?? waiter.AcquireSharedAdvisoryLockAsync(key, cancellationToken),
			(false, true) => transaction?.AcquireAdvisoryLockAsync(RESOURCE_TYPE, key, cancellationToken) ?? waiter.AcquireAdvisoryLockAsync(RESOURCE_TYPE, key, cancellationToken),
			(true, true) => transaction?.AcquireSharedAdvisoryLockAsync(RESOURCE_TYPE, key, cancellationToken) ?? waiter.AcquireSharedAdvisoryLockAsync(RESOURCE_TYPE, key, cancellationToken)
		};
		await WaitForAWaiterAsync(connectionString, key);
		Task first = await Task.WhenAny(pending, Task.Delay(TimeSpan.FromSeconds(2), cancellationToken));

		Assert.False(first == pending, $"The call ended while the lock was held: {pending.Exception?.GetBaseException().Message}");
		await holder.ReleaseAllAdvisoryLocksAsync(cancellationToken);
		await pending.WaitAsync(_conditionTimeout, cancellationToken);
	}

	/// <summary>Creates a data source whose pool holds one connection, so that a connection that is not given back is noticed.</summary>
	/// <param name="connectionString">The connection string of the server.</param>
	/// <returns>The data source.</returns>
	private static NpgsqlDataSource CreateSingleConnectionDataSource(string connectionString)
		=> NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = 1, Timeout = 3 }.ConnectionString);

	/// <summary>Fails when the only connection of the pool is still in use: opening another one then times out.</summary>
	/// <param name="dataSource">A data source made by <see cref="CreateSingleConnectionDataSource"/>.</param>
	/// <returns>A task that completes when a connection was opened and given back.</returns>
	private static async Task AssertTheConnectionIsFreeAsync(NpgsqlDataSource dataSource)
	{
		Exception? failure = await Record.ExceptionAsync(async () =>
		{
			NpgsqlConnection connection = await dataSource.OpenConnectionAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			await connection.DisposeAsync().ConfigureAwait(false);
		}).ConfigureAwait(false);

		Assert.Null(failure);
	}

	/// <summary>Holds an exclusive session lock on a connection that is in no pool, until the connection is disposed.</summary>
	/// <param name="connectionString">The connection string of the server.</param>
	/// <param name="key">The lock key, or the resource identifier of the composite key.</param>
	/// <param name="composite">Whether to hold the composite key (<see cref="RESOURCE_TYPE"/>, <paramref name="key"/>) instead of the 64-bit key.</param>
	/// <returns>The connection that holds the lock.</returns>
	private static async Task<NpgsqlConnection> HoldAsync(string connectionString, int key, bool composite)
	{
		NpgsqlConnection holder = new(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
		await holder.OpenAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		if (composite)
		{
			await holder.AcquireAdvisoryLockAsync(RESOURCE_TYPE, key, TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
		else
		{
			await holder.AcquireAdvisoryLockAsync((long)key, TestContext.Current.CancellationToken).ConfigureAwait(false);
		}

		return holder;
	}

	/// <summary>Waits until the server shows a session that waits for the advisory lock with the given key or resource identifier.</summary>
	/// <param name="connectionString">The connection string of the server.</param>
	/// <param name="key">The lock key, or the resource identifier of the composite key.</param>
	/// <returns>A task that completes when a waiter is there.</returns>
	private static async Task WaitForAWaiterAsync(string connectionString, int key)
	{
		NpgsqlConnection observer = new(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
		await using (observer.ConfigureAwait(false))
		{
			await observer.OpenAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			NpgsqlCommand command = new("SELECT EXISTS (SELECT 1 FROM pg_locks WHERE locktype = 'advisory' AND objid::bigint = @key AND NOT granted)", observer);
			await using (command.ConfigureAwait(false))
			{
				_ = command.Parameters.AddWithValue("key", (long)key);
				Stopwatch waited = Stopwatch.StartNew();
				while (!(bool)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))!)
				{
					Assert.True(waited.Elapsed < _conditionTimeout, $"No session waited for the advisory lock {key} within {_conditionTimeout}.");
					await Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken).ConfigureAwait(false);
				}
			}
		}
	}

	/// <summary>Counts the sessions that hold the advisory lock of a 64-bit key below 2^31, through a connection of its own that is in no pool.</summary>
	/// <param name="connectionString">The connection string of the server.</param>
	/// <param name="key">The lock key.</param>
	/// <returns>The number of rows the server's lock table has for the key.</returns>
	private static async Task<long> CountHoldersAsync(string connectionString, long key)
	{
		NpgsqlConnection observer = new(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
		await using (observer.ConfigureAwait(false))
		{
			await observer.OpenAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			NpgsqlCommand command = new("SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND classid = 0 AND objid::bigint = @key AND objsubid = 1", observer);
			await using (command.ConfigureAwait(false))
			{
				_ = command.Parameters.AddWithValue("key", key);
				return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))!;
			}
		}
	}
}

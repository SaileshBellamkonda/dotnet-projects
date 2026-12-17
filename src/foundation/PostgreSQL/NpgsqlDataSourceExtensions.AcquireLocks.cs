// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.PostgreSQL;

public static partial class NpgsqlDataSourceExtensions
{
	// CA1034 fires on the compiler-generated wrapper type behind every extension(...) block; RCS1263 does not
	// recognize a <param> tag on the extension's own receiver parameter. Both are false positives specific to
	// this C# 14 syntax, not yet understood by these analyzer versions.
#pragma warning disable CA1034, RCS1263
	extension(NpgsqlDataSource dataSource)
	{
		/// <summary>
		/// Acquires an exclusive PostgreSQL session-level advisory lock identified by <paramref name="lockKey"/>,
		/// blocking until the lock is available.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryLock"/> holding the open connection.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The returned <see cref="AdvisoryLock"/> must be disposed to release the lock and close the connection.</para>
		/// <para>
		/// No command timeout applies to the wait: it ends when the lock is granted, when <paramref name="cancellationToken"/> is canceled,
		/// or when the server stops the statement (<c>lock_timeout</c>, <c>statement_timeout</c> or a detected deadlock).
		/// </para>
		/// </remarks>
		public async Task<AdvisoryLock> AcquireAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);

			NpgsqlConnection connection = await dataSource.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				await connection.AcquireAdvisoryLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
				return new(connection) { OwningDataSource = dataSource };
			}
			catch
			{
				await connection.DisposeAsync().ConfigureAwait(false);
				throw;
			}
		}

		/// <summary>
		/// Acquires an exclusive PostgreSQL session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>), blocking until the lock is available.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryLock"/> holding the open connection.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The returned <see cref="AdvisoryLock"/> must be disposed to release the lock and close the connection.</para>
		/// <para>
		/// No command timeout applies to the wait: it ends when the lock is granted, when <paramref name="cancellationToken"/> is canceled,
		/// or when the server stops the statement (<c>lock_timeout</c>, <c>statement_timeout</c> or a detected deadlock).
		/// </para>
		/// </remarks>
		public async Task<AdvisoryLock> AcquireAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);

			NpgsqlConnection connection = await dataSource.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				await connection.AcquireAdvisoryLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
				return new(connection) { OwningDataSource = dataSource };
			}
			catch
			{
				await connection.DisposeAsync().ConfigureAwait(false);
				throw;
			}
		}

		/// <summary>
		/// Acquires a shared PostgreSQL session-level advisory lock identified by <paramref name="lockKey"/>,
		/// blocking until the lock is available.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryLock"/> holding the open connection.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Multiple sessions may hold a shared advisory lock simultaneously. The returned <see cref="AdvisoryLock"/> must be disposed to release the lock.</para>
		/// <para>
		/// No command timeout applies to the wait: it ends when the lock is granted, when <paramref name="cancellationToken"/> is canceled,
		/// or when the server stops the statement (<c>lock_timeout</c>, <c>statement_timeout</c> or a detected deadlock).
		/// </para>
		/// </remarks>
		public async Task<AdvisoryLock> AcquireSharedAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);

			NpgsqlConnection connection = await dataSource.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				await connection.AcquireSharedAdvisoryLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
				return new(connection) { OwningDataSource = dataSource };
			}
			catch
			{
				await connection.DisposeAsync().ConfigureAwait(false);
				throw;
			}
		}

		/// <summary>
		/// Acquires a shared PostgreSQL session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>), blocking until the lock is available.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryLock"/> holding the open connection.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Multiple sessions may hold a shared advisory lock simultaneously. The returned <see cref="AdvisoryLock"/> must be disposed to release the lock.</para>
		/// <para>
		/// No command timeout applies to the wait: it ends when the lock is granted, when <paramref name="cancellationToken"/> is canceled,
		/// or when the server stops the statement (<c>lock_timeout</c>, <c>statement_timeout</c> or a detected deadlock).
		/// </para>
		/// </remarks>
		public async Task<AdvisoryLock> AcquireSharedAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);

			NpgsqlConnection connection = await dataSource.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				await connection.AcquireSharedAdvisoryLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
				return new(connection) { OwningDataSource = dataSource };
			}
			catch
			{
				await connection.DisposeAsync().ConfigureAwait(false);
				throw;
			}
		}

		/// <summary>
		/// Acquires an exclusive PostgreSQL transaction-scoped advisory lock identified by <paramref name="lockKey"/>,
		/// blocking until the lock is available. The lock is automatically released when the transaction ends.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryTransactionLock"/> holding the
		/// open connection and active transaction.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Commit or roll back the transaction via <see cref="AdvisoryTransactionLock.CommitAsync"/> or
		/// <see cref="AdvisoryTransactionLock.RollbackAsync(CancellationToken)"/>, then dispose the instance to close the connection.</para>
		/// <para>The connection that the method opens is disposed when the acquisition throws, cancellation included.</para>
		/// <para>
		/// No command timeout applies to the wait: it ends when the lock is granted, when <paramref name="cancellationToken"/> is canceled,
		/// or when the server stops the statement (<c>lock_timeout</c>, <c>statement_timeout</c> or a detected deadlock).
		/// </para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock> AcquireAdvisoryTransactionLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);

			return await dataSource.AcquireOnOwnedConnectionAsync(connection => connection.AcquireAdvisoryTransactionLockAsync(lockKey, cancellationToken), cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// Acquires an exclusive PostgreSQL transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>), blocking until the lock is available.
		/// The lock is automatically released when the transaction ends.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryTransactionLock"/> holding the
		/// open connection and active transaction.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Commit or roll back the transaction via <see cref="AdvisoryTransactionLock.CommitAsync"/> or
		/// <see cref="AdvisoryTransactionLock.RollbackAsync(CancellationToken)"/>, then dispose the instance to close the connection.</para>
		/// <para>The connection that the method opens is disposed when the acquisition throws, cancellation included.</para>
		/// <para>
		/// No command timeout applies to the wait: it ends when the lock is granted, when <paramref name="cancellationToken"/> is canceled,
		/// or when the server stops the statement (<c>lock_timeout</c>, <c>statement_timeout</c> or a detected deadlock).
		/// </para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock> AcquireAdvisoryTransactionLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);

			return await dataSource.AcquireOnOwnedConnectionAsync(connection => connection.AcquireAdvisoryTransactionLockAsync(resourceType, resourceId, cancellationToken), cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// Acquires a shared PostgreSQL transaction-scoped advisory lock identified by <paramref name="lockKey"/>,
		/// blocking until the lock is available. The lock is automatically released when the transaction ends.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryTransactionLock"/> holding the
		/// open connection and active transaction.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Multiple sessions may hold a shared transaction-scoped advisory lock simultaneously.</para>
		/// <para>The connection that the method opens is disposed when the acquisition throws, cancellation included.</para>
		/// <para>
		/// No command timeout applies to the wait: it ends when the lock is granted, when <paramref name="cancellationToken"/> is canceled,
		/// or when the server stops the statement (<c>lock_timeout</c>, <c>statement_timeout</c> or a detected deadlock).
		/// </para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock> AcquireSharedAdvisoryTransactionLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);

			return await dataSource.AcquireOnOwnedConnectionAsync(connection => connection.AcquireSharedAdvisoryTransactionLockAsync(lockKey, cancellationToken), cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// Acquires a shared PostgreSQL transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>), blocking until the lock is available.
		/// The lock is automatically released when the transaction ends.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryTransactionLock"/> holding the
		/// open connection and active transaction.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Multiple sessions may hold a shared transaction-scoped advisory lock simultaneously.</para>
		/// <para>The connection that the method opens is disposed when the acquisition throws, cancellation included.</para>
		/// <para>
		/// No command timeout applies to the wait: it ends when the lock is granted, when <paramref name="cancellationToken"/> is canceled,
		/// or when the server stops the statement (<c>lock_timeout</c>, <c>statement_timeout</c> or a detected deadlock).
		/// </para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock> AcquireSharedAdvisoryTransactionLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);

			return await dataSource.AcquireOnOwnedConnectionAsync(connection => connection.AcquireSharedAdvisoryTransactionLockAsync(resourceType, resourceId, cancellationToken), cancellationToken).ConfigureAwait(false);
		}
	}
#pragma warning restore CA1034, RCS1263
}

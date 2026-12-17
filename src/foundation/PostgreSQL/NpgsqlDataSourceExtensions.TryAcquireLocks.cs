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
		/// Attempts to acquire an exclusive PostgreSQL session-level advisory lock identified by <paramref name="lockKey"/>
		/// without blocking, returning immediately if the lock is unavailable.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryLock"/> holding the open connection,
		/// or <see langword="null"/> if the lock was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public async Task<AdvisoryLock?> TryAcquireAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);

			NpgsqlConnection connection = await dataSource.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
			bool lockAcquired = false;
			try
			{
				lockAcquired = await connection.TryAcquireAdvisoryLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
				if (lockAcquired)
				{
					return new(connection) { OwningDataSource = dataSource };
				}
			}
			finally
			{
				if (!lockAcquired)
				{
					await connection.DisposeAsync().ConfigureAwait(false);
				}
			}
			return null;
		}

		/// <summary>
		/// Attempts to acquire an exclusive PostgreSQL session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) without blocking,
		/// returning immediately if the lock is unavailable.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryLock"/> holding the open connection,
		/// or <see langword="null"/> if the lock was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public async Task<AdvisoryLock?> TryAcquireAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);

			NpgsqlConnection connection = await dataSource.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
			bool lockAcquired = false;
			try
			{
				lockAcquired = await connection.TryAcquireAdvisoryLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
				if (lockAcquired)
				{
					return new(connection) { OwningDataSource = dataSource };
				}
			}
			finally
			{
				if (!lockAcquired)
				{
					await connection.DisposeAsync().ConfigureAwait(false);
				}
			}
			return null;
		}

		/// <summary>
		/// Attempts to acquire a shared PostgreSQL session-level advisory lock identified by <paramref name="lockKey"/>
		/// without blocking, returning immediately if the lock is unavailable.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryLock"/> holding the open connection,
		/// or <see langword="null"/> if the lock was already held exclusively by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public async Task<AdvisoryLock?> TryAcquireSharedAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);

			NpgsqlConnection connection = await dataSource.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
			bool lockAcquired = false;
			try
			{
				lockAcquired = await connection.TryAcquireSharedAdvisoryLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
				if (lockAcquired)
				{
					return new(connection) { OwningDataSource = dataSource };
				}
			}
			finally
			{
				if (!lockAcquired)
				{
					await connection.DisposeAsync().ConfigureAwait(false);
				}
			}
			return null;
		}

		/// <summary>
		/// Attempts to acquire a shared PostgreSQL session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) without blocking,
		/// returning immediately if the lock is unavailable.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryLock"/> holding the open connection,
		/// or <see langword="null"/> if the lock was already held exclusively by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public async Task<AdvisoryLock?> TryAcquireSharedAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);

			NpgsqlConnection connection = await dataSource.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
			bool lockAcquired = false;
			try
			{
				lockAcquired = await connection.TryAcquireSharedAdvisoryLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
				if (lockAcquired)
				{
					return new(connection) { OwningDataSource = dataSource };
				}
			}
			finally
			{
				if (!lockAcquired)
				{
					await connection.DisposeAsync().ConfigureAwait(false);
				}
			}
			return null;
		}

		/// <summary>
		/// Attempts to acquire an exclusive PostgreSQL transaction-scoped advisory lock identified by <paramref name="lockKey"/>
		/// without blocking, returning immediately if the lock is unavailable.
		/// The lock is automatically released when the transaction ends.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryTransactionLock"/> holding the open
		/// connection and active transaction, or <see langword="null"/> if the lock was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// <para>The connection that the method opens is disposed when the lock is not acquired or the attempt throws.</para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock?> TryAcquireAdvisoryTransactionLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);

			return await dataSource.AcquireOnOwnedConnectionAsync(connection => connection.TryAcquireAdvisoryTransactionLockAsync(lockKey, cancellationToken), cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// Attempts to acquire an exclusive PostgreSQL transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) without blocking,
		/// returning immediately if the lock is unavailable.
		/// The lock is automatically released when the transaction ends.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryTransactionLock"/> holding the open
		/// connection and active transaction, or <see langword="null"/> if the lock was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// <para>The connection that the method opens is disposed when the lock is not acquired or the attempt throws.</para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock?> TryAcquireAdvisoryTransactionLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);

			return await dataSource.AcquireOnOwnedConnectionAsync(connection => connection.TryAcquireAdvisoryTransactionLockAsync(resourceType, resourceId, cancellationToken), cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// Attempts to acquire a shared PostgreSQL transaction-scoped advisory lock identified by <paramref name="lockKey"/>
		/// without blocking, returning immediately if the lock is unavailable.
		/// The lock is automatically released when the transaction ends.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryTransactionLock"/> holding the open
		/// connection and active transaction, or <see langword="null"/> if the lock was already held exclusively by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// <para>The connection that the method opens is disposed when the lock is not acquired or the attempt throws.</para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock?> TryAcquireSharedAdvisoryTransactionLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);

			return await dataSource.AcquireOnOwnedConnectionAsync(connection => connection.TryAcquireSharedAdvisoryTransactionLockAsync(lockKey, cancellationToken), cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// Attempts to acquire a shared PostgreSQL transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) without blocking,
		/// returning immediately if the lock is unavailable.
		/// The lock is automatically released when the transaction ends.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryTransactionLock"/> holding the open
		/// connection and active transaction, or <see langword="null"/> if the lock was already held exclusively by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// <para>The connection that the method opens is disposed when the lock is not acquired or the attempt throws.</para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock?> TryAcquireSharedAdvisoryTransactionLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);

			return await dataSource.AcquireOnOwnedConnectionAsync(connection => connection.TryAcquireSharedAdvisoryTransactionLockAsync(resourceType, resourceId, cancellationToken), cancellationToken).ConfigureAwait(false);
		}
	}
#pragma warning restore CA1034, RCS1263
}

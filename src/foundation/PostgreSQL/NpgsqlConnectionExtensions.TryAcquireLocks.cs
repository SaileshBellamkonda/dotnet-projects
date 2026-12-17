// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.PostgreSQL;

public static partial class NpgsqlConnectionExtensions
{
	// CA1034 fires on the compiler-generated wrapper type behind every extension(...) block; RCS1263 does not
	// recognize a <param> tag on the extension's own receiver parameter. Both are false positives specific to
	// this C# 14 syntax, not yet understood by these analyzer versions.
#pragma warning disable CA1034, RCS1263
	extension(NpgsqlConnection connection)
	{
		/// <summary>
		/// Attempts to acquire an exclusive session-level advisory lock identified by <paramref name="lockKey"/> on the
		/// connection, returning immediately if the lock is unavailable.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was acquired;
		/// <see langword="false"/> if it was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public Task<bool> TryAcquireAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteScalarAsync<bool>(
					"SELECT pg_try_advisory_lock(@key)",
					parameterConfigurator: parameters => parameters.AddWithValue("key", lockKey),
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Attempts to acquire an exclusive session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection, returning immediately if unavailable.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was acquired;
		/// <see langword="false"/> if it was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public Task<bool> TryAcquireAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteScalarAsync<bool>(
					"SELECT pg_try_advisory_lock(@key1, @key2)",
					parameterConfigurator: parameters =>
					{
						parameters.AddWithValue("key1", resourceType);
						parameters.AddWithValue("key2", resourceId);
					},
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Begins a new transaction and attempts to acquire an exclusive transaction-scoped advisory lock identified by
		/// <paramref name="lockKey"/>, returning <see langword="null"/> if the lock is unavailable.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryTransactionLock"/> if the lock was acquired,
		/// or <see langword="null"/> if it was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// <para>
		/// If the lock is not acquired, the transaction is disposed automatically.
		/// The caller is responsible for committing or rolling back the returned transaction when it is not <see langword="null"/>.
		/// </para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock?> TryAcquireAdvisoryTransactionLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
			bool lockAcquired = false;
			try
			{
				lockAcquired = await transaction.TryAcquireAdvisoryLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
				if (lockAcquired)
				{
					return new(transaction);
				}
			}
			finally
			{
				if (!lockAcquired)
				{
					await transaction.DisposeAsync().ConfigureAwait(false);
				}
			}
			return null;
		}

		/// <summary>
		/// Begins a new transaction and attempts to acquire an exclusive transaction-scoped advisory lock identified by
		/// the composite key (<paramref name="resourceType"/>, <paramref name="resourceId"/>),
		/// returning <see langword="null"/> if the lock is unavailable.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryTransactionLock"/> if the lock was acquired,
		/// or <see langword="null"/> if it was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// <para>
		/// If the lock is not acquired, the transaction is disposed automatically.
		/// The caller is responsible for committing or rolling back the returned transaction when it is not <see langword="null"/>.
		/// </para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock?> TryAcquireAdvisoryTransactionLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
			bool lockAcquired = false;
			try
			{
				lockAcquired = await transaction.TryAcquireAdvisoryLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
				if (lockAcquired)
				{
					return new(transaction);
				}
			}
			finally
			{
				if (!lockAcquired)
				{
					await transaction.DisposeAsync().ConfigureAwait(false);
				}
			}
			return null;
		}

		/// <summary>
		/// Attempts to acquire a shared session-level advisory lock identified by <paramref name="lockKey"/> on the
		/// connection, returning immediately if the lock is unavailable.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was acquired;
		/// <see langword="false"/> if an exclusive lock was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public Task<bool> TryAcquireSharedAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteScalarAsync<bool>(
					"SELECT pg_try_advisory_lock_shared(@key)",
					parameterConfigurator: parameters => parameters.AddWithValue("key", lockKey),
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Attempts to acquire a shared session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection, returning immediately if unavailable.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was acquired;
		/// <see langword="false"/> if an exclusive lock was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public Task<bool> TryAcquireSharedAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteScalarAsync<bool>(
					"SELECT pg_try_advisory_lock_shared(@key1, @key2)",
					parameterConfigurator: parameters =>
					{
						parameters.AddWithValue("key1", resourceType);
						parameters.AddWithValue("key2", resourceId);
					},
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Begins a new transaction and attempts to acquire a shared transaction-scoped advisory lock identified by
		/// <paramref name="lockKey"/>, returning <see langword="null"/> if the lock is unavailable.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryTransactionLock"/> if the lock was acquired,
		/// or <see langword="null"/> if an exclusive lock was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// <para>
		/// If the lock is not acquired, the transaction is disposed automatically.
		/// The caller is responsible for committing or rolling back the returned transaction when it is not <see langword="null"/>.
		/// </para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock?> TryAcquireSharedAdvisoryTransactionLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
			bool lockAcquired = false;
			try
			{
				lockAcquired = await transaction.TryAcquireSharedAdvisoryLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
				if (lockAcquired)
				{
					return new(transaction);
				}
			}
			finally
			{
				if (!lockAcquired)
				{
					await transaction.DisposeAsync().ConfigureAwait(false);
				}
			}
			return null;
		}

		/// <summary>
		/// Begins a new transaction and attempts to acquire a shared transaction-scoped advisory lock identified by
		/// the composite key (<paramref name="resourceType"/>, <paramref name="resourceId"/>),
		/// returning <see langword="null"/> if the lock is unavailable.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryTransactionLock"/> if the lock was acquired,
		/// or <see langword="null"/> if an exclusive lock was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// <para>
		/// If the lock is not acquired, the transaction is disposed automatically.
		/// The caller is responsible for committing or rolling back the returned transaction when it is not <see langword="null"/>.
		/// </para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock?> TryAcquireSharedAdvisoryTransactionLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
			bool lockAcquired = false;
			try
			{
				lockAcquired = await transaction.TryAcquireSharedAdvisoryLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
				if (lockAcquired)
				{
					return new(transaction);
				}
			}
			finally
			{
				if (!lockAcquired)
				{
					await transaction.DisposeAsync().ConfigureAwait(false);
				}
			}
			return null;
		}
	}
#pragma warning restore CA1034, RCS1263
}

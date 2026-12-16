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
		/// Acquires an exclusive session-level advisory lock identified by <paramref name="lockKey"/> on the connection,
		/// blocking until the lock is available.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when the lock has been acquired.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_lock</c>, which blocks until the lock is available.</para>
		/// <para>The lock is held for the duration of the session and must be released explicitly or when the connection is closed.</para>
		/// <para>
		/// No command timeout applies to the wait: it ends when the lock is granted, when <paramref name="cancellationToken"/> is canceled,
		/// or when the server stops the statement (<c>lock_timeout</c>, <c>statement_timeout</c> or a detected deadlock).
		/// </para>
		/// </remarks>
		public Task AcquireAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteNonQueryAsync(
					"SELECT pg_advisory_lock(@key)",
					commandConfigurator: command =>
					{
						command.CommandTimeout = 0;
						command.Parameters.AddWithValue("key", lockKey);
					},
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Acquires an exclusive session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection,
		/// blocking until the lock is available.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when the lock has been acquired.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_lock</c>, which blocks until the lock is available.</para>
		/// <para>The lock is held for the duration of the session and must be released explicitly or when the connection is closed.</para>
		/// <para>
		/// No command timeout applies to the wait: it ends when the lock is granted, when <paramref name="cancellationToken"/> is canceled,
		/// or when the server stops the statement (<c>lock_timeout</c>, <c>statement_timeout</c> or a detected deadlock).
		/// </para>
		/// </remarks>
		public Task AcquireAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteNonQueryAsync(
					"SELECT pg_advisory_lock(@key1, @key2)",
					commandConfigurator: command =>
					{
						command.CommandTimeout = 0;
						command.Parameters.AddWithValue("key1", resourceType);
						command.Parameters.AddWithValue("key2", resourceId);
					},
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Begins a new transaction, acquires an exclusive transaction-scoped advisory lock identified by
		/// <paramref name="lockKey"/>, and returns an <see cref="AdvisoryTransactionLock"/> that wraps both.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryTransactionLock"/> holding the active transaction
		/// and the acquired advisory lock.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_xact_lock</c>; the lock is automatically released when the transaction ends.</para>
		/// <para>
		/// If the lock acquisition fails, the transaction is disposed before the exception propagates.
		/// The caller is responsible for committing or rolling back the returned transaction.
		/// </para>
		/// <para>
		/// No command timeout applies to the wait: it ends when the lock is granted, when <paramref name="cancellationToken"/> is canceled,
		/// or when the server stops the statement (<c>lock_timeout</c>, <c>statement_timeout</c> or a detected deadlock).
		/// </para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock> AcquireAdvisoryTransactionLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				await transaction.AcquireAdvisoryLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
				return new(transaction);
			}
			catch
			{
				await transaction.DisposeAsync().ConfigureAwait(false);
				throw;
			}
		}

		/// <summary>
		/// Begins a new transaction, acquires an exclusive transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>), and returns an <see cref="AdvisoryTransactionLock"/>.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryTransactionLock"/> holding the active transaction
		/// and the acquired advisory lock.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_xact_lock</c>; the lock is automatically released when the transaction ends.</para>
		/// <para>
		/// If the lock acquisition fails, the transaction is disposed before the exception propagates.
		/// The caller is responsible for committing or rolling back the returned transaction.
		/// </para>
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
			ArgumentNullException.ThrowIfNull(connection);

			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				await transaction.AcquireAdvisoryLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
				return new(transaction);
			}
			catch
			{
				await transaction.DisposeAsync().ConfigureAwait(false);
				throw;
			}
		}

		/// <summary>
		/// Acquires a shared session-level advisory lock identified by <paramref name="lockKey"/> on the connection,
		/// blocking until the lock is available.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when the lock has been acquired.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_lock_shared</c>; multiple sessions can hold the shared lock simultaneously.</para>
		/// <para>The lock is held for the duration of the session and must be released explicitly or when the connection is closed.</para>
		/// <para>
		/// No command timeout applies to the wait: it ends when the lock is granted, when <paramref name="cancellationToken"/> is canceled,
		/// or when the server stops the statement (<c>lock_timeout</c>, <c>statement_timeout</c> or a detected deadlock).
		/// </para>
		/// </remarks>
		public Task AcquireSharedAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteNonQueryAsync(
					"SELECT pg_advisory_lock_shared(@key)",
					commandConfigurator: command =>
					{
						command.CommandTimeout = 0;
						command.Parameters.AddWithValue("key", lockKey);
					},
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Acquires a shared session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection,
		/// blocking until the lock is available.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when the lock has been acquired.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_lock_shared</c>; multiple sessions can hold the shared lock simultaneously.</para>
		/// <para>The lock is held for the duration of the session and must be released explicitly or when the connection is closed.</para>
		/// <para>
		/// No command timeout applies to the wait: it ends when the lock is granted, when <paramref name="cancellationToken"/> is canceled,
		/// or when the server stops the statement (<c>lock_timeout</c>, <c>statement_timeout</c> or a detected deadlock).
		/// </para>
		/// </remarks>
		public Task AcquireSharedAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteNonQueryAsync(
					"SELECT pg_advisory_lock_shared(@key1, @key2)",
					commandConfigurator: command =>
					{
						command.CommandTimeout = 0;
						command.Parameters.AddWithValue("key1", resourceType);
						command.Parameters.AddWithValue("key2", resourceId);
					},
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Begins a new transaction, acquires a shared transaction-scoped advisory lock identified by
		/// <paramref name="lockKey"/>, and returns an <see cref="AdvisoryTransactionLock"/> that wraps both.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryTransactionLock"/> holding the active transaction
		/// and the acquired shared advisory lock.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_xact_lock_shared</c>; multiple sessions can share the lock and it is released when the transaction ends.</para>
		/// <para>
		/// If the lock acquisition fails, the transaction is disposed before the exception propagates.
		/// The caller is responsible for committing or rolling back the returned transaction.
		/// </para>
		/// <para>
		/// No command timeout applies to the wait: it ends when the lock is granted, when <paramref name="cancellationToken"/> is canceled,
		/// or when the server stops the statement (<c>lock_timeout</c>, <c>statement_timeout</c> or a detected deadlock).
		/// </para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock> AcquireSharedAdvisoryTransactionLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				await transaction.AcquireSharedAdvisoryLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
				return new(transaction);
			}
			catch
			{
				await transaction.DisposeAsync().ConfigureAwait(false);
				throw;
			}
		}

		/// <summary>
		/// Begins a new transaction, acquires a shared transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>), and returns an <see cref="AdvisoryTransactionLock"/>.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an <see cref="AdvisoryTransactionLock"/> holding the active transaction
		/// and the acquired shared advisory lock.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_xact_lock_shared</c>; multiple sessions can share the lock and it is released when the transaction ends.</para>
		/// <para>
		/// If the lock acquisition fails, the transaction is disposed before the exception propagates.
		/// The caller is responsible for committing or rolling back the returned transaction.
		/// </para>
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
			ArgumentNullException.ThrowIfNull(connection);

			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				await transaction.AcquireSharedAdvisoryLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
				return new AdvisoryTransactionLock(transaction);
			}
			catch
			{
				await transaction.DisposeAsync().ConfigureAwait(false);
				throw;
			}
		}
	}
#pragma warning restore CA1034, RCS1263
}

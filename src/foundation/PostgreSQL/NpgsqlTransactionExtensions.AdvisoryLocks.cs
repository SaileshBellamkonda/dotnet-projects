// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.PostgreSQL;

public static partial class NpgsqlTransactionExtensions
{
	// CA1034 fires on the compiler-generated wrapper type behind every extension(...) block; RCS1263 does not
	// recognize a <param> tag on the extension's own receiver parameter. Both are false positives specific to
	// this C# 14 syntax, not yet understood by these analyzer versions.
#pragma warning disable CA1034, RCS1263
	extension(NpgsqlTransaction transaction)
	{
		/// <summary>
		/// Acquires an exclusive transaction-scoped advisory lock identified by <paramref name="lockKey"/> within
		/// the transaction, blocking until the lock is available.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when the lock has been acquired.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the transaction is <see langword="null"/>.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the transaction has no associated connection.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_xact_lock</c>; the lock is automatically released when the transaction ends.</para>
		/// <para>
		/// No command timeout applies to the wait: it ends when the lock is granted, when <paramref name="cancellationToken"/> is canceled,
		/// or when the server stops the statement (<c>lock_timeout</c>, <c>statement_timeout</c> or a detected deadlock).
		/// </para>
		/// </remarks>
		public Task AcquireAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(transaction);

			RaiseIfTransactionInvalid(transaction);

			return transaction.Connection!.ExecuteNonQueryAsync(
					"SELECT pg_advisory_xact_lock(@key)",
					commandConfigurator: command =>
					{
						command.Transaction = transaction;
						command.CommandTimeout = 0;
						command.Parameters.AddWithValue("key", lockKey);
					},
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Acquires an exclusive transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) within the transaction,
		/// blocking until the lock is available.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when the lock has been acquired.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the transaction is <see langword="null"/>.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the transaction has no associated connection.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_xact_lock</c>; the lock is automatically released when the transaction ends.</para>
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
			ArgumentNullException.ThrowIfNull(transaction);

			RaiseIfTransactionInvalid(transaction);

			return transaction.Connection!.ExecuteNonQueryAsync(
					"SELECT pg_advisory_xact_lock(@key1, @key2)",
					commandConfigurator: command =>
					{
						command.Transaction = transaction;
						command.CommandTimeout = 0;
						command.Parameters.AddWithValue("key1", resourceType);
						command.Parameters.AddWithValue("key2", resourceId);
					},
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Acquires a shared transaction-scoped advisory lock identified by <paramref name="lockKey"/> within
		/// the transaction, blocking until the lock is available.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when the lock has been acquired.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the transaction is <see langword="null"/>.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the transaction has no associated connection.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_xact_lock_shared</c>; multiple sessions can share the lock and it is released when the transaction ends.</para>
		/// <para>
		/// No command timeout applies to the wait: it ends when the lock is granted, when <paramref name="cancellationToken"/> is canceled,
		/// or when the server stops the statement (<c>lock_timeout</c>, <c>statement_timeout</c> or a detected deadlock).
		/// </para>
		/// </remarks>
		public Task AcquireSharedAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(transaction);

			RaiseIfTransactionInvalid(transaction);

			return transaction.Connection!.ExecuteNonQueryAsync(
					"SELECT pg_advisory_xact_lock_shared(@key)",
					commandConfigurator: command =>
					{
						command.Transaction = transaction;
						command.CommandTimeout = 0;
						command.Parameters.AddWithValue("key", lockKey);
					},
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Acquires a shared transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) within the transaction,
		/// blocking until the lock is available.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when the lock has been acquired.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the transaction is <see langword="null"/>.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the transaction has no associated connection.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_xact_lock_shared</c>; multiple sessions can share the lock and it is released when the transaction ends.</para>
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
			ArgumentNullException.ThrowIfNull(transaction);

			RaiseIfTransactionInvalid(transaction);

			return transaction.Connection!.ExecuteNonQueryAsync(
					"SELECT pg_advisory_xact_lock_shared(@key1, @key2)",
					commandConfigurator: command =>
					{
						command.Transaction = transaction;
						command.CommandTimeout = 0;
						command.Parameters.AddWithValue("key1", resourceType);
						command.Parameters.AddWithValue("key2", resourceId);
					},
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Attempts to acquire an exclusive transaction-scoped advisory lock identified by <paramref name="lockKey"/>
		/// within the transaction, returning immediately if the lock is unavailable.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was acquired;
		/// <see langword="false"/> if it was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the transaction is <see langword="null"/>.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the transaction has no associated connection.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public Task<bool> TryAcquireAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(transaction);

			RaiseIfTransactionInvalid(transaction);

			return transaction.ExecuteScalarAsync<bool>(
					"SELECT pg_try_advisory_xact_lock(@key)",
					parameterConfigurator: parameters => parameters.AddWithValue("key", lockKey),
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Attempts to acquire an exclusive transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) within the transaction,
		/// returning immediately if the lock is unavailable.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was acquired;
		/// <see langword="false"/> if it was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the transaction is <see langword="null"/>.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the transaction has no associated connection.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public Task<bool> TryAcquireAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(transaction);

			RaiseIfTransactionInvalid(transaction);

			return transaction.ExecuteScalarAsync<bool>(
					"SELECT pg_try_advisory_xact_lock(@key1, @key2)",
					parameterConfigurator: parameters =>
					{
						parameters.AddWithValue("key1", resourceType);
						parameters.AddWithValue("key2", resourceId);
					},
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Attempts to acquire a shared transaction-scoped advisory lock identified by <paramref name="lockKey"/>
		/// within the transaction, returning immediately if the lock is unavailable.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was acquired;
		/// <see langword="false"/> if an exclusive lock was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the transaction is <see langword="null"/>.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the transaction has no associated connection.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public Task<bool> TryAcquireSharedAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(transaction);

			RaiseIfTransactionInvalid(transaction);

			return transaction.ExecuteScalarAsync<bool>(
					"SELECT pg_try_advisory_xact_lock_shared(@key)",
					parameterConfigurator: parameters => parameters.AddWithValue("key", lockKey),
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Attempts to acquire a shared transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) within the transaction,
		/// returning immediately if the lock is unavailable.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was acquired;
		/// <see langword="false"/> if an exclusive lock was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the transaction is <see langword="null"/>.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the transaction has no associated connection.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public Task<bool> TryAcquireSharedAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(transaction);

			RaiseIfTransactionInvalid(transaction);

			return transaction.ExecuteScalarAsync<bool>(
					"SELECT pg_try_advisory_xact_lock_shared(@key1, @key2)",
					parameterConfigurator: parameters =>
					{
						parameters.AddWithValue("key1", resourceType);
						parameters.AddWithValue("key2", resourceId);
					},
					cancellationToken: cancellationToken
				);
		}
	}
#pragma warning restore CA1034, RCS1263
}

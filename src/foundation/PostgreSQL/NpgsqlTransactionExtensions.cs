// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.PostgreSQL;

/// <summary>
/// Provides extension members on <see cref="NpgsqlTransaction"/> that delegate SQL execution and
/// advisory lock operations to the underlying connection while automatically enlisting the transaction.
/// </summary>
/// <remarks>
/// <para>
/// All query methods validate that the transaction has an active connection before forwarding the call.
/// Advisory lock methods use transaction-scoped PostgreSQL functions (<c>pg_advisory_xact_lock</c>,
/// <c>pg_try_advisory_xact_lock</c>, etc.) which are automatically released when the transaction ends.
/// </para>
/// </remarks>
public static class NpgsqlTransactionExtensions
{
	/// <summary>
	/// Validates that <paramref name="transaction"/> is associated with an active connection, throwing if it is not.
	/// </summary>
	/// <param name="transaction">The <see cref="NpgsqlTransaction"/> to validate.</param>
	/// <exception cref="InvalidOperationException">
	/// Thrown when <paramref name="transaction"/> has no associated connection.
	/// </exception>
	private static void RaiseIfTransactionInvalid(NpgsqlTransaction transaction)
	{
		if (transaction.Connection is null)
		{
			throw new InvalidOperationException("The transaction is not associated with an active connection.");
		}
	}

	// CA1034 fires on the compiler-generated wrapper type behind every extension(...) block; RCS1263 does not
	// recognize a <param> tag on the extension's own receiver parameter. Both are false positives specific to
	// this C# 14 syntax, not yet understood by these analyzer versions.
#pragma warning disable CA1034, RCS1263
	/// <summary>
	/// Defines extension members for <see cref="NpgsqlTransaction"/> that execute SQL commands and acquire
	/// transaction-scoped advisory locks.
	/// </summary>
	/// <param name="transaction">The active <see cref="NpgsqlTransaction"/> extended by these members.</param>
	extension(NpgsqlTransaction transaction)
	{
		/// <summary>
		/// Executes a non-query SQL command within the transaction and returns the number of rows affected.
		/// </summary>
		/// <param name="sqlQuery">The SQL command text or stored-procedure name to execute.</param>
		/// <param name="commandType">The type of the command. Defaults to <see cref="CommandType.Text"/>.</param>
		/// <param name="parameterConfigurator">An optional callback to configure command parameters.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task{TResult}"/> that returns the number of rows affected.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the transaction is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentException">Thrown when <paramref name="sqlQuery"/> is <see langword="null"/>, empty, or whitespace.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the transaction has no associated connection.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Parameter names are normalised to lowercase before execution.</para>
		/// </remarks>
		public Task<int> ExecuteNonQueryAsync(
			string sqlQuery,
			CommandType commandType = CommandType.Text,
			Action<NpgsqlParameterCollection>? parameterConfigurator = null,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(transaction);
			ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);

			RaiseIfTransactionInvalid(transaction);

			return transaction.Connection!.ExecuteNonQueryAsync(
				sqlQuery,
				commandType,
				command =>
				{
					command.Transaction = transaction;
					parameterConfigurator?.Invoke(command.Parameters);
				},
				cancellationToken
			);
		}

		/// <summary>
		/// Executes a scalar SQL query within the transaction and returns the first column of the first row,
		/// or <see langword="default"/> if the result set is empty.
		/// </summary>
		/// <typeparam name="T">The expected CLR type of the scalar return value; must be non-nullable.</typeparam>
		/// <param name="sqlQuery">The SQL query text or stored-procedure name to execute.</param>
		/// <param name="commandType">The type of the command. Defaults to <see cref="CommandType.Text"/>.</param>
		/// <param name="parameterConfigurator">An optional callback to configure command parameters.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns the scalar value converted to <typeparamref name="T"/> (a different server numeric type is
		/// converted with the invariant culture), or <see langword="default"/> when the result set is empty or the value is a SQL NULL.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the transaction is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentException">Thrown when <paramref name="sqlQuery"/> is <see langword="null"/>, empty, or whitespace.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the transaction has no associated connection.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Parameter names are normalised to lowercase before execution.</para>
		/// </remarks>
		public Task<T?> ExecuteScalarAsync<T>(
			string sqlQuery,
			CommandType commandType = CommandType.Text,
			Action<NpgsqlParameterCollection>? parameterConfigurator = null,
			CancellationToken cancellationToken = default)
			where T : notnull
		{
			ArgumentNullException.ThrowIfNull(transaction);
			ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);

			RaiseIfTransactionInvalid(transaction);

			return transaction.Connection!.ExecuteScalarAsync<T>(
				sqlQuery,
				commandType,
				command =>
				{
					command.Transaction = transaction;
					parameterConfigurator?.Invoke(command.Parameters);
				},
				cancellationToken
			);
		}

		/// <summary>
		/// Executes a SQL query within the transaction and streams results row-by-row as an
		/// <see cref="IAsyncEnumerable{T}"/>, converting each row via <paramref name="recordConvertFunc"/>.
		/// </summary>
		/// <typeparam name="T">The CLR type produced for each result-set row; must be non-nullable.</typeparam>
		/// <param name="sqlQuery">The SQL query text or stored-procedure name to execute.</param>
		/// <param name="recordConvertFunc">An asynchronous delegate that converts each <see cref="IPostgreSqlRecord"/> row.</param>
		/// <param name="commandType">The type of the command. Defaults to <see cref="CommandType.Text"/>.</param>
		/// <param name="parameterConfigurator">An optional callback to configure command parameters.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>An <see cref="IAsyncEnumerable{T}"/> that yields one converted object per result-set row.</returns>
		/// <exception cref="ArgumentNullException">
		/// Thrown when the transaction or <paramref name="recordConvertFunc"/> is <see langword="null"/>.
		/// </exception>
		/// <exception cref="ArgumentException">Thrown when <paramref name="sqlQuery"/> is <see langword="null"/>, empty, or whitespace.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the transaction has no associated connection.</exception>
		/// <remarks>
		/// <para>Parameter names are normalised to lowercase before execution.</para>
		/// </remarks>
		public IAsyncEnumerable<T> ExecuteReaderStreamAsync<T>(
			string sqlQuery,
			Func<IPostgreSqlRecord, Task<T>> recordConvertFunc,
			CommandType commandType = CommandType.Text,
			Action<NpgsqlParameterCollection>? parameterConfigurator = null,
			CancellationToken cancellationToken = default)
			where T : notnull
		{
			ArgumentNullException.ThrowIfNull(transaction);
			ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);
			ArgumentNullException.ThrowIfNull(recordConvertFunc);

			RaiseIfTransactionInvalid(transaction);

			return transaction.Connection!.ExecuteReaderStreamAsync(
				sqlQuery,
				recordConvertFunc,
				commandType,
				command =>
				{
					command.Transaction = transaction;
					parameterConfigurator?.Invoke(command.Parameters);
				},
				cancellationToken
			);
		}

		/// <summary>
		/// Executes a SQL query within the transaction and returns the first result row converted by
		/// <paramref name="recordConvertFunc"/>, or <see langword="default"/> if the result set is empty.
		/// </summary>
		/// <typeparam name="T">The CLR type produced from the first result-set row; must be non-nullable.</typeparam>
		/// <param name="sqlQuery">The SQL query text or stored-procedure name to execute.</param>
		/// <param name="recordConvertFunc">An asynchronous delegate that converts the first <see cref="IPostgreSqlRecord"/> row.</param>
		/// <param name="commandType">The type of the command. Defaults to <see cref="CommandType.Text"/>.</param>
		/// <param name="parameterConfigurator">An optional callback to configure command parameters.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns the first converted row, or <see langword="default"/> when the result set is empty.
		/// </returns>
		/// <exception cref="ArgumentNullException">
		/// Thrown when the transaction or <paramref name="recordConvertFunc"/> is <see langword="null"/>.
		/// </exception>
		/// <exception cref="ArgumentException">Thrown when <paramref name="sqlQuery"/> is <see langword="null"/>, empty, or whitespace.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the transaction has no associated connection.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Parameter names are normalised to lowercase before execution.</para>
		/// </remarks>
		public Task<T?> ExecuteReaderFirstAsync<T>(
			string sqlQuery,
			Func<IPostgreSqlRecord, Task<T>> recordConvertFunc,
			CommandType commandType = CommandType.Text,
			Action<NpgsqlParameterCollection>? parameterConfigurator = null,
			CancellationToken cancellationToken = default)
			where T : notnull
		{
			ArgumentNullException.ThrowIfNull(transaction);
			ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);
			ArgumentNullException.ThrowIfNull(recordConvertFunc);

			RaiseIfTransactionInvalid(transaction);

			return transaction.Connection!.ExecuteReaderFirstAsync(
				sqlQuery,
				recordConvertFunc,
				commandType,
				command =>
				{
					command.Transaction = transaction;
					parameterConfigurator?.Invoke(command.Parameters);
				},
				cancellationToken
			);
		}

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

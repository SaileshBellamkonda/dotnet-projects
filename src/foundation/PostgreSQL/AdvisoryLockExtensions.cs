// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.PostgreSQL;

/// <summary>
/// Provides extension members on <see cref="AdvisoryLock"/> and <see cref="AdvisoryTransactionLock"/> that delegate
/// SQL execution and advisory lock operations to the underlying connection, optionally enlisting in the associated transaction.
/// </summary>
/// <remarks>
/// <para>
/// Methods on <see cref="AdvisoryLock"/> route calls through the underlying <see cref="NpgsqlConnection"/>.
/// When the instance is actually an <see cref="AdvisoryTransactionLock"/>, commands are additionally enlisted
/// in the active transaction.
/// </para>
/// </remarks>
public static class AdvisoryLockExtensions
{
	// CA1034 fires on the compiler-generated wrapper type behind every extension(...) block; RCS1263 does not
	// recognize a <param> tag on the extension's own receiver parameter. Both are false positives specific to
	// this C# 14 syntax, not yet understood by these analyzer versions.
#pragma warning disable CA1034, RCS1263
	/// <summary>
	/// Defines extension members for <see cref="AdvisoryLock"/> that execute SQL commands and acquire, release,
	/// or attempt session- and transaction-scoped advisory locks via the receiver's underlying connection.
	/// </summary>
	/// <param name="advisoryLock">
	/// The active <see cref="AdvisoryLock"/> extended by these members. Query and session-lock members reuse its
	/// underlying <see cref="NpgsqlConnection"/> directly. Transaction-lock members reuse its existing transaction
	/// when it is already an <see cref="AdvisoryTransactionLock"/>, or start a new one on its connection otherwise.
	/// </param>
	extension(AdvisoryLock advisoryLock)
	{
		/// <summary>
		/// Executes a non-query SQL command within the connection (and optional transaction) of an <see cref="AdvisoryLock"/>
		/// and returns the number of rows affected.
		/// </summary>
		/// <param name="sqlQuery">The SQL command text or stored-procedure name to execute.</param>
		/// <param name="commandType">
		/// The type of the command: <see cref="CommandType.Text"/> for raw SQL or
		/// <see cref="CommandType.StoredProcedure"/> for a stored procedure. Defaults to <see cref="CommandType.Text"/>.
		/// </param>
		/// <param name="parameterConfigurator">
		/// An optional callback that receives the command's <see cref="NpgsqlParameterCollection"/> and adds parameters.
		/// Pass <see langword="null"/> when the query has no parameters.
		/// </param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns the number of rows affected by the command.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentException">Thrown when <paramref name="sqlQuery"/> is <see langword="null"/>, empty, or whitespace.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>When the advisory lock is an <see cref="AdvisoryTransactionLock"/>, the command is enlisted in its transaction.</para>
		/// <para>Parameter names are normalised to lowercase before execution.</para>
		/// </remarks>
		public async Task<int> ExecuteNonQueryAsync(
			string sqlQuery,
			CommandType commandType = CommandType.Text,
			Action<NpgsqlParameterCollection>? parameterConfigurator = null,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);
			ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				return await transactionLock.Transaction.ExecuteNonQueryAsync(sqlQuery, commandType, parameterConfigurator, cancellationToken).ConfigureAwait(false);
			}
			return await advisoryLock.Connection.ExecuteNonQueryAsync(sqlQuery, commandType, parameterConfigurator, cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// Executes a scalar SQL query within the connection (and optional transaction) of an <see cref="AdvisoryLock"/>
		/// and returns the first column of the first row, or <see langword="default"/> if the result set is empty.
		/// </summary>
		/// <typeparam name="T">The expected CLR type of the scalar return value; must be non-nullable.</typeparam>
		/// <param name="sqlQuery">The SQL query text or stored-procedure name to execute.</param>
		/// <param name="commandType">
		/// The type of the command: <see cref="CommandType.Text"/> for raw SQL or
		/// <see cref="CommandType.StoredProcedure"/> for a stored procedure. Defaults to <see cref="CommandType.Text"/>.
		/// </param>
		/// <param name="parameterConfigurator">
		/// An optional callback that receives the command's <see cref="NpgsqlParameterCollection"/> and adds parameters.
		/// Pass <see langword="null"/> when the query has no parameters.
		/// </param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns the scalar value converted to <typeparamref name="T"/> (a different server numeric type is
		/// converted with the invariant culture), or <see langword="default"/> when the result set is empty or the value is a SQL NULL.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentException">Thrown when <paramref name="sqlQuery"/> is <see langword="null"/>, empty, or whitespace.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>When the advisory lock is an <see cref="AdvisoryTransactionLock"/>, the command is enlisted in its transaction.</para>
		/// <para>Parameter names are normalised to lowercase before execution.</para>
		/// </remarks>
		public async Task<T?> ExecuteScalarAsync<T>(
			string sqlQuery,
			CommandType commandType = CommandType.Text,
			Action<NpgsqlParameterCollection>? parameterConfigurator = null,
			CancellationToken cancellationToken = default)
			where T : notnull
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);
			ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				return await transactionLock.Transaction.ExecuteScalarAsync<T>(sqlQuery, commandType, parameterConfigurator, cancellationToken).ConfigureAwait(false);
			}
			return await advisoryLock.Connection.ExecuteScalarAsync<T>(sqlQuery, commandType, parameterConfigurator, cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// Executes a SQL query within the connection (and optional transaction) of an <see cref="AdvisoryLock"/> and
		/// streams results row-by-row as an <see cref="IAsyncEnumerable{T}"/>, converting each row via <paramref name="recordConvertFunc"/>.
		/// </summary>
		/// <typeparam name="T">The CLR type produced for each result-set row; must be non-nullable.</typeparam>
		/// <param name="sqlQuery">The SQL query text or stored-procedure name to execute.</param>
		/// <param name="recordConvertFunc">
		/// An asynchronous delegate that receives an <see cref="IPostgreSqlRecord"/> for the current row
		/// and returns the converted domain object.
		/// </param>
		/// <param name="commandType">
		/// The type of the command: <see cref="CommandType.Text"/> for raw SQL or
		/// <see cref="CommandType.StoredProcedure"/> for a stored procedure. Defaults to <see cref="CommandType.Text"/>.
		/// </param>
		/// <param name="parameterConfigurator">
		/// An optional callback that receives the command's <see cref="NpgsqlParameterCollection"/> and adds parameters.
		/// Pass <see langword="null"/> when the query has no parameters.
		/// </param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// An <see cref="IAsyncEnumerable{T}"/> that yields one converted object per result-set row.
		/// </returns>
		/// <exception cref="ArgumentNullException">
		/// Thrown when the advisory lock or <paramref name="recordConvertFunc"/> is <see langword="null"/>.
		/// </exception>
		/// <exception cref="ArgumentException">Thrown when <paramref name="sqlQuery"/> is <see langword="null"/>, empty, or whitespace.</exception>
		/// <remarks>
		/// <para>When the advisory lock is an <see cref="AdvisoryTransactionLock"/>, the command is enlisted in its transaction.</para>
		/// <para>Parameter names are normalised to lowercase before execution.</para>
		/// </remarks>
		public async IAsyncEnumerable<T> ExecuteReaderStreamAsync<T>(
			string sqlQuery,
			Func<IPostgreSqlRecord, Task<T>> recordConvertFunc,
			CommandType commandType = CommandType.Text,
			Action<NpgsqlParameterCollection>? parameterConfigurator = null,
			[EnumeratorCancellation] CancellationToken cancellationToken = default)
			where T : notnull
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);
			ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);
			ArgumentNullException.ThrowIfNull(recordConvertFunc);

			IAsyncEnumerable<T> readerStream = advisoryLock is AdvisoryTransactionLock transactionLock
								? transactionLock.Transaction.ExecuteReaderStreamAsync(sqlQuery, recordConvertFunc, commandType, parameterConfigurator, cancellationToken)
								: advisoryLock.Connection.ExecuteReaderStreamAsync(sqlQuery, recordConvertFunc, commandType, parameterConfigurator, cancellationToken);
			await foreach (T record in readerStream.ConfigureAwait(false))
			{
				yield return record;
			}
		}

		/// <summary>
		/// Executes a SQL query within the connection (and optional transaction) of an <see cref="AdvisoryLock"/> and
		/// returns the first result row converted by <paramref name="recordConvertFunc"/>,
		/// or <see langword="default"/> if the result set is empty.
		/// </summary>
		/// <typeparam name="T">The CLR type produced from the first result-set row; must be non-nullable.</typeparam>
		/// <param name="sqlQuery">The SQL query text or stored-procedure name to execute.</param>
		/// <param name="recordConvertFunc">
		/// An asynchronous delegate that receives an <see cref="IPostgreSqlRecord"/> for the first row
		/// and returns the converted domain object.
		/// </param>
		/// <param name="commandType">
		/// The type of the command: <see cref="CommandType.Text"/> for raw SQL or
		/// <see cref="CommandType.StoredProcedure"/> for a stored procedure. Defaults to <see cref="CommandType.Text"/>.
		/// </param>
		/// <param name="parameterConfigurator">
		/// An optional callback that receives the command's <see cref="NpgsqlParameterCollection"/> and adds parameters.
		/// Pass <see langword="null"/> when the query has no parameters.
		/// </param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns the first converted row, or <see langword="default"/> when the result set is empty.
		/// </returns>
		/// <exception cref="ArgumentNullException">
		/// Thrown when the advisory lock or <paramref name="recordConvertFunc"/> is <see langword="null"/>.
		/// </exception>
		/// <exception cref="ArgumentException">Thrown when <paramref name="sqlQuery"/> is <see langword="null"/>, empty, or whitespace.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>When the advisory lock is an <see cref="AdvisoryTransactionLock"/>, the command is enlisted in its transaction.</para>
		/// <para>Parameter names are normalised to lowercase before execution.</para>
		/// </remarks>
		public async Task<T?> ExecuteReaderFirstAsync<T>(
			string sqlQuery,
			Func<IPostgreSqlRecord, Task<T>> recordConvertFunc,
			CommandType commandType = CommandType.Text,
			Action<NpgsqlParameterCollection>? parameterConfigurator = null,
			CancellationToken cancellationToken = default)
			where T : notnull
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);
			ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);
			ArgumentNullException.ThrowIfNull(recordConvertFunc);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				return await transactionLock.Transaction.ExecuteReaderFirstAsync(sqlQuery, recordConvertFunc, commandType, parameterConfigurator, cancellationToken).ConfigureAwait(false);
			}
			return await advisoryLock.Connection.ExecuteReaderFirstAsync(sqlQuery, recordConvertFunc, commandType, parameterConfigurator, cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// Acquires an additional exclusive session-level advisory lock identified by <paramref name="lockKey"/>
		/// on the connection already held by the advisory lock, blocking until the lock is available.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when the lock has been acquired.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The acquired lock is tracked on the same connection and released when the <see cref="AdvisoryLock"/> is disposed.</para>
		/// </remarks>
		public Task AcquireAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.AcquireAdvisoryLockAsync(lockKey, cancellationToken);
		}

		/// <summary>
		/// Acquires an additional exclusive session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection already held by
		/// the advisory lock, blocking until the lock is available.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when the lock has been acquired.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The acquired lock is tracked on the same connection and released when the <see cref="AdvisoryLock"/> is disposed.</para>
		/// </remarks>
		public Task AcquireAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.AcquireAdvisoryLockAsync(resourceType, resourceId, cancellationToken);
		}

		/// <summary>
		/// Acquires an additional shared session-level advisory lock identified by <paramref name="lockKey"/>
		/// on the connection already held by the advisory lock, blocking until the lock is available.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when the lock has been acquired.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The acquired lock is tracked on the same connection and released when the <see cref="AdvisoryLock"/> is disposed.</para>
		/// </remarks>
		public Task AcquireSharedAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.AcquireSharedAdvisoryLockAsync(lockKey, cancellationToken);
		}

		/// <summary>
		/// Acquires an additional shared session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection already held by
		/// the advisory lock, blocking until the lock is available.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when the lock has been acquired.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The acquired lock is tracked on the same connection and released when the <see cref="AdvisoryLock"/> is disposed.</para>
		/// </remarks>
		public Task AcquireSharedAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.AcquireSharedAdvisoryLockAsync(resourceType, resourceId, cancellationToken);
		}

		/// <summary>
		/// Releases the exclusive session-level advisory lock identified by <paramref name="lockKey"/> on the
		/// connection held by the advisory lock.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock to release.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was released;
		/// <see langword="false"/> if the lock was not held.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// </remarks>
		public Task<bool> ReleaseAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.ReleaseAdvisoryLockAsync(lockKey, cancellationToken);
		}

		/// <summary>
		/// Releases the exclusive session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection held by the advisory lock.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was released;
		/// <see langword="false"/> if the lock was not held.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// </remarks>
		public Task<bool> ReleaseAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.ReleaseAdvisoryLockAsync(resourceType, resourceId, cancellationToken);
		}

		/// <summary>
		/// Releases all session-level advisory locks held on the connection of the advisory lock.
		/// </summary>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when all advisory locks have been released.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_unlock_all()</c> which releases every advisory lock held by the current session.</para>
		/// </remarks>
		public Task ReleaseAllAdvisoryLocksAsync(
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.ReleaseAllAdvisoryLocksAsync(cancellationToken);
		}

		/// <summary>
		/// Releases the shared session-level advisory lock identified by <paramref name="lockKey"/> on the
		/// connection held by the advisory lock.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the shared advisory lock to release.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was released;
		/// <see langword="false"/> if the lock was not held.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// </remarks>
		public Task<bool> ReleaseSharedAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.ReleaseSharedAdvisoryLockAsync(lockKey, cancellationToken);
		}

		/// <summary>
		/// Releases the shared session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection held by the advisory lock.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was released;
		/// <see langword="false"/> if the lock was not held.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// </remarks>
		public Task<bool> ReleaseSharedAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.ReleaseSharedAdvisoryLockAsync(resourceType, resourceId, cancellationToken);
		}

		/// <summary>
		/// Acquires an exclusive transaction-scoped advisory lock identified by <paramref name="lockKey"/>
		/// on the connection held by the advisory lock, blocking until the lock is available.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns the <see cref="AdvisoryTransactionLock"/> holding the acquired lock.
		/// If the advisory lock is already an <see cref="AdvisoryTransactionLock"/>, that instance is returned directly;
		/// otherwise a new <see cref="AdvisoryTransactionLock"/> is returned.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The lock is automatically released by PostgreSQL when the transaction commits or rolls back.</para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock> AcquireAdvisoryTransactionLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				await transactionLock.Transaction.AcquireAdvisoryLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
				return transactionLock;
			}
			return await advisoryLock.Connection.AcquireAdvisoryTransactionLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// Acquires an exclusive transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection held by
		/// the advisory lock, blocking until the lock is available.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns the <see cref="AdvisoryTransactionLock"/> holding the acquired lock.
		/// If the advisory lock is already an <see cref="AdvisoryTransactionLock"/>, that instance is returned directly;
		/// otherwise a new <see cref="AdvisoryTransactionLock"/> is returned.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The lock is automatically released by PostgreSQL when the transaction commits or rolls back.</para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock> AcquireAdvisoryTransactionLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				await transactionLock.Transaction.AcquireAdvisoryLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
				return transactionLock;
			}
			return await advisoryLock.Connection.AcquireAdvisoryTransactionLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// Acquires a shared transaction-scoped advisory lock identified by <paramref name="lockKey"/>
		/// on the connection held by the advisory lock, blocking until the lock is available.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns the <see cref="AdvisoryTransactionLock"/> holding the acquired lock.
		/// If the advisory lock is already an <see cref="AdvisoryTransactionLock"/>, that instance is returned directly;
		/// otherwise a new <see cref="AdvisoryTransactionLock"/> is returned.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The lock is automatically released by PostgreSQL when the transaction commits or rolls back.</para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock> AcquireSharedAdvisoryTransactionLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				await transactionLock.Transaction.AcquireSharedAdvisoryLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
				return transactionLock;
			}
			return await advisoryLock.Connection.AcquireSharedAdvisoryTransactionLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// Acquires a shared transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection held by
		/// the advisory lock, blocking until the lock is available.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns the <see cref="AdvisoryTransactionLock"/> holding the acquired lock.
		/// If the advisory lock is already an <see cref="AdvisoryTransactionLock"/>, that instance is returned directly;
		/// otherwise a new <see cref="AdvisoryTransactionLock"/> is returned.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>The lock is automatically released by PostgreSQL when the transaction commits or rolls back.</para>
		/// </remarks>
		public async Task<AdvisoryTransactionLock> AcquireSharedAdvisoryTransactionLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				await transactionLock.Transaction.AcquireSharedAdvisoryLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
				return transactionLock;
			}
			return await advisoryLock.Connection.AcquireSharedAdvisoryTransactionLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
		}

		/// <summary>
		/// Attempts to acquire an additional exclusive session-level advisory lock identified by <paramref name="lockKey"/>
		/// on the connection already held by the advisory lock, returning immediately if the lock is unavailable.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was acquired;
		/// <see langword="false"/> if it was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public Task<bool> TryAcquireAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.TryAcquireAdvisoryLockAsync(lockKey, cancellationToken);
		}

		/// <summary>
		/// Attempts to acquire an additional exclusive session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection already held by
		/// the advisory lock, returning immediately if the lock is unavailable.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was acquired;
		/// <see langword="false"/> if it was already held by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public Task<bool> TryAcquireAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.TryAcquireAdvisoryLockAsync(resourceType, resourceId, cancellationToken);
		}

		/// <summary>
		/// Attempts to acquire an additional shared session-level advisory lock identified by <paramref name="lockKey"/>
		/// on the connection already held by the advisory lock, returning immediately if unavailable.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was acquired;
		/// <see langword="false"/> if it was already held exclusively by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public Task<bool> TryAcquireSharedAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.TryAcquireSharedAdvisoryLockAsync(lockKey, cancellationToken);
		}

		/// <summary>
		/// Attempts to acquire an additional shared session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection already held by
		/// the advisory lock, returning immediately if unavailable.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was acquired;
		/// <see langword="false"/> if it was already held exclusively by another session.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public Task<bool> TryAcquireSharedAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			return advisoryLock.Connection.TryAcquireSharedAdvisoryLockAsync(resourceType, resourceId, cancellationToken);
		}

		/// <summary>
		/// Attempts to acquire an exclusive transaction-scoped advisory lock identified by <paramref name="lockKey"/>
		/// on the connection held by the advisory lock, returning immediately if unavailable.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns a tuple of <c>Lock</c> and <c>Acquired</c>. When the advisory lock already is
		/// an <see cref="AdvisoryTransactionLock"/>, <c>Lock</c> is that same instance, whether the attempt succeeded or not, and
		/// <c>Acquired</c> says which. Otherwise <c>Lock</c> is a new transaction lock with <c>Acquired</c> <see langword="true"/>,
		/// or <see langword="null"/> with <c>Acquired</c> <see langword="false"/> when the lock was refused.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public async Task<(AdvisoryTransactionLock? Lock, bool Acquired)> TryAcquireAdvisoryTransactionLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				bool lockAcquired = await transactionLock.Transaction.TryAcquireAdvisoryLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
				return (transactionLock, lockAcquired);
			}
			AdvisoryTransactionLock? newLock = await advisoryLock.Connection.TryAcquireAdvisoryTransactionLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
			return (newLock, newLock is not null);
		}

		/// <summary>
		/// Attempts to acquire an exclusive transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection held by
		/// the advisory lock, returning immediately if unavailable.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns a tuple of <c>Lock</c> and <c>Acquired</c>. When the advisory lock already is
		/// an <see cref="AdvisoryTransactionLock"/>, <c>Lock</c> is that same instance, whether the attempt succeeded or not, and
		/// <c>Acquired</c> says which. Otherwise <c>Lock</c> is a new transaction lock with <c>Acquired</c> <see langword="true"/>,
		/// or <see langword="null"/> with <c>Acquired</c> <see langword="false"/> when the lock was refused.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public async Task<(AdvisoryTransactionLock? Lock, bool Acquired)> TryAcquireAdvisoryTransactionLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				bool lockAcquired = await transactionLock.Transaction.TryAcquireAdvisoryLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
				return (transactionLock, lockAcquired);
			}
			AdvisoryTransactionLock? newLock = await advisoryLock.Connection.TryAcquireAdvisoryTransactionLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
			return (newLock, newLock is not null);
		}

		/// <summary>
		/// Attempts to acquire a shared transaction-scoped advisory lock identified by <paramref name="lockKey"/>
		/// on the connection held by the advisory lock, returning immediately if unavailable.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns a tuple of <c>Lock</c> and <c>Acquired</c>. When the advisory lock already is
		/// an <see cref="AdvisoryTransactionLock"/>, <c>Lock</c> is that same instance, whether the attempt succeeded or not, and
		/// <c>Acquired</c> says which. Otherwise <c>Lock</c> is a new transaction lock with <c>Acquired</c> <see langword="true"/>,
		/// or <see langword="null"/> with <c>Acquired</c> <see langword="false"/> when the lock was refused.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public async Task<(AdvisoryTransactionLock? Lock, bool Acquired)> TryAcquireSharedAdvisoryTransactionLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				bool lockAcquired = await transactionLock.Transaction.TryAcquireSharedAdvisoryLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
				return (transactionLock, lockAcquired);
			}
			AdvisoryTransactionLock? newLock = await advisoryLock.Connection.TryAcquireSharedAdvisoryTransactionLockAsync(lockKey, cancellationToken).ConfigureAwait(false);
			return (newLock, newLock is not null);
		}

		/// <summary>
		/// Attempts to acquire a shared transaction-scoped advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection held by
		/// the advisory lock, returning immediately if unavailable.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns a tuple of <c>Lock</c> and <c>Acquired</c>. When the advisory lock already is
		/// an <see cref="AdvisoryTransactionLock"/>, <c>Lock</c> is that same instance, whether the attempt succeeded or not, and
		/// <c>Acquired</c> says which. Otherwise <c>Lock</c> is a new transaction lock with <c>Acquired</c> <see langword="true"/>,
		/// or <see langword="null"/> with <c>Acquired</c> <see langword="false"/> when the lock was refused.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the advisory lock is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_try_advisory_xact_lock_shared</c>, which returns immediately rather than waiting for the lock.</para>
		/// </remarks>
		public async Task<(AdvisoryTransactionLock? Lock, bool Acquired)> TryAcquireSharedAdvisoryTransactionLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(advisoryLock);

			if (advisoryLock is AdvisoryTransactionLock transactionLock)
			{
				bool lockAcquired = await transactionLock.Transaction.TryAcquireSharedAdvisoryLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
				return (transactionLock, lockAcquired);
			}
			AdvisoryTransactionLock? newLock = await advisoryLock.Connection.TryAcquireSharedAdvisoryTransactionLockAsync(resourceType, resourceId, cancellationToken).ConfigureAwait(false);
			return (newLock, newLock is not null);
		}
	}
#pragma warning restore CA1034, RCS1263
}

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
[SuppressMessage("Naming", "CA1708:Identifiers should differ by more than case", Justification = "The extension blocks of one receiver, repeated in the partial files, are one group; the rule reads them as members whose names differ only by case.")]
public static partial class AdvisoryLockExtensions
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
	}
#pragma warning restore CA1034, RCS1263
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.PostgreSQL;

/// <summary>
/// Provides extension members on <see cref="NpgsqlDataSource"/> that simplify the execution of common PostgreSQL
/// database operations with consistent connection, command, and disposal management.
/// </summary>
/// <remarks>
/// <para>
/// Each method opens a pooled connection from the data source, executes the requested operation, and closes it
/// before returning. Async methods propagate the supplied <see cref="CancellationToken"/> to every underlying
/// awaitable call. All parameter dictionaries are normalised to lowercase before the command is sent to the server.
/// </para>
/// <para>
/// SQL query strings passed to these methods must be written by the caller and are not parameterised internally;
/// use the <c>parameterConfigurator</c> callback to add <see cref="NpgsqlParameter"/> instances and avoid
/// SQL-injection vulnerabilities.
/// </para>
/// </remarks>
/// <seealso cref="IPostgreSqlRecord"/>
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The command text is supplied by the caller and is trusted input: a value of a query goes through the parameter callback, never into the text.")]
[SuppressMessage("Naming", "CA1708:Identifiers should differ by more than case", Justification = "The extension blocks of one receiver, repeated in the partial files, are one group; the rule reads them as members whose names differ only by case.")]
public static partial class NpgsqlDataSourceExtensions
{
	// CA1034 fires on the compiler-generated wrapper type behind every extension(...) block; RCS1263 does not
	// recognize a <param> tag on the extension's own receiver parameter. Both are false positives specific to
	// this C# 14 syntax, not yet understood by these analyzer versions.
#pragma warning disable CA1034, RCS1263
	/// <summary>
	/// Defines extension members for <see cref="NpgsqlDataSource"/> that open pooled connections, execute SQL
	/// commands, and acquire session- or transaction-scoped advisory locks.
	/// </summary>
	/// <param name="dataSource">The active <see cref="NpgsqlDataSource"/> extended by these members.</param>
	extension(NpgsqlDataSource dataSource)
	{
		/// <summary>
		/// Creates and opens a new <see cref="NpgsqlConnection"/> from the data source asynchronously.
		/// </summary>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns an open <see cref="NpgsqlConnection"/> from the pool.
		/// </returns>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// </remarks>
		private async Task<NpgsqlConnection> CreateOpenConnectionAsync(
			CancellationToken cancellationToken = default)
		{
			NpgsqlConnection connection = dataSource.CreateConnection();
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
			return connection;
		}

		/// <summary>
		/// Opens a connection and takes a transaction lock on it; the lock owns the connection, which is disposed when there is no lock.
		/// </summary>
		/// <typeparam name="TLock">The lock type, nullable for an attempt that can be refused.</typeparam>
		/// <param name="acquire">Takes the lock on the opened connection.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns what <paramref name="acquire"/> returned.
		/// </returns>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// </remarks>
		private async Task<TLock> AcquireOnOwnedConnectionAsync<TLock>(
			Func<NpgsqlConnection, Task<TLock>> acquire,
			CancellationToken cancellationToken)
			where TLock : AdvisoryLock?
		{
			NpgsqlConnection connection = await dataSource.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
			TLock transactionLock;
			try
			{
				transactionLock = await acquire(connection).ConfigureAwait(false);
			}
			catch
			{
				await connection.DisposeAsync().ConfigureAwait(false);
				throw;
			}

			if (transactionLock is null)
			{
				await connection.DisposeAsync().ConfigureAwait(false);
			}
			else
			{
				transactionLock.OwningDataSource = dataSource;
			}

			return transactionLock;
		}

		/// <summary>
		/// Executes a non-query SQL command (e.g., <c>INSERT</c>, <c>UPDATE</c>, <c>DELETE</c>, stored-procedure call)
		/// against the data source and returns the number of rows affected.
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
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentException">Thrown when <paramref name="sqlQuery"/> is <see langword="null"/>, empty, or whitespace.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Parameter names are normalised to lowercase before execution.</para>
		/// </remarks>
		public async Task<int> ExecuteNonQueryAsync(
			string sqlQuery,
			CommandType commandType = CommandType.Text,
			Action<NpgsqlParameterCollection>? parameterConfigurator = null,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);
			ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);

			NpgsqlConnection connection = await dataSource.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
			await using (connection.ConfigureAwait(false))
			{
				return await connection.ExecuteNonQueryAsync(sqlQuery, commandType, parameterConfigurator, cancellationToken).ConfigureAwait(false);
			}
		}

		/// <summary>
		/// Executes a scalar SQL query and returns the first column of the first row, or <see langword="default"/> if the result set is empty.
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
		/// A <see cref="Task{TResult}"/> that returns the scalar value cast to <typeparamref name="T"/>,
		/// or <see langword="default"/> when the result set is empty or the server returns <see langword="null"/>.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the data source is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentException">Thrown when <paramref name="sqlQuery"/> is <see langword="null"/>, empty, or whitespace.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Parameter names are normalised to lowercase before execution.</para>
		/// </remarks>
		public async Task<T?> ExecuteScalarAsync<T>(
			string sqlQuery,
			CommandType commandType = CommandType.Text,
			Action<NpgsqlParameterCollection>? parameterConfigurator = null,
			CancellationToken cancellationToken = default)
			where T : notnull
		{
			ArgumentNullException.ThrowIfNull(dataSource);
			ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);

			NpgsqlConnection connection = await dataSource.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
			await using (connection.ConfigureAwait(false))
			{
				return await connection.ExecuteScalarAsync<T>(sqlQuery, commandType, parameterConfigurator, cancellationToken).ConfigureAwait(false);
			}
		}

		/// <summary>
		/// Executes a SQL query and streams results row-by-row as an <see cref="IAsyncEnumerable{T}"/>,
		/// converting each row via <paramref name="recordConvertFunc"/>.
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
		/// Thrown when the data source or <paramref name="recordConvertFunc"/> is <see langword="null"/>.
		/// </exception>
		/// <exception cref="ArgumentException">Thrown when <paramref name="sqlQuery"/> is <see langword="null"/>, empty, or whitespace.</exception>
		/// <remarks>
		/// <para>The connection remains open until the async enumerable is fully consumed or the enumerator is disposed.</para>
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
			ArgumentNullException.ThrowIfNull(dataSource);
			ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);
			ArgumentNullException.ThrowIfNull(recordConvertFunc);

			NpgsqlConnection connection = await dataSource.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
			await using (connection.ConfigureAwait(false))
			{
				await foreach (T record in connection.ExecuteReaderStreamAsync(sqlQuery, recordConvertFunc, commandType, parameterConfigurator, cancellationToken).ConfigureAwait(false))
				{
					yield return record;
				}
			}
		}

		/// <summary>
		/// Executes a SQL query and returns the first result row converted by <paramref name="recordConvertFunc"/>,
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
		/// Thrown when the data source or <paramref name="recordConvertFunc"/> is <see langword="null"/>.
		/// </exception>
		/// <exception cref="ArgumentException">Thrown when <paramref name="sqlQuery"/> is <see langword="null"/>, empty, or whitespace.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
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
			ArgumentNullException.ThrowIfNull(dataSource);
			ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);
			ArgumentNullException.ThrowIfNull(recordConvertFunc);

			NpgsqlConnection connection = await dataSource.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
			await using (connection.ConfigureAwait(false))
			{
				return await connection.ExecuteReaderFirstAsync(sqlQuery, recordConvertFunc, commandType, parameterConfigurator, cancellationToken).ConfigureAwait(false);
			}
		}

		/// <summary>
		/// Executes a PostgreSQL <c>COPY … FROM STDIN BINARY</c> command, delegating the write logic to
		/// <paramref name="importAction"/> via a <see cref="NpgsqlBinaryImporter"/>.
		/// </summary>
		/// <param name="copyCommand">The <c>COPY</c> SQL text, e.g. <c>"COPY my_table (col1, col2) FROM STDIN BINARY"</c>.</param>
		/// <param name="importAction">
		/// An asynchronous delegate that receives the open <see cref="NpgsqlBinaryImporter"/> and writes rows to it.
		/// The delegate must NOT call <see cref="NpgsqlBinaryImporter.CompleteAsync"/>; that is handled internally.
		/// </param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when the binary import has finished and the COPY has been committed.</returns>
		/// <exception cref="ArgumentNullException">
		/// Thrown when the data source or <paramref name="importAction"/> is <see langword="null"/>.
		/// </exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>
		/// The importer is completed (via <see cref="NpgsqlBinaryImporter.CompleteAsync"/>) automatically after
		/// <paramref name="importAction"/> returns. If <paramref name="importAction"/> throws, the importer is disposed
		/// without completing, causing PostgreSQL to roll back the COPY.
		/// </para>
		/// </remarks>
		public async Task ExecuteBinaryImportAsync(
			string copyCommand,
			Func<NpgsqlBinaryImporter, Task> importAction,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataSource);
			ArgumentException.ThrowIfNullOrWhiteSpace(copyCommand);
			ArgumentNullException.ThrowIfNull(importAction);

			NpgsqlConnection connection = await dataSource.CreateOpenConnectionAsync(cancellationToken).ConfigureAwait(false);
			await using (connection.ConfigureAwait(false))
			{
				await connection.ExecuteBinaryImportAsync(copyCommand, importAction, cancellationToken).ConfigureAwait(false);
			}
		}
	}
#pragma warning restore CA1034, RCS1263
}

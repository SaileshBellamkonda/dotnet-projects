// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.PostgreSQL;

/// <summary>
/// Provides extension members on <see cref="NpgsqlConnection"/> that simplify execution of common SQL operations
/// with consistent command management and parameter normalisation.
/// </summary>
/// <remarks>
/// <para>
/// All parameter collections are normalised to lowercase before the command is sent to the server.
/// </para>
/// <para>
/// SQL query strings are not parameterised internally; use the parameter callbacks to add
/// <see cref="NpgsqlParameter"/> instances and avoid SQL-injection vulnerabilities.
/// </para>
/// </remarks>
/// <seealso cref="NpgsqlDataSourceExtensions"/>
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The command text is supplied by the caller and is trusted input: a value of a query goes through the parameter callback, never into the text.")]
public static class NpgsqlConnectionExtensions
{
	/// <summary>
	/// Normalizes all parameter names in the collection to lowercase to match PostgreSQL's case-insensitive parameter naming convention.
	/// </summary>
	/// <param name="parameters">The <see cref="NpgsqlParameterCollection"/> whose parameter names are normalized.</param>
	private static void NormalizeParameterNames(NpgsqlParameterCollection parameters)
	{
		foreach (NpgsqlParameter parameter in parameters)
		{
			parameter.ParameterName = NormalizeParameterName(parameter.ParameterName);
		}
	}

	/// <summary>
	/// Normalizes one parameter name to lowercase.
	/// </summary>
	/// <param name="parameterName">The parameter name.</param>
	/// <returns>The lowercase parameter name.</returns>
	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "PostgreSQL folds unquoted identifiers and parameter names to lowercase, so the lowercase form is the canonical one here.")]
	internal static string NormalizeParameterName(string parameterName)
		=> parameterName.ToLowerInvariant();

	/// <summary>
	/// Validates that <paramref name="connection"/> is in a usable state, throwing if it is closed or broken.
	/// </summary>
	/// <param name="connection">The <see cref="NpgsqlConnection"/> to validate.</param>
	/// <exception cref="InvalidOperationException">
	/// Thrown when <paramref name="connection"/> is in a <see cref="ConnectionState.Closed"/> or
	/// <see cref="ConnectionState.Broken"/> state.
	/// </exception>
	private static void RaiseIfConnectionInvalid(NpgsqlConnection connection)
	{
		if (connection.State is ConnectionState.Closed or ConnectionState.Broken)
		{
			throw new InvalidOperationException($"The connection state is invalid. Current state: {connection.State}");
		}
	}

	// CA1034 fires on the compiler-generated wrapper type behind every extension(...) block; RCS1263 does not
	// recognize a <param> tag on the extension's own receiver parameter. Both are false positives specific to
	// this C# 14 syntax, not yet understood by these analyzer versions.
#pragma warning disable CA1034, RCS1263
	/// <summary>
	/// Defines extension members for <see cref="NpgsqlConnection"/> that execute SQL commands, run binary imports,
	/// and acquire, release, or attempt session- and transaction-scoped advisory locks.
	/// </summary>
	/// <param name="connection">The open <see cref="NpgsqlConnection"/> extended by these members.</param>
	extension(NpgsqlConnection connection)
	{
		/// <summary>
		/// Executes a non-query SQL command on an open connection using a low-level command configurator,
		/// returning the number of rows affected.
		/// </summary>
		/// <param name="sqlQuery">The SQL command text or stored-procedure name to execute.</param>
		/// <param name="commandType">The type of the command. Defaults to <see cref="CommandType.Text"/>.</param>
		/// <param name="commandConfigurator">
		/// An optional callback that receives the <see cref="NpgsqlCommand"/> and configures it fully,
		/// including setting a transaction or adding parameters.
		/// </param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task{TResult}"/> that returns the number of rows affected.</returns>
		/// <exception cref="InvalidOperationException">Thrown when the connection is in a closed or broken state.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Parameter names are normalised to lowercase before execution.</para>
		/// </remarks>
		internal async Task<int> ExecuteNonQueryAsync(
			string sqlQuery,
			CommandType commandType = CommandType.Text,
			Action<NpgsqlCommand>? commandConfigurator = null,
			CancellationToken cancellationToken = default)
		{
			RaiseIfConnectionInvalid(connection);

			NpgsqlCommand command = connection.CreateCommand();
			await using (command.ConfigureAwait(false))
			{
				command.CommandText = sqlQuery;
				command.CommandType = commandType;
				commandConfigurator?.Invoke(command);
				NormalizeParameterNames(command.Parameters);
				return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}
		}

		/// <summary>
		/// Executes a scalar SQL query on an open connection using a low-level command configurator,
		/// returning the first column of the first row or <see langword="default"/> if the result set is empty.
		/// </summary>
		/// <typeparam name="T">The expected CLR type of the scalar return value; must be non-nullable.</typeparam>
		/// <param name="sqlQuery">The SQL query text or stored-procedure name to execute.</param>
		/// <param name="commandType">The type of the command. Defaults to <see cref="CommandType.Text"/>.</param>
		/// <param name="commandConfigurator">
		/// An optional callback that receives the <see cref="NpgsqlCommand"/> and configures it fully,
		/// including setting a transaction or adding parameters.
		/// </param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns the scalar value converted to <typeparamref name="T"/> (a different server numeric type is
		/// converted with the invariant culture), or <see langword="default"/> when the result set is empty or the value is a SQL NULL.
		/// </returns>
		/// <exception cref="InvalidOperationException">Thrown when the connection is in a closed or broken state.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Parameter names are normalised to lowercase before execution.</para>
		/// </remarks>
		internal async Task<T?> ExecuteScalarAsync<T>(
			string sqlQuery,
			CommandType commandType = CommandType.Text,
			Action<NpgsqlCommand>? commandConfigurator = null,
			CancellationToken cancellationToken = default)
			where T : notnull
		{
			RaiseIfConnectionInvalid(connection);

			NpgsqlCommand command = connection.CreateCommand();
			await using (command.ConfigureAwait(false))
			{
				command.CommandText = sqlQuery;
				command.CommandType = commandType;
				commandConfigurator?.Invoke(command);
				NormalizeParameterNames(command.Parameters);
				object? result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
				return PostgreSqlScalar.Convert<T>(result);
			}
		}

		/// <summary>
		/// Executes a SQL query on an open connection using a low-level command configurator and streams
		/// results row-by-row as an <see cref="IAsyncEnumerable{T}"/>.
		/// </summary>
		/// <typeparam name="T">The CLR type produced for each result-set row; must be non-nullable.</typeparam>
		/// <param name="sqlQuery">The SQL query text or stored-procedure name to execute.</param>
		/// <param name="recordConvertFunc">An asynchronous delegate that converts each <see cref="IPostgreSqlRecord"/> row.</param>
		/// <param name="commandType">The type of the command. Defaults to <see cref="CommandType.Text"/>.</param>
		/// <param name="commandConfigurator">
		/// An optional callback that receives the <see cref="NpgsqlCommand"/> and configures it fully,
		/// including setting a transaction or adding parameters.
		/// </param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>An <see cref="IAsyncEnumerable{T}"/> that yields one converted object per result-set row.</returns>
		/// <exception cref="InvalidOperationException">Thrown when the connection is in a closed or broken state.</exception>
		/// <remarks>
		/// <para>The connection remains open until the async enumerable is fully consumed or the enumerator is disposed.</para>
		/// <para>Parameter names are normalised to lowercase before execution.</para>
		/// </remarks>
		internal async IAsyncEnumerable<T> ExecuteReaderStreamAsync<T>(
			string sqlQuery,
			Func<IPostgreSqlRecord, Task<T>> recordConvertFunc,
			CommandType commandType = CommandType.Text,
			Action<NpgsqlCommand>? commandConfigurator = null,
			[EnumeratorCancellation] CancellationToken cancellationToken = default)
			where T : notnull
		{
			RaiseIfConnectionInvalid(connection);

			NpgsqlCommand command = connection.CreateCommand();
			await using (command.ConfigureAwait(false))
			{
				command.CommandText = sqlQuery;
				command.CommandType = commandType;
				commandConfigurator?.Invoke(command);
				NormalizeParameterNames(command.Parameters);
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						yield return await recordConvertFunc(new PostgreSqlRecord(reader)).ConfigureAwait(false);
					}
				}
			}
		}

		/// <summary>
		/// Executes a SQL query on an open connection using a low-level command configurator and returns the first
		/// result row converted by <paramref name="recordConvertFunc"/>, or <see langword="default"/> if the result set is empty.
		/// </summary>
		/// <typeparam name="T">The CLR type produced from the first result-set row; must be non-nullable.</typeparam>
		/// <param name="sqlQuery">The SQL query text or stored-procedure name to execute.</param>
		/// <param name="recordConvertFunc">An asynchronous delegate that converts the first <see cref="IPostgreSqlRecord"/> row.</param>
		/// <param name="commandType">The type of the command. Defaults to <see cref="CommandType.Text"/>.</param>
		/// <param name="commandConfigurator">
		/// An optional callback that receives the <see cref="NpgsqlCommand"/> and configures it fully,
		/// including setting a transaction or adding parameters.
		/// </param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns the first converted row, or <see langword="default"/> when the result set is empty.
		/// </returns>
		/// <exception cref="InvalidOperationException">Thrown when the connection is in a closed or broken state.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Parameter names are normalised to lowercase before execution.</para>
		/// </remarks>
		internal async Task<T?> ExecuteReaderFirstAsync<T>(
			string sqlQuery,
			Func<IPostgreSqlRecord, Task<T>> recordConvertFunc,
			CommandType commandType = CommandType.Text,
			Action<NpgsqlCommand>? commandConfigurator = null,
			CancellationToken cancellationToken = default)
			where T : notnull
		{
			RaiseIfConnectionInvalid(connection);

			NpgsqlCommand command = connection.CreateCommand();
			await using (command.ConfigureAwait(false))
			{
				command.CommandText = sqlQuery;
				command.CommandType = commandType;
				commandConfigurator?.Invoke(command);
				NormalizeParameterNames(command.Parameters);
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
					{
						return await recordConvertFunc(new PostgreSqlRecord(reader)).ConfigureAwait(false);
					}
				}
			}

			return default;
		}

		/// <summary>
		/// Executes a non-query SQL command on an existing open connection and returns the number of rows affected.
		/// </summary>
		/// <param name="sqlQuery">The SQL command text or stored-procedure name to execute.</param>
		/// <param name="commandType">The type of the command. Defaults to <see cref="CommandType.Text"/>.</param>
		/// <param name="parameterConfigurator">An optional callback to configure command parameters.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task{TResult}"/> that returns the number of rows affected.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentException">Thrown when <paramref name="sqlQuery"/> is <see langword="null"/>, empty, or whitespace.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the connection is in a closed or broken state.</exception>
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
			ArgumentNullException.ThrowIfNull(connection);
			ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);

			RaiseIfConnectionInvalid(connection);

			return connection.ExecuteNonQueryAsync(
				sqlQuery,
				commandType,
				command => parameterConfigurator?.Invoke(command.Parameters),
				cancellationToken
			);
		}

		/// <summary>
		/// Executes a scalar SQL query on an existing open connection and returns the first column of the first row.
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
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentException">Thrown when <paramref name="sqlQuery"/> is <see langword="null"/>, empty, or whitespace.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the connection is in a closed or broken state.</exception>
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
			ArgumentNullException.ThrowIfNull(connection);
			ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);

			RaiseIfConnectionInvalid(connection);

			return connection.ExecuteScalarAsync<T>(
				sqlQuery,
				commandType,
				command => parameterConfigurator?.Invoke(command.Parameters),
				cancellationToken
			);
		}

		/// <summary>
		/// Executes a SQL query on an existing open connection and streams results row-by-row as an <see cref="IAsyncEnumerable{T}"/>.
		/// </summary>
		/// <typeparam name="T">The CLR type produced for each result-set row; must be non-nullable.</typeparam>
		/// <param name="sqlQuery">The SQL query text or stored-procedure name to execute.</param>
		/// <param name="recordConvertFunc">An asynchronous delegate that converts each <see cref="IPostgreSqlRecord"/> row.</param>
		/// <param name="commandType">The type of the command. Defaults to <see cref="CommandType.Text"/>.</param>
		/// <param name="parameterConfigurator">An optional callback to configure command parameters.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>An <see cref="IAsyncEnumerable{T}"/> that yields one converted object per result-set row.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection or <paramref name="recordConvertFunc"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentException">Thrown when <paramref name="sqlQuery"/> is <see langword="null"/>, empty, or whitespace.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the connection is in a closed or broken state.</exception>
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
			ArgumentNullException.ThrowIfNull(connection);
			ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);
			ArgumentNullException.ThrowIfNull(recordConvertFunc);

			RaiseIfConnectionInvalid(connection);

			return connection.ExecuteReaderStreamAsync(
				sqlQuery,
				recordConvertFunc,
				commandType,
				command => parameterConfigurator?.Invoke(command.Parameters),
				cancellationToken
			);
		}

		/// <summary>
		/// Executes a SQL query on an existing open connection and returns the first result row converted by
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
		/// <exception cref="ArgumentNullException">Thrown when the connection or <paramref name="recordConvertFunc"/> is <see langword="null"/>.</exception>
		/// <exception cref="ArgumentException">Thrown when <paramref name="sqlQuery"/> is <see langword="null"/>, empty, or whitespace.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the connection is in a closed or broken state.</exception>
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
			ArgumentNullException.ThrowIfNull(connection);
			ArgumentException.ThrowIfNullOrWhiteSpace(sqlQuery);
			ArgumentNullException.ThrowIfNull(recordConvertFunc);

			RaiseIfConnectionInvalid(connection);

			return connection.ExecuteReaderFirstAsync(
				sqlQuery,
				recordConvertFunc,
				commandType,
				command => parameterConfigurator?.Invoke(command.Parameters),
				cancellationToken
			);
		}

		/// <summary>
		/// Opens a binary import stream on the connection via a <c>COPY … FROM STDIN BINARY</c> command, delegates
		/// write operations to <paramref name="importAction"/> through a <see cref="NpgsqlBinaryImporter"/>,
		/// and completes the import before disposing the importer.
		/// </summary>
		/// <param name="copyCommand">The <c>COPY … FROM STDIN BINARY</c> SQL command string to begin the import.</param>
		/// <param name="importAction">
		/// An asynchronous delegate that writes rows to the <see cref="NpgsqlBinaryImporter"/>.
		/// The importer is completed automatically after this delegate returns.
		/// </param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that represents the asynchronous import operation.</returns>
		/// <exception cref="ArgumentNullException">
		/// Thrown when the connection, <paramref name="copyCommand"/>, or <paramref name="importAction"/> is <see langword="null"/>.
		/// </exception>
		/// <exception cref="ArgumentException">Thrown when <paramref name="copyCommand"/> is empty or whitespace.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// </remarks>
		public async Task ExecuteBinaryImportAsync(
			string copyCommand,
			Func<NpgsqlBinaryImporter, Task> importAction,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);
			ArgumentException.ThrowIfNullOrWhiteSpace(copyCommand);
			ArgumentNullException.ThrowIfNull(importAction);

			RaiseIfConnectionInvalid(connection);

			NpgsqlBinaryImporter importer = await connection.BeginBinaryImportAsync(copyCommand, cancellationToken).ConfigureAwait(false);
			await using (importer.ConfigureAwait(false))
			{
				await importAction(importer).ConfigureAwait(false);
				await importer.CompleteAsync(cancellationToken).ConfigureAwait(false);
			}
		}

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

		/// <summary>
		/// Releases the exclusive session-level advisory lock identified by <paramref name="lockKey"/> on the connection.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the advisory lock to release.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was released;
		/// <see langword="false"/> if the lock was not held.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_unlock</c>.</para>
		/// </remarks>
		public Task<bool> ReleaseAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteScalarAsync<bool>(
					"SELECT pg_advisory_unlock(@key)",
					parameterConfigurator: parameters => parameters.AddWithValue("key", lockKey),
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Releases the exclusive session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was released;
		/// <see langword="false"/> if the lock was not held.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_unlock</c>.</para>
		/// </remarks>
		public Task<bool> ReleaseAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteScalarAsync<bool>(
					"SELECT pg_advisory_unlock(@key1, @key2)",
					parameterConfigurator: parameters =>
					{
						parameters.AddWithValue("key1", resourceType);
						parameters.AddWithValue("key2", resourceId);
					},
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Releases all session-level advisory locks held on the connection.
		/// </summary>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task"/> that completes when all advisory locks have been released.</returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_unlock_all()</c>, which releases every advisory lock held by the current session.</para>
		/// </remarks>
		public Task ReleaseAllAdvisoryLocksAsync(
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteNonQueryAsync(
					"SELECT pg_advisory_unlock_all()",
					parameterConfigurator: null,
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Releases the shared session-level advisory lock identified by <paramref name="lockKey"/> on the connection.
		/// </summary>
		/// <param name="lockKey">The 64-bit key that identifies the shared advisory lock to release.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was released;
		/// <see langword="false"/> if the lock was not held.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_unlock_shared</c>.</para>
		/// </remarks>
		public Task<bool> ReleaseSharedAdvisoryLockAsync(
			long lockKey,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteScalarAsync<bool>(
					"SELECT pg_advisory_unlock_shared(@key)",
					parameterConfigurator: parameters => parameters.AddWithValue("key", lockKey),
					cancellationToken: cancellationToken
				);
		}

		/// <summary>
		/// Releases the shared session-level advisory lock identified by the composite key
		/// (<paramref name="resourceType"/>, <paramref name="resourceId"/>) on the connection.
		/// </summary>
		/// <param name="resourceType">The 32-bit resource-type component of the composite lock key.</param>
		/// <param name="resourceId">The 32-bit resource-ID component of the composite lock key.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>
		/// A <see cref="Task{TResult}"/> that returns <see langword="true"/> if the lock was released;
		/// <see langword="false"/> if the lock was not held.
		/// </returns>
		/// <exception cref="ArgumentNullException">Thrown when the connection is <see langword="null"/>.</exception>
		/// <remarks>
		/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
		/// <para>Uses <c>pg_advisory_unlock_shared</c>.</para>
		/// </remarks>
		public Task<bool> ReleaseSharedAdvisoryLockAsync(
			int resourceType,
			int resourceId,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(connection);

			return connection.ExecuteScalarAsync<bool>(
					"SELECT pg_advisory_unlock_shared(@key1, @key2)",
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

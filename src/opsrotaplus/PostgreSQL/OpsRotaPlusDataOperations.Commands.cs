// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

internal sealed partial class OpsRotaPlusDataOperations
{
	#region Command helpers
	/// <summary>
	/// Opens a connection, runs one statement on it, as the ambient audit actor when there is one, and closes it. A failure after the connection is open is logged under
	/// <paramref name="failureMessage"/> and rethrown.
	/// </summary>
	/// <typeparam name="TResult">The type <paramref name="run"/> returns.</typeparam>
	/// <param name="sql">The statement.</param>
	/// <param name="bind">Adds the parameters of the statement, or <see langword="null"/> when it has none.</param>
	/// <param name="run">Executes the command and reads its result.</param>
	/// <param name="failureMessage">The message the operation logs when it fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what <paramref name="run"/> returns.</returns>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "Every caller passes a literal statement of this class; values travel as parameters.")]
	private async Task<TResult> ExecuteCommandAsync<TResult>(
		string sql,
		Action<NpgsqlParameterCollection>? bind,
		Func<NpgsqlCommand, Task<TResult>> run,
		string failureMessage,
		CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			try
			{
				NpgsqlCommand command = connection.CreateCommand();
				await using (command.ConfigureAwait(false))
				{
					command.CommandText = sql;
					command.CommandType = CommandType.Text;
					bind?.Invoke(command.Parameters);

					return await OpsRotaPlusCommands.RunAsActorAsync(command, run, cancellationToken).ConfigureAwait(false);
				}
			}
			catch (Exception ex)
			{
				logger?.LogException(failureMessage, ex);
				throw;
			}
			finally
			{
				await connection.CloseAsync().ConfigureAwait(false);
			}
		}
	}

	/// <summary>Maps every row the command returns.</summary>
	/// <typeparam name="T">The type a row is mapped to.</typeparam>
	/// <param name="command">The command to execute.</param>
	/// <param name="map">Maps the row the reader is positioned on.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the mapped rows.</returns>
	private static async Task<List<T>> ReadRowsAsync<T>(
		NpgsqlCommand command,
		Func<NpgsqlDataReader, CancellationToken, Task<T>> map,
		CancellationToken cancellationToken)
	{
		List<T> rows = [];
		NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
		await using (reader.ConfigureAwait(false))
		{
			while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
			{
				rows.Add(await map(reader, cancellationToken).ConfigureAwait(false));
			}
		}

		return rows;
	}

	/// <summary>Runs a query and maps every row.</summary>
	/// <typeparam name="T">The type a row is mapped to.</typeparam>
	/// <param name="sql">The statement.</param>
	/// <param name="bind">Adds the parameters of the statement, or <see langword="null"/> when it has none.</param>
	/// <param name="map">Maps the row the reader is positioned on.</param>
	/// <param name="failureMessage">The message logged when the operation fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the mapped rows.</returns>
	private Task<IReadOnlyList<T>> QueryListAsync<T>(
		string sql,
		Action<NpgsqlParameterCollection>? bind,
		Func<NpgsqlDataReader, CancellationToken, Task<T>> map,
		string failureMessage,
		CancellationToken cancellationToken)
		=> ExecuteCommandAsync<IReadOnlyList<T>>(
			sql,
			bind,
			async command => await ReadRowsAsync(command, map, cancellationToken).ConfigureAwait(false),
			failureMessage,
			cancellationToken);

	/// <summary>
	/// Runs an active-list query whose <c>@LIMIT</c> parameter is one above <see cref="MaxActiveRows"/>, and fails the calling operation when that
	/// extra row comes back.
	/// </summary>
	/// <typeparam name="T">The type a row is mapped to.</typeparam>
	/// <param name="sql">The statement.</param>
	/// <param name="map">Maps the row the reader is positioned on.</param>
	/// <param name="failureMessage">The message logged when the operation fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <param name="method">The calling operation, which the failure names.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the mapped rows.</returns>
	private Task<IReadOnlyList<T>> QueryActiveListAsync<T>(
		string sql,
		Func<NpgsqlDataReader, CancellationToken, Task<T>> map,
		string failureMessage,
		CancellationToken cancellationToken,
		[CallerMemberName] string method = "")
		=> ExecuteCommandAsync<IReadOnlyList<T>>(
			sql,
			parameters => parameters.AddWithValue("@LIMIT", MaxActiveRows + 1),
			async command =>
			{
				List<T> rows = await ReadRowsAsync(command, map, cancellationToken).ConfigureAwait(false);
				ThrowIfOverRowCap(rows.Count, method);

				return rows;
			},
			failureMessage,
			cancellationToken);

	/// <summary>Runs a query and maps its first row; <see langword="null"/> when there is none.</summary>
	/// <typeparam name="T">The type a row is mapped to.</typeparam>
	/// <param name="sql">The statement.</param>
	/// <param name="bind">Adds the parameters of the statement.</param>
	/// <param name="map">Maps the row the reader is positioned on.</param>
	/// <param name="failureMessage">The message logged when the operation fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the mapped row, or <see langword="null"/>.</returns>
	private Task<T?> QuerySingleAsync<T>(
		string sql,
		Action<NpgsqlParameterCollection> bind,
		Func<NpgsqlDataReader, CancellationToken, Task<T>> map,
		string failureMessage,
		CancellationToken cancellationToken)
		where T : class
		=> ExecuteCommandAsync<T?>(
			sql,
			bind,
			async command =>
			{
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
						? await map(reader, cancellationToken).ConfigureAwait(false)
						: null;
				}
			},
			failureMessage,
			cancellationToken);

	/// <summary>Runs a statement that changes rows; <see langword="true"/> when it changed at least one.</summary>
	/// <param name="sql">The statement.</param>
	/// <param name="bind">Adds the parameters of the statement.</param>
	/// <param name="failureMessage">The message logged when the operation fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <param name="onExecuted">Runs once the statement has committed.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns whether a row changed.</returns>
	private async Task<bool> ExecuteChangeAsync(
		string sql,
		Action<NpgsqlParameterCollection> bind,
		string failureMessage,
		CancellationToken cancellationToken,
		Action? onExecuted = null)
	{
		bool changed = await ExecuteCommandAsync(
			sql,
			bind,
			async command => await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0,
			failureMessage,
			cancellationToken).ConfigureAwait(false);
		onExecuted?.Invoke();

		return changed;
	}

	/// <summary>Runs an insert that returns the identifier of the new row.</summary>
	/// <param name="sql">The statement.</param>
	/// <param name="bind">Adds the parameters of the statement.</param>
	/// <param name="missingIdMessage">The message of the <see cref="DataException"/> thrown when no identifier comes back.</param>
	/// <param name="failureMessage">The message logged when the operation fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <param name="onInserted">Runs once the row has committed.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the new identifier.</returns>
	private async Task<Guid> InsertAsync(
		string sql,
		Action<NpgsqlParameterCollection> bind,
		string missingIdMessage,
		string failureMessage,
		CancellationToken cancellationToken,
		Action? onInserted = null)
	{
		Guid id = await ExecuteCommandAsync(
			sql,
			bind,
			async command => await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is Guid newId
				? newId
				: throw new DataException(missingIdMessage),
			failureMessage,
			cancellationToken).ConfigureAwait(false);
		onInserted?.Invoke();

		return id;
	}
	#endregion Command helpers
}

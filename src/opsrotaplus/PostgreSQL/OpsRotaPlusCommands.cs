// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>Runs one statement of a store, as the ambient <see cref="OpsRotaPlusAuditActor"/> when there is one.</summary>
/// <remarks>
/// With an actor the statement runs in a transaction that sets <c>app.user</c> for that transaction only, so a pooled
/// connection keeps no actor. Without one it runs as it is.
/// </remarks>
internal static class OpsRotaPlusCommands
{
	/// <summary>Creates a command for a statement, binds its parameters and runs it.</summary>
	/// <typeparam name="TResult">The type <paramref name="run"/> returns.</typeparam>
	/// <param name="dataSource">The database.</param>
	/// <param name="sql">The statement.</param>
	/// <param name="bind">Adds the parameters of the statement.</param>
	/// <param name="run">Executes the command and reads its result; a reader it opens is disposed when it returns.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what <paramref name="run"/> returns.</returns>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
		Justification = "Every caller passes a statement built from literals of its class; values travel as parameters.")]
	public static async Task<TResult> ExecuteAsync<TResult>(
		NpgsqlDataSource dataSource,
		string sql,
		Action<NpgsqlParameterCollection> bind,
		Func<NpgsqlCommand, Task<TResult>> run,
		CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (OpsRotaPlusAuditActor.Current is null)
		{
			NpgsqlCommand command = dataSource.CreateCommand(sql);
			await using (command.ConfigureAwait(false))
			{
				bind(command.Parameters);

				return await run(command).ConfigureAwait(false);
			}
		}

		// A transaction needs a connection of its own.
		NpgsqlConnection connection = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			NpgsqlCommand command = connection.CreateCommand();
			await using (command.ConfigureAwait(false))
			{
				command.CommandText = sql;
				bind(command.Parameters);

				return await RunAsActorAsync(command, run, cancellationToken).ConfigureAwait(false);
			}
		}
	}

	/// <summary>Runs a command that has an open connection.</summary>
	/// <typeparam name="TResult">The type <paramref name="run"/> returns.</typeparam>
	/// <param name="command">The command, with its statement and parameters.</param>
	/// <param name="run">Executes the command and reads its result; a reader it opens is disposed when it returns.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns what <paramref name="run"/> returns, after the statement committed.</returns>
	public static async Task<TResult> RunAsActorAsync<TResult>(NpgsqlCommand command, Func<NpgsqlCommand, Task<TResult>> run, CancellationToken cancellationToken)
	{
		string? actor = OpsRotaPlusAuditActor.Current;
		if (actor is null)
		{
			return await run(command).ConfigureAwait(false);
		}

		NpgsqlConnection connection = command.Connection!;
		NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
		await using (transaction.ConfigureAwait(false))
		{
			NpgsqlCommand setActor = new("SELECT set_config('app.user', @actor, true)", connection, transaction);
			await using (setActor.ConfigureAwait(false))
			{
				setActor.Parameters.AddWithValue("@actor", actor);
				_ = await setActor.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}

			command.Transaction = transaction;
			TResult result = await run(command).ConfigureAwait(false);
			await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

			return result;
		}
	}
}

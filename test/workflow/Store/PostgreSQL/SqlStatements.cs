// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>Runs the fixed statements of the limit tests.</summary>
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is fixed literals of the tests with generated names; nothing is user input.")]
internal static class SqlStatements
{
	/// <summary>Runs statements as one command, which PostgreSQL runs in one transaction.</summary>
	/// <param name="dataSource">The database.</param>
	/// <param name="sql">The statements.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the statements have run.</returns>
	public static async Task ExecuteAsync(NpgsqlDataSource dataSource, string sql, CancellationToken cancellationToken = default)
	{
		NpgsqlCommand command = dataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Reads the first column of the first row a statement returns, such as the output of a procedure.</summary>
	/// <param name="dataSource">The database.</param>
	/// <param name="sql">The statement.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the value, or <see langword="null"/> when there is no row.</returns>
	public static async Task<object?> ReadValueAsync(NpgsqlDataSource dataSource, string sql, CancellationToken cancellationToken = default)
	{
		NpgsqlCommand command = dataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Reads the first column, a text, of every row a query returns.</summary>
	/// <param name="dataSource">The database.</param>
	/// <param name="sql">The query.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the values in row order.</returns>
	public static async Task<string[]> ReadStringsAsync(NpgsqlDataSource dataSource, string sql, CancellationToken cancellationToken = default)
	{
		List<string> rows = [];
		NpgsqlCommand command = dataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					rows.Add(reader.GetString(0));
				}
			}
		}

		return [.. rows];
	}
}

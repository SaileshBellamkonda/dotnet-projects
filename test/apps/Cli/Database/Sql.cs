// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Runs statements of the tests.
/// </summary>
internal static class Sql
{
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is built by a test.")]
	internal static async Task<object?> RunAsync(string database, string sql, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = new(database);
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
			NpgsqlCommand command = new(sql, connection);
			await using (command.ConfigureAwait(false))
			{
				return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
			}
		}
	}

	/// <summary>
	/// Waits until a session of the database sleeps, and returns its process id.
	/// </summary>
	internal static async Task<int> WaitForSleeperAsync(string database, CancellationToken cancellationToken)
	{
		for (int attempt = 0; attempt < 300; attempt++)
		{
			object? pid = await RunAsync(
				database,
				"SELECT pid FROM pg_catalog.pg_stat_activity WHERE datname = current_database() AND wait_event = 'PgSleep'",
				cancellationToken).ConfigureAwait(false);
			if (pid is int sleeper)
			{
				return sleeper;
			}

			await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
		}

		throw new TimeoutException("No session of the database sleeps.");
	}
}

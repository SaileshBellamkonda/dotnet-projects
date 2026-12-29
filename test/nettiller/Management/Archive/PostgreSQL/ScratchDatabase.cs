// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive.PostgreSQL;

/// <summary>A database of one test's own in the shared container, so that a test never touches the fixture's database.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Used by public test classes.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The database name is generated here; nothing is user input.")]
public sealed class ScratchDatabase : IAsyncDisposable
{
	private readonly string _serverConnectionString;

	private readonly string _name;

	private ScratchDatabase(string serverConnectionString, string name)
	{
		_serverConnectionString = serverConnectionString;
		_name = name;
		DataSource = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(serverConnectionString) { Database = name }.ConnectionString);
	}

	/// <summary>Gets the data source of the new database.</summary>
	/// <value>The data source; disposed with the database.</value>
	public NpgsqlDataSource DataSource { get; }

	/// <summary>Creates an empty database.</summary>
	/// <param name="serverConnectionString">A superuser connection string of the container, password included.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the database.</returns>
	public static async Task<ScratchDatabase> CreateAsync(string serverConnectionString, CancellationToken cancellationToken = default)
	{
		string name = "versions_" + Guid.NewGuid().ToString("N");
		await ExecuteOnServerAsync(serverConnectionString, $"CREATE DATABASE {name}", cancellationToken).ConfigureAwait(false);

		return new ScratchDatabase(serverConnectionString, name);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await DataSource.DisposeAsync().ConfigureAwait(false);
		await ExecuteOnServerAsync(_serverConnectionString, $"DROP DATABASE IF EXISTS {_name} WITH (FORCE)", CancellationToken.None).ConfigureAwait(false);
	}

	private static async Task ExecuteOnServerAsync(string connectionString, string sql, CancellationToken cancellationToken)
	{
		NpgsqlDataSource server = NpgsqlDataSource.Create(connectionString);
		await using (server.ConfigureAwait(false))
		{
			await SchemaScripts.RunAsync(server, sql, cancellationToken).ConfigureAwait(false);
		}
	}
}


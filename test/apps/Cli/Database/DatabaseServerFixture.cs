// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// One PostgreSQL 16 server in a container for the tests of a class, each of which takes an empty database of its own.
/// </summary>
/// <remarks>
/// When no Docker engine answers, the tests that ask for a database skip with the reason. When an engine answers and the
/// container cannot be started, the failure propagates and the tests fail.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit class fixtures must be public.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The database name is generated here.")]
public sealed class DatabaseServerFixture : IAsyncLifetime
{
	private PostgreSqlContainer? _container;

	private string? _skipReason;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(CancellationToken.None).ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			_skipReason = engine.Reason ?? "No Docker engine is reachable.";
			return;
		}

		_container = new PostgreSqlBuilder("postgres:16-alpine").Build();
		await _container.StartAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Creates an empty database, or skips the calling test when no Docker engine answers.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the connection string of the database, password included.</returns>
	public async Task<string> CreateDatabaseAsync(CancellationToken cancellationToken = default)
	{
		if (_skipReason is not null)
		{
			Assert.Skip(_skipReason);
		}

		string server = _container!.GetConnectionString();
		string name = "deploy_" + Guid.NewGuid().ToString("N");

		NpgsqlConnection connection = new(server);
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
			NpgsqlCommand command = new($"CREATE DATABASE {name}", connection);
			await using (command.ConfigureAwait(false))
			{
				await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
			}
		}

		return new NpgsqlConnectionStringBuilder(server) { Database = name }.ConnectionString;
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}
	}
}

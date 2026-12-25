// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Http;

namespace GoldBull.Connections.PostgreSQL;

/// <summary>Tests adding the schema to a database that exists, and the privileges that the read-me gives an application role.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The statements are the repository's scripts and names that this class generates.")]
public sealed class TokenStoreDeploymentTests(TokenStoreDatabaseFixture database) : IClassFixture<TokenStoreDatabaseFixture>
{
	private static readonly OAuth2TokenState s_state = new()
	{
		AccessToken = "kept",
		TokenType = "Bearer",
		ExpiresAt = new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero),
	};

	[Fact]
	public async Task ADatabaseWithCore_GainsTheSchema_AndASecondRunKeepsTheTokens()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string connectionString = await CreateDatabaseAsync(ct);
		await RunAsync(connectionString, TokenStoreDatabaseFixture.Scripts("core"), ct);

		await RunAsync(connectionString, TokenStoreDatabaseFixture.Scripts("connections"), ct);
		using TokenStoreHost host = new(connectionString, "tests", TokenStoreHost.KeyA);
		await host.StartAsync(ct);
		_ = await host.Store.UpdateAsync("key", static (_, _) => ValueTask.FromResult(s_state), ct);
		await RunAsync(connectionString, TokenStoreDatabaseFixture.Scripts("connections"), ct);

		Assert.Equal(s_state, await host.Store.GetAsync("key", ct));
		Assert.Equal(1, await ScalarAsync<int>(connectionString, "SELECT connections.get_version()", ct));
		Assert.Equal(1L, await ScalarAsync<long>(connectionString, "SELECT count(*) FROM core.schema_versions WHERE schema_name = 'connections'", ct));
	}

	[Fact]
	public async Task AnApplicationRole_NeedsOnlyTheDocumentedPrivileges()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string connectionString = await CreateDatabaseAsync(ct);
		await RunAsync(connectionString, TokenStoreDatabaseFixture.Scripts("core").Concat(TokenStoreDatabaseFixture.Scripts("connections")), ct);
		string role = "app_" + Guid.NewGuid().ToString("N");

		// The statements of the package read-me
		await RunAsync(
			connectionString,
			[
				$"""
				CREATE ROLE {role} LOGIN PASSWORD 'app';
				GRANT USAGE ON SCHEMA connections TO {role};
				GRANT EXECUTE ON ALL ROUTINES IN SCHEMA connections TO {role};
				""",
			],
			ct);
		string appConnection = new NpgsqlConnectionStringBuilder(connectionString) { Username = role, Password = "app" }.ConnectionString;
		using TokenStoreHost host = new(appConnection, "tests", TokenStoreHost.KeyA);
		await host.StartAsync(ct);

		_ = await host.Store.UpdateAsync("key", static (_, _) => ValueTask.FromResult(s_state), ct);

		Assert.Equal(s_state, await host.Store.GetAsync("key", ct));
		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync<long>(appConnection, "SELECT count(*) FROM connections.oauth2_tokens", ct));
		Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
		Assert.Equal(
			1L,
			await ScalarAsync<long>(connectionString, "SELECT count(*) FROM core.audit_table_row_last_accessed WHERE table_schema = 'connections'", ct));
	}

	private static async Task RunAsync(string connectionString, IEnumerable<string> statements, CancellationToken cancellationToken)
	{
		using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(connectionString);
		foreach (string statement in statements)
		{
			using NpgsqlCommand command = dataSource.CreateCommand(statement);
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private static async Task<T> ScalarAsync<T>(string connectionString, string statement, CancellationToken cancellationToken)
	{
		using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(connectionString);
		using NpgsqlCommand command = dataSource.CreateCommand(statement);
		return (T)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
	}

	private async Task<string> CreateDatabaseAsync(CancellationToken cancellationToken)
	{
		NpgsqlConnectionStringBuilder created = new(database.RequireConnectionString()) { Database = "deploy_" + Guid.NewGuid().ToString("N") };
		await RunAsync(database.RequireConnectionString(), [$"CREATE DATABASE {created.Database}"], cancellationToken).ConfigureAwait(false);
		return created.ConnectionString;
	}
}

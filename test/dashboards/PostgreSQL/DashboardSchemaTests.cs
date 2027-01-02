// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.PostgreSQL;

/// <summary>The dashboards script: that it applies where it belongs and that the tables bound what is stored.</summary>
[Collection(nameof(DashboardDatabaseCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public type.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Fixed text and this repository's scripts; nothing is user input.")]
public sealed class DashboardSchemaTests(DashboardDatabaseFixture fixture)
{
	[Fact]
	[Trait("Case", "TC-STORE-001")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheScript_RecordsVersionOne_AndRunsAgain()
	{
		await SchemaScripts.RunAsync(fixture.DataSource, "dashboards").ConfigureAwait(true);

		Assert.Equal(1, await ScalarAsync(fixture.DataSource, "SELECT dashboards.get_version()").ConfigureAwait(true));
		Assert.Equal(4L, await ScalarAsync(fixture.DataSource, "SELECT count(*) FROM pg_tables WHERE schemaname = 'dashboards'").ConfigureAwait(true));
	}

	[Fact]
	[Trait("Case", "TC-STORE-001")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithoutTheCoreSchema_TheScriptFailsWithAMessage()
	{
		using NpgsqlDataSource empty = await fixture.CreateEmptyDatabaseAsync().ConfigureAwait(true);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => SchemaScripts.RunAsync(empty, "dashboards")).ConfigureAwait(true);

		Assert.Equal("SV002", exception.SqlState);
		Assert.Contains("database/postgresql/core", exception.MessageText, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-STORE-002")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task OnANewerSchema_TheScriptIsRefused()
	{
		using NpgsqlDataSource database = await fixture.CreateEmptyDatabaseAsync().ConfigureAwait(true);
		await SchemaScripts.RunAsync(database, "core", "dashboards").ConfigureAwait(true);
		await SchemaScripts.ExecuteAsync(database, "INSERT INTO core.schema_versions (schema_name, version, script) VALUES ('dashboards', 2, '00002-later.pgsql')").ConfigureAwait(true);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => SchemaScripts.RunAsync(database, "dashboards")).ConfigureAwait(true);

		Assert.Equal("SV001", exception.SqlState);
	}

	[Theory]
	[Trait("Case", "TC-STORE-003")]
	[InlineData("repeat('n', 201)", "''", "'{}'")]
	[InlineData("''", "''", "'{}'")]
	[InlineData("'n'", "repeat('d', 2001)", "'{}'")]
	[InlineData("'n'", "''", "'[]'")]
	[InlineData("'n'", "''", "jsonb_build_object('filler', repeat('x', 1048576))")]
	[InlineData("'n'", "''", "jsonb_build_object('widgets', (SELECT jsonb_agg('{}'::jsonb) FROM generate_series(1, 51)))")]
	[InlineData("'n'", "''", "'{\"widgets\": 1}'")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AValueBeyondTheLimits_IsRefused(string name, string description, string definition)
	{
		string sql = $"""
			INSERT INTO dashboards.dashboards (tenant, owner_issuer, owner_subject, name, description, definition, schema_version)
			VALUES ('t', 'i', 's', {name}, {description}, {definition}, 1)
			""";

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => SchemaScripts.ExecuteAsync(fixture.DataSource, sql)).ConfigureAwait(true);

		Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
	}

	private static async Task<object?> ScalarAsync(NpgsqlDataSource dataSource, string sql)
	{
		NpgsqlCommand command = dataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}
}

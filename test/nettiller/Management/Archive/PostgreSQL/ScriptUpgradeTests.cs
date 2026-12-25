// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive.PostgreSQL;

/// <summary>Brings a database that only has the <c>nettiller</c> baseline to the script that adds the configuration archive.</summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="NetTillerPostgreSqlCollection"/>.</param>
[Collection(nameof(NetTillerPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is a fixed literal.")]
public sealed class ScriptUpgradeTests(NetTillerPostgreSqlContainerFixture fixture)
{
	private const string OUT_OF_ORDER = "SV001";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	// The lease routines and their answers are those of the baseline script; the lease store asks only for version 1 or later.
	[Fact]
	public async Task ArchiveScript_OnABaselineWithALease_RunsTwice_AndKeepsTheLeaseRoutinesWorking()
	{
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Token);
		await using (database)
		{
			await RunSchemaAsync(database, "core", int.MaxValue);
			await RunSchemaAsync(database, "nettiller", 1);
			long fence = await ReadAsync<long>(database, "SELECT fence_token FROM nettiller.fn_try_acquire_lease('device', 1, 1, 60000)");

			await RunAsync(database, Script(2));
			await RunAsync(database, Script(2));

			Assert.Equal(2, await ReadAsync<int>(database, "SELECT nettiller.get_version()"));
			Assert.Equal(2L, await ReadAsync<long>(database, "SELECT count(*) FROM core.schema_versions WHERE schema_name = 'nettiller'"));
			Assert.True(await ReadAsync<bool>(database, $"SELECT nettiller.fn_renew_lease('device', {fence})"));
			Assert.Equal("busy", await ReadAsync<string>(database, "SELECT status FROM nettiller.fn_try_acquire_lease('device', 1, 1, 60000)"));
			await RunAsync(database, $"CALL nettiller.sp_release_lease('device', {fence})");
			Assert.Equal("granted", await ReadAsync<string>(database, "SELECT status FROM nettiller.fn_try_acquire_lease('device', 1, 1, 60000)"));
		}
	}

	[Fact]
	public async Task ArchiveScript_WithoutTheBaseline_IsRefused()
	{
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Token);
		await using (database)
		{
			await RunSchemaAsync(database, "core", int.MaxValue);

			PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database, Script(2)));

			Assert.Equal(OUT_OF_ORDER, refused.SqlState);
			Assert.False(await ReadAsync<bool>(database, "SELECT to_regnamespace('nettiller') IS NOT NULL"));
		}
	}

	private static string Script(int number) => File.ReadAllText(SchemaScripts.List("nettiller").Single(script => script.Number == number).Path);

	private static async Task RunSchemaAsync(ScratchDatabase database, string schema, int upTo)
	{
		foreach ((int number, string path) in SchemaScripts.List(schema))
		{
			if (number <= upTo)
			{
				await RunAsync(database, await File.ReadAllTextAsync(path, Token));
			}
		}
	}

	private static Task RunAsync(ScratchDatabase database, string sql) => SchemaScripts.RunAsync(database.DataSource, sql, Token);

	private static async Task<T> ReadAsync<T>(ScratchDatabase database, string sql)
	{
		NpgsqlCommand command = database.DataSource.CreateCommand(sql);
		await using (command)
		{
			return (T)(await command.ExecuteScalarAsync(Token))!;
		}
	}
}

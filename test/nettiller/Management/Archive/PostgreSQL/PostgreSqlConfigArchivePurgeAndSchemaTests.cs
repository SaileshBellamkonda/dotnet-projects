// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive.PostgreSQL;

/// <summary>
/// The limit of the history, the check of the schema version and the rights that the read-me of the package lists.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="NetTillerPostgreSqlCollection"/>.</param>
[Collection(nameof(NetTillerPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The statements are literals of this class and names that it makes; nothing is user input.")]
public sealed class PostgreSqlConfigArchivePurgeAndSchemaTests(NetTillerPostgreSqlContainerFixture fixture)
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task AddAsync_WithALimit_KeepsTheNewestVersionsOfEachSource()
	{
		// Arrange
		await using ScratchDatabase database = await NewDatabaseAsync();
		PostgreSqlConfigArchiveStore store = new(database.DataSource, new ConfigArchiveOptions()) { MaxVersionsPerDevice = 2 };
		_ = await store.AddAsync(Entry("cmdb-200", "other device"), Ct);
		_ = await store.AddAsync(Entry("cmdb-100", "startup", ConfigSource.Startup), Ct);

		// Act
		foreach (string text in (string[])["one", "two", "three", "three"])
		{
			_ = await store.AddAsync(Entry("cmdb-100", text), Ct);
		}

		// Assert
		IReadOnlyList<ConfigArchiveVersion> running = await store.ListAsync("cmdb-100", ConfigSource.Running, 10, Ct);
		Assert.Equal(["three", "two"], running.Select(static version => version.Entry.Text));
		_ = Assert.Single(await store.ListAsync("cmdb-100", ConfigSource.Startup, 10, Ct));
		_ = Assert.Single(await store.ListAsync("cmdb-200", ConfigSource.Running, 10, Ct));
	}

	[Fact]
	public async Task AddAsync_WithoutALimit_KeepsEveryVersion()
	{
		// Arrange
		await using ScratchDatabase database = await NewDatabaseAsync();
		PostgreSqlConfigArchiveStore store = new(database.DataSource, new ConfigArchiveOptions());

		// Act
		foreach (string text in (string[])["one", "two", "three"])
		{
			_ = await store.AddAsync(Entry("cmdb-100", text), Ct);
		}

		// Assert
		Assert.Equal(3, (await store.ListAsync("cmdb-100", ConfigSource.Running, 10, Ct)).Count);
	}

	// A database with the first script of nettiller only is at version 1. The same store passes once the archive script ran.
	[Fact]
	public async Task EnsureSchemaAsync_RefusesAnOlderSchemaAndPassesAfterTheScripts()
	{
		// Arrange
		await using ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Ct);
		PostgreSqlConfigArchiveStore store = new(database.DataSource, new ConfigArchiveOptions());
		foreach ((int _, string path) in SchemaScripts.List("core"))
		{
			await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(path, Ct), Ct);
		}

		IReadOnlyList<(int Number, string Path)> scripts = SchemaScripts.List("nettiller");
		await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(scripts[0].Path, Ct), Ct);

		// Act
		InvalidOperationException older = await Assert.ThrowsAsync<InvalidOperationException>(() => store.EnsureSchemaAsync(Ct));
		InvalidOperationException call = await Assert.ThrowsAsync<InvalidOperationException>(() => store.ListDevicesAsync(Ct));
		foreach ((int _, string path) in scripts.Skip(1))
		{
			await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(path, Ct), Ct);
		}

		await store.EnsureSchemaAsync(Ct);

		// Assert
		Assert.Contains("is at version 1; the configuration archive requires version 2", older.Message, StringComparison.Ordinal);
		Assert.Equal(older.Message, call.Message);
		Assert.Empty(await store.ListDevicesAsync(Ct));
	}

	// A role holds exactly the rights of the read-me: enough for every call, and no more than that is granted.
	[Fact]
	public async Task Store_WithTheRightsOfTheReadMe_CompletesEveryCall()
	{
		// Arrange
		await using ScratchDatabase database = await NewDatabaseAsync();
		string role = "archive_" + Guid.NewGuid().ToString("N");
		string name = (string)(await ScalarAsync(database.DataSource, "SELECT current_database()"))!;
		string[] functions =
		[
			"get_version()",
			"fn_add_config_version(TEXT, TEXT, TEXT, TEXT, TEXT, TEXT, BOOLEAN, TIMESTAMPTZ, TEXT)",
			"fn_get_latest_config_version(TEXT, TEXT)",
			"fn_get_config_version(BIGINT)",
			"fn_list_config_versions(TEXT, TEXT, INTEGER)",
			"fn_list_config_devices()",
			"fn_purge_config_versions(TEXT, INTEGER)",
		];
		await SchemaScripts.RunAsync(database.DataSource, $"CREATE ROLE {role} LOGIN PASSWORD '{role}'; GRANT USAGE ON SCHEMA nettiller TO {role};", Ct);
		try
		{
			await using NpgsqlDataSource limited = NpgsqlDataSource.Create(
				new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = name, Username = role, Password = role, Pooling = false }.ConnectionString);
			PostgreSqlConfigArchiveStore store = new(limited, new ConfigArchiveOptions()) { MaxVersionsPerDevice = 1 };

			// Without them the failure names the rights.
			InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(() => store.ListDevicesAsync(Ct));
			foreach (string function in functions)
			{
				await SchemaScripts.RunAsync(database.DataSource, $"GRANT EXECUTE ON FUNCTION nettiller.{function} TO {role}", Ct);
			}

			// Act
			_ = await store.AddAsync(Entry("cmdb-100", "one"), Ct);
			ConfigArchiveAddResult added = await store.AddAsync(Entry("cmdb-100", "two"), Ct);

			// Assert
			Assert.Contains("missing right", refused.Message, StringComparison.Ordinal);
			Assert.Equal(added.VersionId, (await store.GetLatestAsync("cmdb-100", ConfigSource.Running, Ct))!.VersionId);
			Assert.NotNull(await store.GetAsync(added.VersionId, Ct));
			_ = Assert.Single(await store.ListAsync("cmdb-100", ConfigSource.Running, 10, Ct));
			Assert.Equal(["cmdb-100"], await store.ListDevicesAsync(Ct));
		}
		finally
		{
			// Roles belong to the server, which the other tests share.
			await SchemaScripts.RunAsync(database.DataSource, $"DROP OWNED BY {role}; DROP ROLE {role};", CancellationToken.None);
		}
	}

	private static ConfigArchiveEntry Entry(string key, string text, ConfigSource source = ConfigSource.Running) => new()
	{
		DeviceKey = key,
		Source = source,
		DeviceType = "cisco_ios",
		Text = text,
		Sha256 = text,
		CapturedAt = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero),
	};

	private static async Task<object?> ScalarAsync(NpgsqlDataSource dataSource, string statement)
	{
		await using NpgsqlCommand command = dataSource.CreateCommand(statement);
		return await command.ExecuteScalarAsync(Ct);
	}

	private async Task<ScratchDatabase> NewDatabaseAsync()
	{
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Ct);
		await SchemaScripts.InstallAsync(database.DataSource, Ct);
		return database;
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive.PostgreSQL;

/// <summary>
/// What the contract scenarios do not reach: two processes writing one history, the values that the database cannot hold and what a failure says.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="NetTillerPostgreSqlCollection"/>.</param>
[Collection(nameof(NetTillerPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes.")]
public sealed class PostgreSqlConfigArchiveStoreTests(NetTillerPostgreSqlContainerFixture fixture)
{
	private const int ROUNDS = 20;

	private const string SECRET = "snmp-server community Zq9Mark";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// Two data sources share no connection, as two worker processes do. Each round starts both writers together on a new history.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AddAsync_FromTwoWritersAtOnce_KeepsOneVersionOfEachContent(bool sameContent)
	{
		// Arrange
		await using ScratchDatabase database = await NewDatabaseAsync();
		await using NpgsqlDataSource other = NpgsqlDataSource.Create(
			new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = await DatabaseNameAsync(database) }.ConnectionString);
		PostgreSqlConfigArchiveStore first = new(database.DataSource, new ConfigArchiveOptions());
		PostgreSqlConfigArchiveStore second = new(other, new ConfigArchiveOptions());

		for (int round = 0; round < ROUNDS; round++)
		{
			string key = "cmdb-" + round.ToString(CultureInfo.InvariantCulture);
			ConfigArchiveEntry one = Entry(key, "hostname one");
			ConfigArchiveEntry two = sameContent ? one : Entry(key, "hostname two", 'b');

			// Act
			ConfigArchiveAddResult[] results = await Task.WhenAll(Task.Run(() => first.AddAsync(one, Ct), Ct), Task.Run(() => second.AddAsync(two, Ct), Ct));

			// Assert
			IReadOnlyList<ConfigArchiveVersion> history = await first.ListAsync(key, ConfigSource.Running, 10, Ct);
			int expected = sameContent ? 1 : 2;
			Assert.Equal(expected, history.Count);
			Assert.Equal(expected, results.Count(static result => result.Status == ConfigArchiveAddStatus.Added));
			Assert.Equal(history.Select(static version => version.VersionId).Order(StringComparer.Ordinal), results.Select(static result => result.VersionId).Distinct().Order(StringComparer.Ordinal));
		}
	}

	// The database counts code points and holds neither U+0000 nor half of a surrogate pair.
	[Fact]
	public async Task AddAsync_OfAValueThatTheDatabaseCannotHold_ThrowsAnArgumentException()
	{
		// Arrange
		await using ScratchDatabase database = await NewDatabaseAsync();
		PostgreSqlConfigArchiveStore store = new(database.DataSource, new ConfigArchiveOptions());
		ConfigArchiveEntry good = Entry("cmdb-100", SECRET);
		ConfigArchiveEntry[] refused =
		[
			good with { DeviceKey = new string('k', 513) },
			good with { DeviceKey = "cmdb\0100" },
			good with { DeviceKey = "cmdb-\ud800" },
			good with { Name = "edge\0" },
			good with { Text = SECRET + "\0" },
			good with { Actor = "\udfff" },
			good with { Source = (ConfigSource)99 },
		];

		foreach (ConfigArchiveEntry entry in refused)
		{
			// Act
			ArgumentException failure = await Assert.ThrowsAnyAsync<ArgumentException>(() => store.AddAsync(entry, Ct));

			// Assert
			Assert.DoesNotContain("Zq9Mark", failure.ToString(), StringComparison.Ordinal);
		}

		Assert.Empty(await store.ListDevicesAsync(Ct));
	}

	[Fact]
	public async Task AddAsync_OfAKeyOfTheLongestLength_KeepsIt()
	{
		// Arrange
		await using ScratchDatabase database = await NewDatabaseAsync();
		PostgreSqlConfigArchiveStore store = new(database.DataSource, new ConfigArchiveOptions());

		// 512 code points and twice as many UTF-16 code units.
		string key = string.Concat(Enumerable.Repeat("\U0001F600", 512));

		// Act
		_ = await store.AddAsync(Entry(key, SECRET), Ct);

		// Assert
		Assert.Equal([key], await store.ListDevicesAsync(Ct));
	}

	[Theory]
	[InlineData("")]
	[InlineData("abc")]
	[InlineData("-1")]
	[InlineData(" 1")]
	[InlineData("99999999999999999999")]
	public async Task GetAsync_OfAnIdThatIsNotANumber_ThrowsAnArgumentException(string id)
	{
		// Arrange
		await using NpgsqlDataSource unreachable = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=nobody;Timeout=2");
		PostgreSqlConfigArchiveStore store = new(unreachable, new ConfigArchiveOptions());

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<ArgumentException>(() => store.GetAsync(id, Ct));
	}

	// The schema passes the version check and the function of each call is gone, so the call itself fails. Nothing of the call or of the answer reaches the exception.
	[Fact]
	public async Task Store_WhenTheDatabaseRefuses_ThrowsFixedText()
	{
		// Arrange
		await using ScratchDatabase database = await NewDatabaseAsync();
		await SchemaScripts.RunAsync(database.DataSource, """
			DROP FUNCTION nettiller.fn_add_config_version, nettiller.fn_get_latest_config_version, nettiller.fn_get_config_version,
				nettiller.fn_list_config_versions, nettiller.fn_list_config_devices;
			""", Ct);
		PostgreSqlConfigArchiveStore store = new(database.DataSource, new ConfigArchiveOptions());
		Func<Task>[] calls =
		[
			() => store.AddAsync(Entry("cmdb-100", SECRET), Ct),
			() => store.GetLatestAsync("cmdb-100", ConfigSource.Running, Ct),
			() => store.GetAsync("1", Ct),
			() => store.ListAsync("cmdb-100", ConfigSource.Running, 1, Ct),
			() => store.ListDevicesAsync(Ct),
		];

		foreach (Func<Task> call in calls)
		{
			// Act
			InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(call);

			// Assert
			Assert.Null(failure.InnerException);
			Assert.Equal("The PostgreSQL configuration archive could not complete the call.", failure.Message);
		}
	}

	private static ConfigArchiveEntry Entry(string key, string text, char hash = 'a') => new()
	{
		DeviceKey = key,
		Name = "edge-1",
		Source = ConfigSource.Running,
		DeviceType = "cisco_ios",
		Text = text,
		Sha256 = new string(hash, 64),
		CapturedAt = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.FromHours(1)),
	};

	private static async Task<string> DatabaseNameAsync(ScratchDatabase database)
	{
		await using NpgsqlCommand command = database.DataSource.CreateCommand("SELECT current_database()");
		return (string)(await command.ExecuteScalarAsync(Ct))!;
	}

	private async Task<ScratchDatabase> NewDatabaseAsync()
	{
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Ct);
		await SchemaScripts.InstallAsync(database.DataSource, Ct);
		return database;
	}
}

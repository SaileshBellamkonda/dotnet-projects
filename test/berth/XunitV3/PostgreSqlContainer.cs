// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

// # --8<-- [start:ConfigurePostgreSqlContainer]
namespace GoldBull.Berth.Xunit.Example3;

public sealed partial class PostgreSqlContainerTest(ITestOutputHelper testOutputHelper)
	: DbContainerTest<PostgreSqlBuilder, PostgreSqlContainer>(testOutputHelper)
{
	protected override PostgreSqlBuilder Configure() => new PostgreSqlBuilder("postgres:15.1@sha256:02547253a07e6edd0c070caba1d2a019b7dc7df98b948dc9a909e1808eb77024")
			.WithResourceMapping(FilePath.Of("Chinook_PostgreSql_AutoIncrementPKs.sql"), DirectoryPath.Of("/docker-entrypoint-initdb.d/"));
}
// # --8<-- [end:ConfigurePostgreSqlContainer]

public sealed partial class PostgreSqlContainerTest
{
	// # --8<-- [start:ConfigureDbProviderFactory]
	public override DbProviderFactory DbProviderFactory
		=> NpgsqlFactory.Instance;
	// # --8<-- [end:ConfigureDbProviderFactory]
}

public sealed partial class PostgreSqlContainerTest
{
	public override string ConnectionString
	{
		get
		{
			NpgsqlConnectionStringBuilder connectionStringBuilder = new(base.ConnectionString)
			{
				Database = "chinook_auto_increment"
			};
			return connectionStringBuilder.ConnectionString;
		}
	}
}

public sealed partial class PostgreSqlContainerTest
{
	// # --8<-- [start:RunTests]
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task Test1()
	{
		const string sql = "SELECT title FROM album ORDER BY album_id";
		DbConnection connection = await OpenConnectionAsync(TestContext.Current.CancellationToken);
		await using (connection.ConfigureAwait(true))
		{
			string title = await connection.QueryFirstAsync<string>(sql);
			Assert.Equal("For Those About To Rock We Salute You", title);
		}
	}
	// # --8<-- [end:RunTests]
}

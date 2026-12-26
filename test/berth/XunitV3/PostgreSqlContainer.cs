// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Xunit.Example3;

// # --8<-- [start:ConfigurePostgreSqlContainer]
public sealed partial class PostgreSqlContainerTest(ITestOutputHelper testOutputHelper)
	: DbContainerTest<PostgreSqlBuilder, PostgreSqlContainer>(testOutputHelper)
{
	protected override PostgreSqlBuilder Configure()
	{
#pragma warning disable CS0618 // The copied test uses the obsolete member.
		return new PostgreSqlBuilder("postgres:15.1")
#pragma warning restore CS0618
			.WithResourceMapping("Chinook_PostgreSql_AutoIncrementPKs.sql", "/docker-entrypoint-initdb.d/");
	}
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
			var connectionStringBuilder = new NpgsqlConnectionStringBuilder(base.ConnectionString);
			connectionStringBuilder.Database = "chinook_auto_increment";
			return connectionStringBuilder.ConnectionString;
		}
	}
}

public sealed partial class PostgreSqlContainerTest
{
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void ImageShouldMatchDefaultModuleImage()
	{
#pragma warning disable CS0618 // The copied test uses the obsolete member.
		Assert.Equal(PostgreSqlBuilder.PostgreSqlImage, Container.Image.FullName);
#pragma warning restore CS0618
	}

	// # --8<-- [start:RunTests]
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task Test1()
	{
		const string sql = "SELECT title FROM album ORDER BY album_id";
		using var connection = await OpenConnectionAsync(TestContext.Current.CancellationToken);
		var title = await connection.QueryFirstAsync<string>(sql);
		Assert.Equal("For Those About To Rock We Salute You", title);
	}
	// # --8<-- [end:RunTests]
}

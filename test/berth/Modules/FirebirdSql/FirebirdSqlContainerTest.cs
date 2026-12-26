// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.FirebirdSql;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public abstract class FirebirdSqlContainerTest(FirebirdSqlContainerTest.FirebirdSqlDefaultFixture fixture)
{
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void ConnectionStateReturnsOpen()
	{
		// Given
		using DbConnection connection = fixture.CreateConnection();

		// When
		connection.Open();

		// Then
		Assert.Equal(ConnectionState.Open, connection.State);
		Assert.Equal(fixture.Container.GetConnectionString(), fixture.Container.GetConnectionString(ConnectionMode.Host));
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ExecScriptReturnsSuccessful()
	{
		// Given
		const string scriptContent = "SELECT 1 FROM RDB$DATABASE;";

		// When
		var execResult = await fixture.Container.ExecScriptAsync(scriptContent, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(0L.Equals(execResult.ExitCode), execResult.Stderr);
		Assert.Empty(execResult.Stderr);
	}

	public class FirebirdSqlDefaultFixture(IMessageSink messageSink)
		: DbContainerFixture<FirebirdSqlBuilder, FirebirdSqlContainer>(messageSink)
	{
		protected override FirebirdSqlBuilder Configure()
			=> new FirebirdSqlBuilder(TestSession.GetImageFromDockerfile());

		public override DbProviderFactory DbProviderFactory
			=> FirebirdClientFactory.Instance;
	}

	[UsedImplicitly]
	public class FirebirdSqlWaitForDatabaseFixture(IMessageSink messageSink)
		: FirebirdSqlDefaultFixture(messageSink)
	{
		protected override FirebirdSqlBuilder Configure()
			=> base.Configure().WithWaitStrategy(Wait.ForUnixContainer().UntilDatabaseIsAvailable(DbProviderFactory));
	}

	[UsedImplicitly]
	public class FirebirdSql25ScFixture(IMessageSink messageSink)
		: FirebirdSqlDefaultFixture(messageSink)
	{
		protected override FirebirdSqlBuilder Configure()
			=> new FirebirdSqlBuilder(TestSession.GetImageFromDockerfile(stage: "v2_5-sc"));
	}

	[UsedImplicitly]
	public class FirebirdSql25SsFixture(IMessageSink messageSink)
		: FirebirdSqlDefaultFixture(messageSink)
	{
		protected override FirebirdSqlBuilder Configure()
			=> new FirebirdSqlBuilder(TestSession.GetImageFromDockerfile(stage: "v2_5-ss"));
	}

	[UsedImplicitly]
	public class FirebirdSql3010Fixture(IMessageSink messageSink)
		: FirebirdSqlDefaultFixture(messageSink)
	{
		protected override FirebirdSqlBuilder Configure()
			=> new FirebirdSqlBuilder(TestSession.GetImageFromDockerfile(stage: "v3_0_10"));
	}

	[UsedImplicitly]
	public class FirebirdSqlSysdbaFixture(IMessageSink messageSink)
		: FirebirdSqlDefaultFixture(messageSink)
	{
		protected override FirebirdSqlBuilder Configure()
			=> base.Configure().WithUsername("sysdba").WithPassword("some-password");
	}

	[UsedImplicitly]
	public sealed class FirebirdSqlDefaultConfiguration(FirebirdSqlDefaultFixture fixture)
		: FirebirdSqlContainerTest(fixture), IClassFixture<FirebirdSqlDefaultFixture>;

	[UsedImplicitly]
	public sealed class FirebirdSqlWaitForDatabaseConfiguration(FirebirdSqlWaitForDatabaseFixture fixture)
		: FirebirdSqlContainerTest(fixture), IClassFixture<FirebirdSqlWaitForDatabaseFixture>;

	[UsedImplicitly]
	public sealed class FirebirdSql25ScConfiguration(FirebirdSql25ScFixture fixture)
		: FirebirdSqlContainerTest(fixture), IClassFixture<FirebirdSql25ScFixture>;

	[UsedImplicitly]
	public sealed class FirebirdSql25SsConfiguration(FirebirdSql25SsFixture fixture)
		: FirebirdSqlContainerTest(fixture), IClassFixture<FirebirdSql25SsFixture>;

	[UsedImplicitly]
	public sealed class FirebirdSql3010Configuration(FirebirdSql3010Fixture fixture)
		: FirebirdSqlContainerTest(fixture), IClassFixture<FirebirdSql3010Fixture>;

	[UsedImplicitly]
	public sealed class FirebirdSqlSysdbaConfiguration(FirebirdSqlSysdbaFixture fixture)
		: FirebirdSqlContainerTest(fixture), IClassFixture<FirebirdSqlSysdbaFixture>;
}

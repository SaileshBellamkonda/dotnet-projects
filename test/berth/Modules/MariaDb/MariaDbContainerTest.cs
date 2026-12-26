// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.MariaDb;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public abstract class MariaDbContainerTest(MariaDbContainerTest.MariaDbDefaultFixture fixture)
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
		const string scriptContent = "SELECT 1;";

		// When
		var execResult = await fixture.Container.ExecScriptAsync(scriptContent, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(0L.Equals(execResult.ExitCode), execResult.Stderr);
		Assert.Empty(execResult.Stderr);
	}

	public class MariaDbDefaultFixture(IMessageSink messageSink)
		: DbContainerFixture<MariaDbBuilder, MariaDbContainer>(messageSink)
	{
		protected override MariaDbBuilder Configure()
			=> new MariaDbBuilder(TestSession.GetImageFromDockerfile());

		public override DbProviderFactory DbProviderFactory
			=> MySqlConnectorFactory.Instance;
	}

	[UsedImplicitly]
	public class MariaDbWaitForDatabaseFixture(IMessageSink messageSink)
		: MariaDbDefaultFixture(messageSink)
	{
		protected override MariaDbBuilder Configure()
			=> base.Configure().WithWaitStrategy(Wait.ForUnixContainer().UntilDatabaseIsAvailable(DbProviderFactory));
	}

	[UsedImplicitly]
	public sealed class MariaDbDefaultConfiguration(MariaDbDefaultFixture fixture)
		: MariaDbContainerTest(fixture), IClassFixture<MariaDbDefaultFixture>;

	[UsedImplicitly]
	public sealed class MariaDbWaitForDatabaseConfiguration(MariaDbWaitForDatabaseFixture fixture)
		: MariaDbContainerTest(fixture), IClassFixture<MariaDbWaitForDatabaseFixture>;
}

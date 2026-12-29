// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.ClickHouse;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public abstract partial class ClickHouseContainerTest(ClickHouseContainerTest.ClickHouseDefaultFixture fixture)
{
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void ConnectionStateReturnsOpen()
	{
		// Given
		using DbConnection connection = fixture.CreateConnection();

		// When
		connection.Open();

		// The driver opens a connection without calling the server, so only a query proves the connection string.
		using DbCommand command = connection.CreateCommand();
		command.CommandText = "SELECT 1";
		object? actual = command.ExecuteScalar();

		// Then
		Assert.Equal(ConnectionState.Open, connection.State);
		Assert.Equal(1, Convert.ToInt32(actual, CultureInfo.InvariantCulture));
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

	public class ClickHouseDefaultFixture(IMessageSink messageSink)
		: DbContainerFixture<ClickHouseBuilder, ClickHouseContainer>(messageSink)
	{
		protected override ClickHouseBuilder Configure()
			=> new ClickHouseBuilder(TestSession.GetImageFromDockerfile());

		public override DbProviderFactory DbProviderFactory
			=> ClickHouseConnectionFactory.Instance;
	}

	[UsedImplicitly]
	public sealed class ClickHouseDefaultConfiguration(ClickHouseDefaultFixture fixture)
		: ClickHouseContainerTest(fixture), IClassFixture<ClickHouseDefaultFixture>;
}

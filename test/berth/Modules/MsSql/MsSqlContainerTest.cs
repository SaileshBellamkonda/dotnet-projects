// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.MsSql;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public abstract class MsSqlContainerTest(MsSqlContainerTest.MsSqlDefaultFixture fixture)
{
	// # --8<-- [start:UseMsSqlContainer]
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
		ExecResult execResult = await fixture.Container.ExecScriptAsync(scriptContent, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(0L.Equals(execResult.ExitCode), execResult.Stderr);
		Assert.Empty(execResult.Stderr);
	}
	// # --8<-- [end:UseMsSqlContainer]

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task CreatesTableInConfiguredDatabase()
	{
		// Given
		const string scriptContent = "CREATE TABLE dbo.Employee (EmployeeID INT PRIMARY KEY CLUSTERED);";

		DbCommand command = fixture.CreateCommand("SELECT DB_NAME() FROM sys.Tables WHERE Name = 'Employee' AND SCHEMA_ID = SCHEMA_ID('dbo');");
		await using (command.ConfigureAwait(true))
		{
			// When
			ExecResult execResult = await fixture.Container.ExecScriptAsync(scriptContent, TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			object? database = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			// Then
			Assert.True(0L.Equals(execResult.ExitCode), execResult.Stderr);
			Assert.Equal(fixture.Database, database);
		}
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ExecScriptWithEncodingReturnsSuccessful()
	{
		// Given
		const string expectedValue = "Grüße";

		// Unless sqlcmd gets the code page of the script content, it reads the
		// script as UTF-8 and corrupts the Latin-1 encoded characters.
		const string scriptContent = "CREATE TABLE dbo.EncodingTest (Value NVARCHAR(16)); INSERT INTO dbo.EncodingTest VALUES (N'" + expectedValue + "');";

		DbCommand command = fixture.CreateCommand("SELECT Value FROM dbo.EncodingTest;");
		await using (command.ConfigureAwait(true))
		{
			// When
			ExecResult execResult = await fixture.Container.ExecScriptAsync(scriptContent, Encoding.Latin1, TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			object? actualValue = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			// Then
			Assert.True(0L.Equals(execResult.ExitCode), execResult.Stderr);
			Assert.Equal(expectedValue, actualValue);
		}
	}

	public class MsSqlDefaultFixture(IMessageSink messageSink)
		: DbContainerFixture<MsSqlBuilder, MsSqlContainer>(messageSink)
	{
		protected override MsSqlBuilder Configure()
			=> new(TestSession.GetImageFromDockerfile());

		public override DbProviderFactory DbProviderFactory
			=> SqlClientFactory.Instance;

		public virtual string Database
			=> MsSqlBuilder.DEFAULT_DATABASE;
	}

	[UsedImplicitly]
	public class MsSqlWaitForDatabaseFixture(IMessageSink messageSink)
		: MsSqlDefaultFixture(messageSink)
	{
		protected override MsSqlBuilder Configure()
			=> base.Configure().WithWaitStrategy(Wait.ForUnixContainer().UntilDatabaseIsAvailable(DbProviderFactory));
	}

	[UsedImplicitly]
	public class MsSqlCustomDatabaseFixture(IMessageSink messageSink)
		: MsSqlDefaultFixture(messageSink)
	{
		protected override MsSqlBuilder Configure()
			=> base.Configure().WithDatabase(Database);

		public override string Database
			=> "MyDatabase";
	}

	[UsedImplicitly]
	public class MsSqlWaitForCustomDatabaseFixture(IMessageSink messageSink)
		: MsSqlDefaultFixture(messageSink)
	{
		protected override MsSqlBuilder Configure()
			=> base.Configure().WithDatabase(Database).WithWaitStrategy(Wait.ForUnixContainer().UntilDatabaseIsAvailable(DbProviderFactory));

		public override string Database
			=> "MyDatabase";
	}

	[UsedImplicitly]
	public sealed class MsSqlDefaultConfiguration(MsSqlDefaultFixture fixture)
		: MsSqlContainerTest(fixture), IClassFixture<MsSqlDefaultFixture>;

	[UsedImplicitly]
	public sealed class MsSqlWaitForDatabaseConfiguration(MsSqlWaitForDatabaseFixture fixture)
		: MsSqlContainerTest(fixture), IClassFixture<MsSqlWaitForDatabaseFixture>;

	[UsedImplicitly]
	public sealed class MsSqlCustomDatabaseConfiguration(MsSqlCustomDatabaseFixture fixture)
		: MsSqlContainerTest(fixture), IClassFixture<MsSqlCustomDatabaseFixture>;

	[UsedImplicitly]
	public sealed class MsSqlWaitForCustomDatabaseConfiguration(MsSqlWaitForCustomDatabaseFixture fixture)
		: MsSqlContainerTest(fixture), IClassFixture<MsSqlWaitForCustomDatabaseFixture>;
}

// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Cassandra;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public abstract class CassandraContainerTest(CassandraContainerTest.CassandraDefaultFixture fixture)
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
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void ExecuteCqlStatementReturnsExpectedResult()
	{
		// Given
		const string selectFromSystemLocalStatement = "SELECT * FROM system.local WHERE key = ?;";

		using Cluster cluster = Cluster.Builder().WithConnectionString(fixture.Container.GetConnectionString()).Build();

		// When
		using ISession session = cluster.Connect();

		PreparedStatement preparedStatement = session.Prepare(selectFromSystemLocalStatement);
		BoundStatement boundStatement = preparedStatement.Bind("local");
		using RowSet rowSet = session.Execute(boundStatement);
		ImmutableList<Row> rows = rowSet.GetRows().ToImmutableList();

		// Then
		Assert.True(rowSet.IsFullyFetched);
		Assert.Single(rows);
		Assert.Equal("COMPLETED", rows[0]["bootstrapped"]);
		Assert.Equal(fixture.Container.GetConnectionString(), fixture.Container.GetConnectionString(ConnectionMode.Host));
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ExecScriptAsyncReturnsSuccess()
	{
		// Given
		const string selectFromSystemLocalStatement = "SELECT * FROM system.local;";

		// When
		var execResult = await fixture.Container.ExecScriptAsync(selectFromSystemLocalStatement, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(0L.Equals(execResult.ExitCode), execResult.Stderr);
		Assert.Empty(execResult.Stderr);
	}

	public class CassandraDefaultFixture(IMessageSink messageSink)
		: DbContainerFixture<CassandraBuilder, CassandraContainer>(messageSink)
	{
		protected override CassandraBuilder Configure()
			=> new CassandraBuilder(TestSession.GetImageFromDockerfile());

		public override DbProviderFactory DbProviderFactory
			=> CqlProviderFactory.Instance;
	}

	[UsedImplicitly]
	public class CassandraWaitForDatabaseFixture(IMessageSink messageSink)
		: CassandraDefaultFixture(messageSink)
	{
		protected override CassandraBuilder Configure()
			=> base.Configure().WithWaitStrategy(Wait.ForUnixContainer().UntilDatabaseIsAvailable(DbProviderFactory));
	}

	[UsedImplicitly]
	public sealed class CassandraDefaultConfiguration(CassandraDefaultFixture fixture)
		: CassandraContainerTest(fixture), IClassFixture<CassandraDefaultFixture>;

	[UsedImplicitly]
	public sealed class CassandraWaitForDatabaseConfiguration(CassandraWaitForDatabaseFixture fixture)
		: CassandraContainerTest(fixture), IClassFixture<CassandraWaitForDatabaseFixture>;
}

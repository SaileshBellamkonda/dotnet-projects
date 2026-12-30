// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Neo4j;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit runs public test classes only.")]
public abstract class Neo4jContainerTest : IAsyncLifetime
{
	private readonly Neo4jContainer _neo4jContainer;

	private Neo4jContainerTest(Neo4jContainer neo4jContainer)
	{
		_neo4jContainer = neo4jContainer;
	}

	public abstract string Edition { get; }

	public async ValueTask InitializeAsync() => await _neo4jContainer.StartAsync()
			.ConfigureAwait(false);

	public async ValueTask DisposeAsync()
	{
		await DisposeAsyncCore()
			.ConfigureAwait(false);

		GC.SuppressFinalize(this);
	}

	private async Task AssertSessionReturnsDatabaseAsync()
	{
		// Given
		const string neo4jDatabase = "neo4j";

		IDriver driver = GraphDatabase.Driver(new Uri(_neo4jContainer.GetConnectionString()));
		await using (driver.ConfigureAwait(true))
		{
			// When
			IAsyncSession session = driver.AsyncSession(sessionConfigBuilder => sessionConfigBuilder.WithDatabase(neo4jDatabase));
			await using (session.ConfigureAwait(true))
			{
				IResultCursor result = await session.RunAsync("CALL dbms.components() YIELD edition RETURN edition")
					.ConfigureAwait(true);

				IRecord record = await result.SingleAsync(TestContext.Current.CancellationToken)
					.ConfigureAwait(true);

				string edition = record["edition"].As<string>();

				// Then
				Assert.Equal(neo4jDatabase, session.SessionConfig.Database);
				Assert.Equal(Edition, edition);
				Assert.Equal(_neo4jContainer.GetConnectionString(), _neo4jContainer.GetConnectionString(ConnectionMode.Host));
			}
		}
	}

	protected virtual ValueTask DisposeAsyncCore() => _neo4jContainer.DisposeAsync();

	[UsedImplicitly]
	public sealed class Neo4jDefaultConfiguration : Neo4jContainerTest
	{
		public Neo4jDefaultConfiguration()
			: base(new Neo4jBuilder(TestSession.GetImageFromDockerfile()).Build())
		{
		}

		public override string Edition => "community";

		[Fact]
		[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
		public Task SessionReturnsDatabase() => AssertSessionReturnsDatabaseAsync();
	}

	// Explicit, so that nothing starts the Enterprise image unasked: it runs only with the license agreement accepted.
	[UsedImplicitly]
	public sealed class Neo4jEnterpriseEditionConfiguration : Neo4jContainerTest
	{
		public Neo4jEnterpriseEditionConfiguration()
			: base(new Neo4jBuilder(TestSession.GetImageFromDockerfile()).WithEnterpriseEdition(true).Build())
		{
		}

		public override string Edition => "enterprise";

		[Fact(Explicit = true)]
		[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
		public Task SessionReturnsDatabase() => AssertSessionReturnsDatabaseAsync();
	}
}

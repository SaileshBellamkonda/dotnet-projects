// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive.PostgreSQL;

/// <summary>
/// Runs <see cref="ConfigArchiveStoreContractScenarios"/> against <see cref="PostgreSqlConfigArchiveStore"/> on a real database. Each scenario gets a database of
/// its own, because it expects an empty archive.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="NetTillerPostgreSqlCollection"/>.</param>
[Collection(nameof(NetTillerPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes.")]
public sealed class PostgreSqlConfigArchiveStoreContractTests(NetTillerPostgreSqlContainerFixture fixture)
{
	public static TheoryData<string> Scenarios => [.. ConfigArchiveStoreContractScenarios.All.Select(static scenario => scenario.Name)];

	[Theory]
	[MemberData(nameof(Scenarios))]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The harness disposes the database.")]
	public async Task RunAsync_OfThePostgreSqlStore_Passes(string scenario)
	{
		// Arrange
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, TestContext.Current.CancellationToken);
		await using Harness harness = new(database);
		await SchemaScripts.InstallAsync(database.DataSource, TestContext.Current.CancellationToken);

		// Act and Assert
		await ConfigArchiveStoreContractScenarios.Find(scenario).RunAsync(harness, TestContext.Current.CancellationToken);
	}

	private sealed class Harness(ScratchDatabase database) : IConfigArchiveStoreContractHarness
	{
		private const int CAP = 1024;

		public IConfigArchiveStore Store { get; } = new PostgreSqlConfigArchiveStore(database.DataSource, new ConfigArchiveOptions { MaxTextChars = CAP });

		public int MaxTextChars => CAP;

		// A large number, which no version of a new database has.
		public string UnknownVersionId => "999999999999";

		public ValueTask DisposeAsync() => database.DisposeAsync();
	}
}

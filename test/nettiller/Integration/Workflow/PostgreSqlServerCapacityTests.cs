// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// How many connections the PostgreSQL container of the assembly accepts.
/// </summary>
/// <remarks>
/// Every host a test builds opens its own connections to the shared server, and the Port/Down matrices run many hosts at once. The
/// default of PostgreSQL (100) is below what they open together, so a test failed with "too many clients already" depending on
/// which tests ran in parallel.
/// </remarks>
/// <param name="postgres">The PostgreSQL fixture of the assembly, injected by xUnit.</param>
[Collection(nameof(NetTillerWorkflowPostgreSqlCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class PostgreSqlServerCapacityTests(NetTillerPostgreSqlFixture postgres)
{
	/// <summary>The fewest connections the parallel hosts of the tests need together, with room to spare.</summary>
	private const int MINIMUM_CONNECTIONS = 500;

	/// <summary>
	/// Verifies that the server of the tests accepts at least as many connections as the hosts of the parallel tests open together.
	/// </summary>
	[Fact]
	public async Task TheServer_AcceptsEnoughConnectionsForTheHostsOfTheParallelTests()
	{
		// Arrange
		NpgsqlDataSource dataSource = await postgres.RequireDataSourceAsync();

		// Act
		await using NpgsqlCommand command = dataSource.CreateCommand("SHOW max_connections");
		object? answer = await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);

		// Assert
		Assert.True(int.Parse((string)answer!, CultureInfo.InvariantCulture) >= MINIMUM_CONNECTIONS, $"max_connections is {answer}.");
	}
}

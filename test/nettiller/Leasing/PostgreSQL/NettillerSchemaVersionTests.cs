// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Leasing.PostgreSQL;

/// <summary>The version history of the <c>nettiller</c> schema.</summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="NetTillerPostgreSqlCollection"/>.</param>
[Collection(nameof(NetTillerPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class NettillerSchemaVersionTests(NetTillerPostgreSqlContainerFixture fixture) : DependentSchemaVersionContractTests(() => fixture.ConnectionString)
{
	/// <inheritdoc/>
	protected override string Schema => "nettiller";
}

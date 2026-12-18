// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Leasing.PostgreSQL;

/// <summary>The lease store contract, run against <see cref="PostgreSqlLeaseStore"/> on a real database.</summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="NetTillerPostgreSqlCollection"/>.</param>
[Collection(nameof(NetTillerPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class PostgreSqlLeaseStoreContractTests(NetTillerPostgreSqlContainerFixture fixture) : LeaseStoreContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ILeaseStoreContractHarness> CreateHarnessAsync() =>
		ValueTask.FromResult<ILeaseStoreContractHarness>(new LeaseStoreContractHarness(fixture.DataSource));
}

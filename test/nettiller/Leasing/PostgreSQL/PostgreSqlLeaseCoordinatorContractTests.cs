// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Leasing.PostgreSQL;

/// <summary>The lease coordinator contract, run against the store-backed coordinator over <see cref="PostgreSqlLeaseStore"/> on a real database.</summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="NetTillerPostgreSqlCollection"/>.</param>
[Collection(nameof(NetTillerPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class PostgreSqlLeaseCoordinatorContractTests(NetTillerPostgreSqlContainerFixture fixture) : LeaseCoordinatorContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ILeaseCoordinatorContractHarness> CreateHarnessAsync() =>
		ValueTask.FromResult<ILeaseCoordinatorContractHarness>(new Harness(fixture.DataSource));

	private sealed class Harness : ILeaseCoordinatorContractHarness
	{
		private readonly ServiceProvider _provider;

		public Harness(NpgsqlDataSource dataSource)
		{
			ServiceCollection services = new();
			_ = services.AddSingleton(TimeProvider.System);
			_ = services.AddSingleton<IDeviceLeaseStore>(new PostgreSqlLeaseStore(dataSource));
			_ = services.AddStoreBackedCoordinator();
			_provider = services.BuildServiceProvider();
			Coordinator = _provider.GetRequiredService<IDeviceLeaseCoordinator>();
		}

		// Every capability is on by default: the leases are shared, expire in real time and can be lost.
		public LeaseCoordinatorContractCapabilities Capabilities { get; } = new();

		public IDeviceLeaseCoordinator Coordinator { get; }

		public TimeProvider TimeProvider => TimeProvider.System;

		public ValueTask DisposeAsync() => _provider.DisposeAsync();
	}
}

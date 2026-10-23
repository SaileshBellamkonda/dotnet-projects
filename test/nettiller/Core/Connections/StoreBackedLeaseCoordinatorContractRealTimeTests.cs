// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The lease coordinator contract, run against <see cref="StoreBackedDeviceLeaseCoordinator"/> over <see cref="SimpleLeaseStore"/> on the real clock: the scenarios wait in real time for the limits of a wait, which checks
/// the real-time half of the scenarios and the poll of the coordinator, which the fake clock reaches only when the scenarios advance it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class StoreBackedLeaseCoordinatorContractRealTimeTests : LeaseCoordinatorContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ILeaseCoordinatorContractHarness> CreateHarnessAsync() =>
		ValueTask.FromResult<ILeaseCoordinatorContractHarness>(LeaseCoordinatorContractHarness.StoreBacked(realTime: true));
}

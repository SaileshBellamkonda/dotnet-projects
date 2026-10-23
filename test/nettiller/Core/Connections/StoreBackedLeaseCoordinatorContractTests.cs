// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// The lease coordinator contract, run against <see cref="StoreBackedDeviceLeaseCoordinator"/> over <see cref="SimpleLeaseStore"/> on a fake clock that the scenarios advance. Unlike the in-process coordinator, it
/// honours the time-to-live and the failure policy and can lose a lease, so the three scenarios about a coordinator that does none of these are reported as not applicable. The coordinator is internal, which is why the run
/// lives here and not in the test kit.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class StoreBackedLeaseCoordinatorContractTests : LeaseCoordinatorContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ILeaseCoordinatorContractHarness> CreateHarnessAsync() =>
		ValueTask.FromResult<ILeaseCoordinatorContractHarness>(LeaseCoordinatorContractHarness.StoreBacked(realTime: false));
}

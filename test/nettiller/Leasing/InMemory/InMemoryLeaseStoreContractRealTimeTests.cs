// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Leasing.InMemory;

/// <summary>
/// The lease store contract, run against <see cref="InMemoryLeaseStore"/> on the real clock: the scenarios let real time pass for the time-to-live of a grant, as they do for a store that is shared through another system. It
/// checks the real-time half of the scenarios, which the fake clock never reaches.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class InMemoryLeaseStoreContractRealTimeTests : LeaseStoreContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ILeaseStoreContractHarness> CreateHarnessAsync() =>
		ValueTask.FromResult<ILeaseStoreContractHarness>(LeaseStoreContractHarness.InMemory(realTime: true));
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The connection guard contract, run against <see cref="LoopbackConnectionGuard"/>, the guard of the sample: the check that a guard written outside the NetTiller assemblies passes the same suite as the guards of the core.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class SampleConnectionGuardContractTests : ConnectionGuardContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<IConnectionGuardContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IConnectionGuardContractHarness>(new SampleConnectionGuardContractHarness());
}

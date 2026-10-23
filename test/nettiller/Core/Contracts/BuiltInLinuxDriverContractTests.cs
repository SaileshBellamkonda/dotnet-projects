// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// The driver contract of the Linux platform, run through the abstract class that a test project of a plug-in derives from: one test for each scenario, named like it. It proves that the xunit entry point of the
/// suite works for a driver the way <see cref="BuiltInDriverContractTests"/> does for all of them by name.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class BuiltInLinuxDriverContractTests : DriverContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<IDriverContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IDriverContractHarness>(BuiltInDriverHarness.For(AllDrivers.Registry, "linux"));
}

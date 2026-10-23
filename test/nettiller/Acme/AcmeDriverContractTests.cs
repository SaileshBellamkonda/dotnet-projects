// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// The driver contract of NetTiller.TestKit, run on the Acme driver the way a driver package outside NetTiller runs it: derive from the adapter, supply the harness, and every scenario of the contract is a test of the same name.
/// </summary>
/// <remarks>The Acme driver is built from the public surface only, so a pass here shows that a third-party driver satisfies the same suite as the built-in drivers.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AcmeDriverContractTests : DriverContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter disposes the harness after each scenario.")]
	protected override ValueTask<IDriverContractHarness> CreateHarnessAsync() => ValueTask.FromResult<IDriverContractHarness>(new AcmeDriverHarness());
}

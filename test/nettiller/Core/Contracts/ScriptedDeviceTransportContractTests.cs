// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// The transport contract, run against the scripted double of the session tests. Scenarios the double cannot exercise (a pending wait, a byte-level decoder, a buffer limit, an abort) are
/// reported as skipped with the reason its harness states.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class ScriptedDeviceTransportContractTests : TransportContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ITransportContractHarness> CreateHarnessAsync() => ValueTask.FromResult<ITransportContractHarness>(new ScriptedTransportContractHarness());
}

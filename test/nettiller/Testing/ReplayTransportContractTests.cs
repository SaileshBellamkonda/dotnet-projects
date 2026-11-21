// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The transport contract, run against the replay transport. The scenarios that the transport cannot exercise (a wait that is pending in real time, a byte-level decoder, an abort, a stalled peer, concurrent use) are skipped, each with the reason that its scenario states when the capabilities
/// that the harness declares do not allow it, as they are for the scripted double.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class ReplayTransportContractTests : TransportContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ITransportContractHarness> CreateHarnessAsync() => ValueTask.FromResult<ITransportContractHarness>(new ReplayTransportContractHarness());
}

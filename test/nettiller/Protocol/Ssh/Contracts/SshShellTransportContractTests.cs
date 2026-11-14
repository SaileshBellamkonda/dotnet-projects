// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

using TransportContractSuite = GoldBull.NetTiller.TestKit.Adapters.TransportContractTests;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The transport contract, run against the SSH shell transport and the in-process server. The scenarios measure time and count threads, so the class runs alone in the process.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class SshShellTransportContractTests : TransportContractSuite
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ITransportContractHarness> CreateHarnessAsync() => ValueTask.FromResult<ITransportContractHarness>(new SshTransportContractHarness());
}

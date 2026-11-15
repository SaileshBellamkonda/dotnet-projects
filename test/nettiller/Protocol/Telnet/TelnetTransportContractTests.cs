// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// Runs the contract tests that measure time one at a time, alone in the process, so that the load of another test (the seeded fuzz tests of the codec) cannot delay a continuation past a
/// bound.
/// </summary>
[CollectionDefinition(NAME, DisableParallelization = true)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit finds a collection definition by reflection over public types.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "The name says what it is: the definition of an xunit collection.")]
public sealed class TelnetExclusiveCollection
{
	/// <summary>The name of the collection.</summary>
	public const string NAME = "TelnetExclusive";
}

/// <summary>
/// The transport contract, run against the Telnet transport and a loopback device.
/// </summary>
[Collection(TelnetExclusiveCollection.NAME)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class TelnetTransportContractTests : TransportContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ITransportContractHarness> CreateHarnessAsync() => ValueTask.FromResult<ITransportContractHarness>(new TelnetTransportContractHarness());
}

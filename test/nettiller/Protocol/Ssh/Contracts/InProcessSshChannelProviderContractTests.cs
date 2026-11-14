// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The channel provider contract, run against the SSH package and the in-process server. The scenarios measure time and count slots, so the class runs alone in the process.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class InProcessSshChannelProviderContractTests : SshChannelProviderContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<ISshChannelProviderContractHarness> CreateHarnessAsync() => ValueTask.FromResult<ISshChannelProviderContractHarness>(new SshChannelProviderContractHarness());
}

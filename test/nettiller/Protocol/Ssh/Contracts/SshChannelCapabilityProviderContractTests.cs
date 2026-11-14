// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The capability provider contract, run against the provider that <c>UseSshProtocol()</c> registers for the SSH channel provider. The scenarios measure time, so the class runs alone in the process.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class SshChannelCapabilityProviderContractTests : DeviceCapabilityProviderContractTests<ISshChannelProvider>
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<IDeviceCapabilityProviderContractHarness<ISshChannelProvider>> CreateHarnessAsync() =>
		ValueTask.FromResult<IDeviceCapabilityProviderContractHarness<ISshChannelProvider>>(new SshCapabilityProviderContractHarness());
}

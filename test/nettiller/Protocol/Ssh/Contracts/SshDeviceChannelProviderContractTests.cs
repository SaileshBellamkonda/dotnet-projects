// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Contracts;
using GoldBull.NetTiller.TestKit.Adapters;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; the SSH package implements it.

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>Runs the contract of the neutral channel provider against the one the SSH package provides, over a real connection to the in-process server.</summary>
[Collection(SshExclusiveCollection.NAME)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class SshDeviceChannelProviderContractTests : DeviceChannelProviderContractTests
{
	/// <inheritdoc/>
	protected override async ValueTask<IDeviceChannelProviderContractHarness> CreateHarnessAsync() => await SshDeviceChannelHarness.OpenAsync(TestContext.Current.CancellationToken);
}

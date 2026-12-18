// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Capabilities;
using GoldBull.NetTiller.Core.Endpoints;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; the SSH package implements it.

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>Offers the protocol-neutral channels of the SSH connection behind a lease: the same connection, channel budget and close order as <see cref="ISshChannelProvider"/>.</summary>
/// <remarks>Stateless and shared: the lease keeps the provider it gets. It offers nothing for a lease whose transport is not an SSH connection of this package.</remarks>
internal sealed class SshDeviceChannelCapabilityProvider : IDeviceCapabilityProvider<IDeviceChannelProvider>
{
	/// <inheritdoc/>
	public ValueTask<IDeviceChannelProvider?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		IDeviceChannelProvider? provider = context.DeviceTransport is ISshConnectionTransport transport
			? new SshDeviceChannelProvider(transport.Channels, () => transport.Connection.IsConnected)
			: null;
		return new ValueTask<IDeviceChannelProvider?>(provider);
	}
}

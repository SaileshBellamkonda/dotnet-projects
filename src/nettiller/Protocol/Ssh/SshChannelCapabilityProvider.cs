// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Capabilities;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Offers the <see cref="ISshChannelProvider"/> of a lease whose device transport is an SSH transport of this package (with a shell or without).
/// </summary>
/// <remarks>
/// The provider is stateless and shared by all leases; the channel provider it returns belongs to the connection of the lease. It answers <see langword="null"/> for a lease that is not on
/// an SSH shell transport of this package (a Telnet device, a transport of another package), so a consumer that needs channels gets a clear "not available" instead of a failure.
/// </remarks>
internal sealed class SshChannelCapabilityProvider : IDeviceCapabilityProvider<ISshChannelProvider>
{
	/// <inheritdoc/>
	public ValueTask<ISshChannelProvider?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		ISshChannelProvider? provider = context.DeviceTransport is ISshConnectionTransport transport ? transport.Channels : null;
		return new ValueTask<ISshChannelProvider?>(provider);
	}
}

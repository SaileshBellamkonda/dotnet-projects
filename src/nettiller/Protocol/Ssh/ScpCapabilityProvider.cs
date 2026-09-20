// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Capabilities;
using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Offers the <see cref="IFileTransferProvider"/> of a lease whose device transport is an SSH transport of this package (with a shell or without): SCP over an exec channel of its connection.
/// </summary>
/// <remarks>
/// The provider is stateless and shared by all leases. It answers <see langword="null"/> for a lease that is not on an SSH shell transport of this package (a Telnet device, a transport of
/// another package) and for a connection that cannot run a command, so a consumer gets a clear "no file channel" instead of a failure.
/// </remarks>
internal sealed class ScpCapabilityProvider : IDeviceCapabilityProvider<IFileTransferProvider>
{
	/// <inheritdoc/>
	public ValueTask<IFileTransferProvider?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		IFileTransferProvider? provider = null;
		if (context.DeviceTransport is ISshConnectionTransport transport && transport.Channels.Capabilities.SupportsExec)
		{
			provider = new ScpFileTransferProvider(transport.Channels, transport.Connection.TimeProvider);
		}

		return new ValueTask<IFileTransferProvider?>(provider);
	}
}

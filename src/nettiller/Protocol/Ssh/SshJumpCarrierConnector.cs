// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Ssh.Carriers;
using GoldBull.Ssh.Channels;

using ILibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Opens what carries the connection to a device as a <c>direct-tcpip</c> channel of the jump host.
/// </summary>
/// <param name="jumpHost">The authenticated connection to the jump host.</param>
/// <remarks>
/// The carrier closes the connection to the jump host when it is closed itself. The connection to the device closes its carrier however it ends, so the two connections end together.
/// </remarks>
internal sealed class SshJumpCarrierConnector(ISshConnection jumpHost) : ISshCarrierConnector
{
	/// <inheritdoc/>
	public async ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		(string host, int port) = target switch
		{
			DnsEndPoint named => (named.Host, named.Port),
			IPEndPoint numbered => (numbered.Address.ToString(), numbered.Port),
			_ => throw new SshCarrierException("A jump host connects to a host and port only."),
		};

		ILibraryChannel channel = await SshTcpChannel.OpenAsync(jumpHost, host, port, cancellationToken).ConfigureAwait(false);
		return new Carrier(channel, jumpHost, target);
	}

	private sealed class Carrier(ILibraryChannel channel, ISshConnection jumpHost, EndPoint target) : ISshCarrier
	{
		public Stream Stream => channel.Stream;

		public EndPoint? RemoteEndPoint => target;

		public EndPoint? LocalEndPoint => null;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => channel.CompleteWritesAsync(cancellationToken);

		public async ValueTask DisposeAsync()
		{
			try
			{
				await channel.DisposeAsync().ConfigureAwait(false);
			}
			finally
			{
				await jumpHost.DisposeAsync().ConfigureAwait(false);
			}
		}
	}
}

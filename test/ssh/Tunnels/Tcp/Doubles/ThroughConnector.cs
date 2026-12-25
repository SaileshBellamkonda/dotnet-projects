// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Tunnels.Tcp.Doubles;

/// <summary>
/// The connector an application writes to pool connections through a jump host: it opens a <c>direct-tcpip</c> channel
/// on a connection the application keeps.
/// </summary>
internal sealed class ThroughConnector(ISshConnection jump) : ISshCarrierConnector
{
	public async ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		DnsEndPoint place = (DnsEndPoint)target;
		ISshForwardedConnection channel = await jump.OpenTcpConnectionAsync(
			new SshForwardingEndpoint(place.Host, place.Port), new SshForwardingEndpoint("127.0.0.1", 0), cancellationToken);

		return new Carrier(channel);
	}

	private sealed class Carrier(ISshDuplex channel) : ISshCarrier
	{
		public Stream Stream => channel.Stream;

		public EndPoint? RemoteEndPoint => null;

		public EndPoint? LocalEndPoint => null;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => channel.CompleteWritesAsync(cancellationToken);

		public ValueTask DisposeAsync() => channel.DisposeAsync();
	}
}

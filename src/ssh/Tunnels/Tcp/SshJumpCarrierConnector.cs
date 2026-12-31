// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// Opens what carries the next connection of a route as a <c>direct-tcpip</c> channel of a jump host.
/// </summary>
/// <remarks>
/// <para>
/// The carrier owns the connection to the jump host and closes it when it is closed itself. A transport closes its
/// carrier however it ends, so the end of the last connection of a route releases each one before it.
/// </para>
/// <para>
/// Specification: RFC 4254 section 7.2.
/// </para>
/// </remarks>
internal sealed class SshJumpCarrierConnector(ISshConnection jumpHost, int hop) : ISshHopCarrierConnector
{
	public int Hop => hop;

	public async ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		SshForwardingEndpoint place = target switch
		{
			DnsEndPoint named => new SshForwardingEndpoint(named.Host, named.Port),
			IPEndPoint numbered => new SshForwardingEndpoint(numbered.Address.ToString(), numbered.Port),
			_ => throw new SshCarrierException("A jump host connects to a host and port only."),
		};

		// Nothing listens on this side for the channel, so it says that it comes from the jump host itself.
		ISshForwardedConnection channel = await jumpHost
			.OpenTcpConnectionAsync(place, new SshForwardingEndpoint("127.0.0.1", 0), cancellationToken)
			.ConfigureAwait(false);

		return new Carrier(channel, jumpHost, target);
	}

	private sealed class Carrier(ISshForwardedConnection channel, ISshConnection jumpHost, EndPoint target) : ISshCarrier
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

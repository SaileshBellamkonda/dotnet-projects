// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>One end of a forwarding on this side: a TCP connection to a target, or one that a listener took.</summary>
/// <remarks>Specification: RFC 4254 sections 5.3 and 7.2.</remarks>
internal sealed class SshTcpForwardedConnection : ISshForwardedConnection
{
	private readonly Socket _socket;
	private readonly NetworkStream _stream;
	private readonly string _side;
	private bool _disposed;

	/// <summary>Takes over a connected socket.</summary>
	/// <param name="socket">The connected socket, which the connection owns.</param>
	/// <param name="side">Where the socket stands, for the count of open connections.</param>
	/// <param name="originator">Where a connection that was taken came from.</param>
	public SshTcpForwardedConnection(Socket socket, string side, SshForwardingEndpoint? originator = null)
	{
		// What is forwarded can be interactive, where held back small writes are felt.
		socket.NoDelay = true;
		_socket = socket;
		_stream = new NetworkStream(socket, ownsSocket: true);
		_side = side;
		Originator = originator;
		SshTcpForwardingTelemetry.CountOpen(side, 1);
	}

	public Stream Stream => _stream;

	public SshForwardingEndpoint? Originator { get; }

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		_socket.Shutdown(SocketShutdown.Send);

		return ValueTask.CompletedTask;
	}

	public ValueTask DisposeAsync()
	{
		if (!_disposed)
		{
			_disposed = true;
			SshTcpForwardingTelemetry.CountOpen(_side, -1);
		}

		return _stream.DisposeAsync();
	}

	/// <summary>Gets an address as SSH writes it, with an IPv4-mapped IPv6 address as its IPv4 address.</summary>
	public static SshForwardingEndpoint Endpoint(IPEndPoint endpoint) => new(
		(endpoint.Address.IsIPv4MappedToIPv6 ? endpoint.Address.MapToIPv4() : endpoint.Address).ToString(),
		endpoint.Port);
}

/// <summary>A forwarded channel as a connection to whatever the peer connected it to.</summary>
/// <remarks>Specification: RFC 4254 section 7.2.</remarks>
internal sealed class SshTcpChannelConnection(ISshChannel channel) : ISshForwardedConnection
{
	public Stream Stream => channel.Stream;

	public SshForwardingEndpoint? Originator => null;

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => channel.CompleteWritesAsync(cancellationToken);

	public ValueTask DisposeAsync() => channel.DisposeAsync();
}

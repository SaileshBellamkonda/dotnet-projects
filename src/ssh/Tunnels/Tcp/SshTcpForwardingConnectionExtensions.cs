// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// What an application asks a connection to forward over TCP.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 sections 7.1 and 7.2.
/// </para>
/// </remarks>
public static class SshTcpForwardingConnectionExtensions
{
	/// <summary>Opens a <c>direct-tcpip</c> channel to a target that the server connects to.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="target">The host and port for the server to connect to.</param>
	/// <param name="originator">The address and port the connection to be forwarded came from.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the channel as a connection to the target.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="connection"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the target has no address or no port.</exception>
	/// <exception cref="SshChannelOpenException">Thrown when the server refuses the channel.</exception>
	public static ValueTask<ISshForwardedConnection> OpenTcpConnectionAsync(
		this ISshConnection connection,
		SshForwardingEndpoint target,
		SshForwardingEndpoint originator,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(connection);
		ThrowIfNoPlace(target);

		return OpenAsync(connection, new SshForwardingOpen(target, originator), cancellationToken);
	}

	/// <summary>Listens on this side and forwards each connection to a target that the server connects to.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="target">The host and port for the server to connect to.</param>
	/// <param name="binding">
	/// Where to listen; <see langword="null"/> listens on <c>localhost</c> and a free port. An address other than a
	/// loopback one lets other hosts use the forwarding.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the forwarding, which the caller disposes.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="connection"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the target has no address or no port.</exception>
	/// <exception cref="SshDisconnectedException">Thrown when the connection has ended.</exception>
	/// <exception cref="System.Net.Sockets.SocketException">Thrown when <paramref name="binding"/> cannot be listened on.</exception>
	public static ValueTask<SshTcpForwarding> ForwardLocalTcpAsync(
		this ISshConnection connection,
		SshForwardingEndpoint target,
		SshForwardingEndpoint? binding = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(connection);
		ThrowIfNoPlace(target);

		return ListenAsync(connection, target, binding ?? new SshForwardingEndpoint("localhost", 0), cancellationToken);
	}

	/// <summary>Has the server listen and forwards each of its connections to a target on this side.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="binding">Where the server is to listen; port 0 lets it choose one.</param>
	/// <param name="target">The host and port to connect to on this side.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the forwarding, which the caller disposes.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="connection"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the binding has no port, or the target has no address or no port.</exception>
	/// <exception cref="NotSupportedException">Thrown when the connection is not one of a client.</exception>
	/// <exception cref="InvalidOperationException">Thrown when TCP forwarding was not added to the client.</exception>
	/// <exception cref="SshException">Thrown when the server refuses the forwarding.</exception>
	public static ValueTask<SshTcpForwarding> ForwardRemoteTcpAsync(
		this ISshConnection connection,
		SshForwardingEndpoint binding,
		SshForwardingEndpoint target,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(connection);
		ArgumentNullException.ThrowIfNull(binding.Address, nameof(binding));
		ArgumentOutOfRangeException.ThrowIfNegative(binding.Port, nameof(binding));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(binding.Port, IPEndPoint.MaxPort, nameof(binding));
		ThrowIfNoPlace(target);

		return connection is ISshRemoteForwardingConnection remote
			? AskAsync(remote, binding, target, cancellationToken)
			: throw new NotSupportedException("The server can be asked to listen on a connection of a client only.");
	}

	private static async ValueTask<SshTcpForwarding> AskAsync(
		ISshRemoteForwardingConnection connection,
		SshForwardingEndpoint binding,
		SshForwardingEndpoint target,
		CancellationToken cancellationToken)
	{
		ISshRemoteForwarding forwarding = await connection
			.ForwardRemoteAsync(SshTcpForwardingProtocol.PROTOCOL_NAME, binding, target, cancellationToken)
			.ConfigureAwait(false);

		return new SshTcpForwarding(forwarding, target);
	}

	private static void ThrowIfNoPlace(SshForwardingEndpoint target)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(target.Address, nameof(target));
		ArgumentOutOfRangeException.ThrowIfLessThan(target.Port, 1, nameof(target));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(target.Port, IPEndPoint.MaxPort, nameof(target));
	}

	private static async ValueTask<ISshForwardedConnection> OpenAsync(ISshConnection connection, SshForwardingOpen open, CancellationToken cancellationToken)
	{
		SshTcpForwardingProtocol protocol = new();
		SshChannelOptions options = new() { Data = protocol.EncodeChannelOpen(open) };
		ISshChannel channel = await connection.OpenChannelAsync(protocol.DirectChannelType, options, cancellationToken).ConfigureAwait(false);

		return new SshTcpChannelConnection(channel);
	}

	private static async ValueTask<SshTcpForwarding> ListenAsync(
		ISshConnection connection,
		SshForwardingEndpoint target,
		SshForwardingEndpoint binding,
		CancellationToken cancellationToken)
	{
		if (connection.Closed.IsCompleted)
		{
			throw new SshDisconnectedException("The connection has ended.");
		}

		ISshForwardingListener listener = await new SshTcpForwardingListenerFactory().ListenAsync(binding, cancellationToken).ConfigureAwait(false);

		return new SshTcpForwarding(connection, listener, target);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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
	/// <exception cref="SshChannelOpenException">Thrown when the server refuses the channel.</exception>
	public static ValueTask<ISshForwardedConnection> OpenTcpConnectionAsync(
		this ISshConnection connection,
		SshForwardingEndpoint target,
		SshForwardingEndpoint originator,
		CancellationToken cancellationToken = default) => throw new NotImplementedException();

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
	public static ValueTask<SshTcpForwarding> ForwardLocalTcpAsync(
		this ISshConnection connection,
		SshForwardingEndpoint target,
		SshForwardingEndpoint? binding = null,
		CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Has the server listen and forwards each of its connections to a target on this side.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="binding">Where the server is to listen; port 0 lets it choose one.</param>
	/// <param name="target">The host and port to connect to on this side.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the forwarding, which the caller disposes.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="connection"/> is <see langword="null"/>.</exception>
	/// <exception cref="SshException">Thrown when the server refuses the forwarding.</exception>
	public static ValueTask<SshTcpForwarding> ForwardRemoteTcpAsync(
		this ISshConnection connection,
		SshForwardingEndpoint binding,
		SshForwardingEndpoint target,
		CancellationToken cancellationToken = default) => throw new NotImplementedException();
}

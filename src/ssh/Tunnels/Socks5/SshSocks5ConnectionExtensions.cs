// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Tunnels.Socks5;

/// <summary>
/// Dynamic forwarding: a local SOCKS5 endpoint over a connection.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 1928 sections 3 to 6; RFC 4254 section 7.2.
/// </para>
/// </remarks>
public static class SshSocks5ConnectionExtensions
{
	/// <summary>Listens as a SOCKS5 server and opens a <c>direct-tcpip</c> channel for each request.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="options">The settings; <see langword="null"/> keeps the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the endpoint, which the caller disposes.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="connection"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when the binding is not a loopback one and no authenticator is set, when an authenticator has a method
	/// number that is not 2 or from 0x80 to 0xFE or that another has, or when a limit is not positive.
	/// </exception>
	/// <exception cref="System.Net.Sockets.SocketException">Thrown when the binding cannot be listened on.</exception>
	/// <remarks>
	/// <para>
	/// Only CONNECT is served; BIND and UDP ASSOCIATE get reply 7. A domain name is passed to the server unresolved.
	/// The options are read once, when the endpoint starts.
	/// </para>
	/// <para>
	/// The endpoint listens on loopback addresses unless the binding says otherwise. Every program of this machine can
	/// then use it, and so the connection, unless an authenticator is set.
	/// </para>
	/// </remarks>
	public static ValueTask<SshSocks5Forwarding> ForwardDynamicSocks5Async(
		this ISshConnection connection,
		SshSocks5ForwardingOptions? options = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(connection);

		return StartAsync(connection, SshSocks5Settings.Of(options ?? new SshSocks5ForwardingOptions()), cancellationToken);
	}

	private static async ValueTask<SshSocks5Forwarding> StartAsync(
		ISshConnection connection,
		SshSocks5Settings settings,
		CancellationToken cancellationToken)
	{
		ISshForwardingListener listener = await new SshTcpForwardingListenerFactory()
			.ListenAsync(settings.Binding, cancellationToken)
			.ConfigureAwait(false);

		return new SshSocks5Forwarding(connection, listener, settings);
	}
}

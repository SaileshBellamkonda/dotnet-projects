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
	/// <exception cref="ArgumentException">Thrown when the binding is not a loopback one and no authenticator is set.</exception>
	/// <remarks>
	/// <para>
	/// Only CONNECT is served; BIND and UDP ASSOCIATE get reply 7. A domain name is passed to the server unresolved.
	/// </para>
	/// </remarks>
	public static ValueTask<SshSocks5Forwarding> ForwardDynamicSocks5Async(
		this ISshConnection connection,
		SshSocks5ForwardingOptions? options = null,
		CancellationToken cancellationToken = default) => throw new NotImplementedException();
}

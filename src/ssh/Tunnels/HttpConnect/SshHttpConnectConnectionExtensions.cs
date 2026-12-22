// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Tunnels.HttpConnect;

/// <summary>
/// A local HTTP CONNECT endpoint over a connection.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9110 section 9.3.6; RFC 9112 section 3.2.3; RFC 4254 section 7.2.
/// </para>
/// </remarks>
public static class SshHttpConnectConnectionExtensions
{
	/// <summary>Listens as an HTTP proxy and opens a <c>direct-tcpip</c> channel for each CONNECT request.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="options">The settings; <see langword="null"/> keeps the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the endpoint, which the caller disposes.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="connection"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the binding is not a loopback one and no authenticator is set.</exception>
	/// <remarks>
	/// <para>
	/// Other methods than CONNECT are refused.
	/// </para>
	/// </remarks>
	public static ValueTask<SshHttpConnectForwarding> ForwardHttpConnectAsync(
		this ISshConnection connection,
		SshHttpConnectForwardingOptions? options = null,
		CancellationToken cancellationToken = default) => throw new NotImplementedException();
}

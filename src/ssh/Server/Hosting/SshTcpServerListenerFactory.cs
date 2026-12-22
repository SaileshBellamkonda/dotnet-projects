// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// The built-in listener of a server, on TCP.
/// </summary>
/// <remarks>
/// <para>
/// It listens on every address of <see cref="SshServerListenOptions.Addresses"/>, or on every address of the host when
/// there is none, both IPv4 and IPv6 where the host has them. A carrier it hands out has the addresses of its socket.
/// A server uses it unless another listener is selected; it can also be wrapped by one.
/// </para>
/// <para>
/// Specification: RFC 4253 section 4.
/// </para>
/// </remarks>
public sealed class SshTcpServerListenerFactory : ISshServerListenerFactory
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SshTcpServerListenerFactory"/> class.
	/// </summary>
	/// <param name="options">Where to listen. It is read at each <see cref="ListenAsync"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	public SshTcpServerListenerFactory(SshServerListenOptions options) => throw new NotImplementedException();

	/// <inheritdoc/>
	/// <exception cref="ArgumentException">Thrown when an address is not an IP address or the port is out of range.</exception>
	public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
}

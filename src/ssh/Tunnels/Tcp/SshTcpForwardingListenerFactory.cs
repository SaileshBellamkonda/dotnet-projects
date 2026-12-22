// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// Listens on TCP for forwarding.
/// </summary>
/// <remarks>
/// <para>
/// The empty address listens on every address family, <c>0.0.0.0</c> on all IPv4 addresses, <c>::</c> on all IPv6
/// addresses, <c>localhost</c> on the loopback addresses of every family, and <c>127.0.0.1</c> or <c>::1</c> on that one
/// loopback address. Port 0 takes a free port, which the binding of the listener names.
/// </para>
/// <para>
/// Specification: RFC 4254 section 7.1.
/// </para>
/// </remarks>
public sealed class SshTcpForwardingListenerFactory : ISshForwardingListenerFactory
{
	/// <inheritdoc/>
	public string ProtocolName => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}

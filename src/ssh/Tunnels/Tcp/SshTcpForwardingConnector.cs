// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// Connects to the targets of TCP forwarding over the network.
/// </summary>
/// <remarks>
/// <para>
/// <c>AddTcpForwarding</c> registers one. A consumer replaces or wraps it to reach targets another way.
/// </para>
/// <para>
/// Specification: RFC 4254 section 7.2.
/// </para>
/// </remarks>
public sealed class SshTcpForwardingConnector : ISshForwardingConnector
{
	/// <inheritdoc/>
	public string ProtocolName => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<ISshForwardedConnection> ConnectAsync(SshForwardingEndpoint target, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}

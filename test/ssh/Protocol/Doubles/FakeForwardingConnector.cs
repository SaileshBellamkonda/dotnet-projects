// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>The connector of a forwarding protocol as a consumer would supply one.</summary>
internal sealed class FakeForwardingConnector(string protocolName) : ISshForwardingConnector
{
	public string ProtocolName => protocolName;

	public ValueTask<ISshForwardedConnection> ConnectAsync(SshForwardingEndpoint target, CancellationToken cancellationToken = default) => throw new InvalidOperationException("Not used by these tests.");
}

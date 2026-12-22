// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>The listener factory of a forwarding protocol as a consumer would supply one.</summary>
internal sealed class FakeForwardingListenerFactory(string protocolName) : ISshForwardingListenerFactory
{
	public string ProtocolName => protocolName;

	public ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default) => throw new InvalidOperationException("Not used by these tests.");
}

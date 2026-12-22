// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A forwarding protocol as a consumer would supply one; it encodes nothing.</summary>
internal sealed class FakeForwardingProtocol(string name) : ISshForwardingProtocol
{
	public string Name => name;

	public string DirectChannelType => "direct-pipe@example.com";

	public string ForwardedChannelType => "forwarded-pipe@example.com";

	public string ListenRequestName => "pipe-forward@example.com";

	public string CancelRequestName => "cancel-pipe-forward@example.com";

	public ReadOnlyMemory<byte> EncodeChannelOpen(SshForwardingOpen open) => throw new InvalidOperationException("Not used by these tests.");

	public SshForwardingOpen DecodeChannelOpen(ReadOnlySpan<byte> data) => throw new InvalidOperationException("Not used by these tests.");

	public ReadOnlyMemory<byte> EncodeBinding(SshForwardingEndpoint binding) => throw new InvalidOperationException("Not used by these tests.");

	public SshForwardingEndpoint DecodeBinding(ReadOnlySpan<byte> data) => throw new InvalidOperationException("Not used by these tests.");

	public ReadOnlyMemory<byte> EncodeListenReply(SshForwardingEndpoint requested, SshForwardingEndpoint bound) => throw new InvalidOperationException("Not used by these tests.");

	public SshForwardingEndpoint DecodeListenReply(SshForwardingEndpoint requested, ReadOnlySpan<byte> data) => throw new InvalidOperationException("Not used by these tests.");
}

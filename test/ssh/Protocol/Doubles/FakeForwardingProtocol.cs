// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A forwarding protocol as a consumer would supply one; it encodes nothing.</summary>
internal sealed class FakeForwardingProtocol(
	string name,
	string directChannelType = "direct-pipe@example.com",
	string forwardedChannelType = "forwarded-pipe@example.com") : ISshForwardingProtocol
{
	public string Name => name;

	public string DirectChannelType => directChannelType;

	public string ForwardedChannelType => forwardedChannelType;

	public string ListenRequestName => "pipe-forward@example.com";

	public string CancelRequestName => "cancel-pipe-forward@example.com";

	public ReadOnlyMemory<byte> EncodeChannelOpen(SshForwardingOpen open) => throw new InvalidOperationException("Not used by these tests.");

	public SshForwardingOpen DecodeChannelOpen(ReadOnlySpan<byte> data) => throw new InvalidOperationException("Not used by these tests.");

	public ReadOnlyMemory<byte> EncodeBinding(SshForwardingEndpoint binding) => throw new InvalidOperationException("Not used by these tests.");

	public SshForwardingEndpoint DecodeBinding(ReadOnlySpan<byte> data) => throw new InvalidOperationException("Not used by these tests.");

	public ReadOnlyMemory<byte> EncodeListenReply(SshForwardingEndpoint requested, SshForwardingEndpoint bound) => throw new InvalidOperationException("Not used by these tests.");

	public SshForwardingEndpoint DecodeListenReply(SshForwardingEndpoint requested, ReadOnlySpan<byte> data) => throw new InvalidOperationException("Not used by these tests.");
}

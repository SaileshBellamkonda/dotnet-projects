// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// The channel types, requests and fields of TCP/IP forwarding.
/// </summary>
/// <remarks>
/// <para>
/// The channel types are <c>direct-tcpip</c> and <c>forwarded-tcpip</c>, and the requests <c>tcpip-forward</c> and
/// <c>cancel-tcpip-forward</c>. The reply to a request for port 0 carries the port the listener has.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 7.1 and 7.2.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class SshTcpForwardingProtocol : ISshForwardingProtocol
{
	/// <summary>The name that the protocol, its connector and its listener factory share.</summary>
	public const string PROTOCOL_NAME = "tcpip";

	/// <inheritdoc/>
	public string Name => throw new NotImplementedException();

	/// <inheritdoc/>
	public string DirectChannelType => throw new NotImplementedException();

	/// <inheritdoc/>
	public string ForwardedChannelType => throw new NotImplementedException();

	/// <inheritdoc/>
	public string ListenRequestName => throw new NotImplementedException();

	/// <inheritdoc/>
	public string CancelRequestName => throw new NotImplementedException();

	/// <inheritdoc/>
	public ReadOnlyMemory<byte> EncodeChannelOpen(SshForwardingOpen open) => throw new NotImplementedException();

	/// <inheritdoc/>
	public SshForwardingOpen DecodeChannelOpen(ReadOnlySpan<byte> data) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ReadOnlyMemory<byte> EncodeBinding(SshForwardingEndpoint binding) => throw new NotImplementedException();

	/// <inheritdoc/>
	public SshForwardingEndpoint DecodeBinding(ReadOnlySpan<byte> data) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ReadOnlyMemory<byte> EncodeListenReply(SshForwardingEndpoint requested, SshForwardingEndpoint bound) => throw new NotImplementedException();

	/// <inheritdoc/>
	public SshForwardingEndpoint DecodeListenReply(SshForwardingEndpoint requested, ReadOnlySpan<byte> data) => throw new NotImplementedException();
}

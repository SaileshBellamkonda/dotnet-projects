// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Net;

using GoldBull.Ssh.Protocol.Packets;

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

	internal const string DIRECT = "direct-tcpip";

	/// <inheritdoc/>
	public string Name => PROTOCOL_NAME;

	/// <inheritdoc/>
	public string DirectChannelType => DIRECT;

	/// <inheritdoc/>
	public string ForwardedChannelType => "forwarded-tcpip";

	/// <inheritdoc/>
	public string ListenRequestName => "tcpip-forward";

	/// <inheritdoc/>
	public string CancelRequestName => "cancel-tcpip-forward";

	/// <inheritdoc/>
	public ReadOnlyMemory<byte> EncodeChannelOpen(SshForwardingOpen open)
	{
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);
		Write(ref writer, open.Target);
		Write(ref writer, open.Originator);

		return data.WrittenMemory;
	}

	/// <inheritdoc/>
	public SshForwardingOpen DecodeChannelOpen(ReadOnlySpan<byte> data)
	{
		SshDataReader reader = new(data);
		SshForwardingEndpoint target = Read(ref reader);
		SshForwardingEndpoint originator = Read(ref reader);
		End(ref reader);

		return new SshForwardingOpen(target, originator);
	}

	/// <inheritdoc/>
	public ReadOnlyMemory<byte> EncodeBinding(SshForwardingEndpoint binding)
	{
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);
		Write(ref writer, binding);

		return data.WrittenMemory;
	}

	/// <inheritdoc/>
	public SshForwardingEndpoint DecodeBinding(ReadOnlySpan<byte> data)
	{
		SshDataReader reader = new(data);
		SshForwardingEndpoint binding = Read(ref reader);
		End(ref reader);

		return binding;
	}

	/// <inheritdoc/>
	// Gaps FWD-G2, FWD-G3.
	public ReadOnlyMemory<byte> EncodeListenReply(SshForwardingEndpoint requested, SshForwardingEndpoint bound)
	{
		if (requested.Port != 0)
		{
			return default;
		}

		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);
		writer.WriteUInt32(Port(bound.Port));

		return data.WrittenMemory;
	}

	/// <inheritdoc/>
	// Gap FWD-G1.
	public SshForwardingEndpoint DecodeListenReply(SshForwardingEndpoint requested, ReadOnlySpan<byte> data)
	{
		if (requested.Port != 0)
		{
			return requested;
		}

		SshDataReader reader = new(data);
		SshForwardingEndpoint bound = requested with { Port = ReadPort(ref reader) };
		End(ref reader);

		return bound;
	}

	private static void Write(ref SshDataWriter writer, SshForwardingEndpoint endpoint)
	{
		writer.WriteString(endpoint.Address ?? string.Empty);
		writer.WriteUInt32(Port(endpoint.Port));
	}

	private static uint Port(int port)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(port);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(port, IPEndPoint.MaxPort);

		return (uint)port;
	}

	private static SshForwardingEndpoint Read(ref SshDataReader reader)
	{
		string address = reader.ReadText();

		return new SshForwardingEndpoint(address, ReadPort(ref reader));
	}

	private static int ReadPort(ref SshDataReader reader)
	{
		uint port = reader.ReadUInt32();

		return port <= IPEndPoint.MaxPort ? (int)port : throw new SshException("A port number is out of range.");
	}

	private static void End(ref SshDataReader reader)
	{
		if (reader.Remaining != 0)
		{
			throw new SshException("A forwarding message has more fields than it should.");
		}
	}

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshTcpForwardingProtocol;

	/// <inheritdoc />
	public override int GetHashCode() => nameof(SshTcpForwardingProtocol).GetHashCode(StringComparison.Ordinal);
}

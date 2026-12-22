// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace GoldBull.Ssh.ThirdPartyExtension;

/// <summary>
/// A forwarding protocol under private names, whose fields are laid out like those of TCP forwarding
/// (RFC 4254 section 7) with the data types of RFC 4251 section 5.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 7; RFC 4251 section 5.
/// </para>
/// </remarks>
internal sealed class SampleForwardingProtocol : ISshForwardingProtocol
{
	/// <inheritdoc/>
	public string Name => SampleNames.FORWARDING_PROTOCOL;

	/// <inheritdoc/>
	public string DirectChannelType => "direct-sample-tcp@example.com";

	/// <inheritdoc/>
	public string ForwardedChannelType => "forwarded-sample-tcp@example.com";

	/// <inheritdoc/>
	public string ListenRequestName => "sample-tcp-forward@example.com";

	/// <inheritdoc/>
	public string CancelRequestName => "cancel-sample-tcp-forward@example.com";

	/// <inheritdoc/>
	public ReadOnlyMemory<byte> EncodeChannelOpen(SshForwardingOpen open)
	{
		ArrayBufferWriter<byte> writer = new();
		WriteEndpoint(writer, open.Target);
		WriteEndpoint(writer, open.Originator);
		return writer.WrittenMemory;
	}

	/// <inheritdoc/>
	public SshForwardingOpen DecodeChannelOpen(ReadOnlySpan<byte> data)
	{
		SshForwardingEndpoint target = ReadEndpoint(ref data);
		SshForwardingEndpoint originator = ReadEndpoint(ref data);
		return new SshForwardingOpen(target, originator);
	}

	/// <inheritdoc/>
	public ReadOnlyMemory<byte> EncodeBinding(SshForwardingEndpoint binding)
	{
		ArrayBufferWriter<byte> writer = new();
		WriteEndpoint(writer, binding);
		return writer.WrittenMemory;
	}

	/// <inheritdoc/>
	public SshForwardingEndpoint DecodeBinding(ReadOnlySpan<byte> data) => ReadEndpoint(ref data);

	/// <inheritdoc/>
	public ReadOnlyMemory<byte> EncodeListenReply(SshForwardingEndpoint requested, SshForwardingEndpoint bound)
	{
		if (requested.Port != 0)
		{
			return ReadOnlyMemory<byte>.Empty;
		}

		ArrayBufferWriter<byte> writer = new();
		WriteUInt32(writer, (uint)bound.Port);
		return writer.WrittenMemory;
	}

	/// <inheritdoc/>
	public SshForwardingEndpoint DecodeListenReply(SshForwardingEndpoint requested, ReadOnlySpan<byte> data) =>
		requested.Port != 0 ? requested : requested with { Port = ReadPort(ref data) };

	private static void WriteEndpoint(ArrayBufferWriter<byte> writer, SshForwardingEndpoint endpoint)
	{
		WriteUInt32(writer, (uint)Encoding.UTF8.GetByteCount(endpoint.Address));
		Encoding.UTF8.GetBytes(endpoint.Address, writer);
		WriteUInt32(writer, (uint)endpoint.Port);
	}

	private static void WriteUInt32(ArrayBufferWriter<byte> writer, uint value)
	{
		BinaryPrimitives.WriteUInt32BigEndian(writer.GetSpan(sizeof(uint)), value);
		writer.Advance(sizeof(uint));
	}

	private static SshForwardingEndpoint ReadEndpoint(ref ReadOnlySpan<byte> data)
	{
		uint length = ReadUInt32(ref data);
		if (length > data.Length)
		{
			throw new SshException("The address is longer than the data.");
		}

		string address = Encoding.UTF8.GetString(data[..(int)length]);
		data = data[(int)length..];
		return new SshForwardingEndpoint(address, ReadPort(ref data));
	}

	private static int ReadPort(ref ReadOnlySpan<byte> data)
	{
		uint port = ReadUInt32(ref data);
		return port <= ushort.MaxValue ? (int)port : throw new SshException("The port is out of range.");
	}

	private static uint ReadUInt32(ref ReadOnlySpan<byte> data)
	{
		if (!BinaryPrimitives.TryReadUInt32BigEndian(data, out uint value))
		{
			throw new SshException("The data ends inside a field.");
		}

		data = data[sizeof(uint)..];
		return value;
	}
}

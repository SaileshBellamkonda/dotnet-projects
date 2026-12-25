// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>The bodies of the connection messages this side sends, each without its message number.</summary>
/// <remarks>Specification: RFC 4254 sections 4 and 5.</remarks>
internal static class SshConnectionMessages
{
	public static byte[] Channel(uint recipient)
	{
		byte[] body = new byte[sizeof(uint)];
		BinaryPrimitives.WriteUInt32BigEndian(body, recipient);

		return body;
	}

	public static byte[] WindowAdjust(uint recipient, uint count)
	{
		byte[] body = new byte[2 * sizeof(uint)];
		BinaryPrimitives.WriteUInt32BigEndian(body, recipient);
		BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(sizeof(uint)), count);

		return body;
	}

	/// <summary>Builds CHANNEL_DATA, or CHANNEL_EXTENDED_DATA when a data type is given.</summary>
	public static byte[] Data(uint recipient, uint? dataType, ReadOnlySpan<byte> data)
	{
		int header = dataType is null ? 2 * sizeof(uint) : 3 * sizeof(uint);
		byte[] body = new byte[header + data.Length];
		BinaryPrimitives.WriteUInt32BigEndian(body, recipient);

		if (dataType is uint type)
		{
			BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(sizeof(uint)), type);
		}

		BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(header - sizeof(uint)), (uint)data.Length);
		data.CopyTo(body.AsSpan(header));

		return body;
	}

	public static byte[] Open(string channelType, uint sender, uint window, uint maximumPacket, ReadOnlySpan<byte> data)
	{
		ArrayBufferWriter<byte> body = new();
		SshDataWriter writer = new(body);
		writer.WriteString(channelType);
		writer.WriteUInt32(sender);
		writer.WriteUInt32(window);
		writer.WriteUInt32(maximumPacket);
		body.Write(data);

		return body.WrittenSpan.ToArray();
	}

	public static byte[] Confirmation(uint recipient, uint sender, uint window, uint maximumPacket, ReadOnlySpan<byte> data)
	{
		ArrayBufferWriter<byte> body = new();
		SshDataWriter writer = new(body);
		writer.WriteUInt32(recipient);
		writer.WriteUInt32(sender);
		writer.WriteUInt32(window);
		writer.WriteUInt32(maximumPacket);
		body.Write(data);

		return body.WrittenSpan.ToArray();
	}

	public static byte[] OpenFailure(uint recipient, SshChannelOpenFailureReason reason, string description)
	{
		ArrayBufferWriter<byte> body = new();
		SshDataWriter writer = new(body);
		writer.WriteUInt32(recipient);
		writer.WriteUInt32((uint)reason);
		writer.WriteString(description);
		writer.WriteString(string.Empty);

		return body.WrittenSpan.ToArray();
	}

	public static byte[] ChannelRequest(uint recipient, SshRequest request)
	{
		ArrayBufferWriter<byte> body = new();
		SshDataWriter writer = new(body);
		writer.WriteUInt32(recipient);
		writer.WriteString(request.Name);
		writer.WriteBoolean(request.WantReply);
		body.Write(request.Data.Span);

		return body.WrittenSpan.ToArray();
	}

	public static byte[] GlobalRequest(SshRequest request)
	{
		ArrayBufferWriter<byte> body = new();
		SshDataWriter writer = new(body);
		writer.WriteString(request.Name);
		writer.WriteBoolean(request.WantReply);
		body.Write(request.Data.Span);

		return body.WrittenSpan.ToArray();
	}
}

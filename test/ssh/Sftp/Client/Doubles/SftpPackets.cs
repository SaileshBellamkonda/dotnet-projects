// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;

namespace GoldBull.Ssh.Sftp.Client.Tests.Doubles;

/// <summary>
/// One request the fake server read.
/// </summary>
/// <param name="Type">The packet type.</param>
/// <param name="Id">The identifier of the request; the version for <c>INIT</c>.</param>
/// <param name="Body">What follows the identifier.</param>
internal sealed record FakeRequest(byte Type, uint Id, byte[] Body)
{
	public PeerDataReader Read() => new(Body);
}

/// <summary>
/// The replies of a server, written from the drafts.
/// </summary>
internal static class SftpPackets
{
	public const byte INIT = 1;
	public const byte VERSION = 2;
	public const byte OPEN = 3;
	public const byte CLOSE = 4;
	public const byte READ = 5;
	public const byte WRITE = 6;
	public const byte LSTAT = 7;
	public const byte FSTAT = 8;
	public const byte SETSTAT = 9;
	public const byte FSETSTAT = 10;
	public const byte OPENDIR = 11;
	public const byte READDIR = 12;
	public const byte REMOVE = 13;
	public const byte MKDIR = 14;
	public const byte RMDIR = 15;
	public const byte REALPATH = 16;
	public const byte STAT = 17;
	public const byte RENAME = 18;
	public const byte STATUS = 101;
	public const byte HANDLE = 102;
	public const byte DATA = 103;
	public const byte NAME = 104;
	public const byte ATTRS = 105;
	public const byte EXTENDED = 200;
	public const byte EXTENDED_REPLY = 201;

	public const uint OK = 0;
	public const uint EOF = 1;
	public const uint NO_SUCH_FILE = 2;
	public const uint FAILURE = 4;
	public const uint OP_UNSUPPORTED = 8;

	public const byte REGULAR = 1;
	public const byte DIRECTORY = 2;
	public const byte SYMLINK = 3;

	private static PeerDataWriter Reply(byte type, uint id) => new PeerDataWriter().WriteByte(type).WriteUInt32(id);

	public static byte[] Version(uint version, IEnumerable<(string Name, byte[] Data)> extensions)
	{
		PeerDataWriter packet = new PeerDataWriter().WriteByte(VERSION).WriteUInt32(version);

		foreach ((string name, byte[] data) in extensions)
		{
			packet.WriteString(name).WriteString(data);
		}

		return packet.ToArray();
	}

	public static byte[] Status(uint id, uint code) => Reply(STATUS, id).WriteUInt32(code).WriteString("text").WriteString("").ToArray();

	public static byte[] Handle(uint id, ReadOnlySpan<byte> handle) => Reply(HANDLE, id).WriteString(handle).ToArray();

	public static byte[] Data(uint id, ReadOnlySpan<byte> data) => Reply(DATA, id).WriteString(data).ToArray();

	public static byte[] ExtendedReply(uint id, ReadOnlySpan<byte> data) => Reply(EXTENDED_REPLY, id).WriteRaw(data).ToArray();

	public static byte[] Attributes(uint id, int version, byte type, ulong size) =>
		WriteAttributes(Reply(ATTRS, id), version, type, size).ToArray();

	public static byte[] Names(uint id, int version, IReadOnlyCollection<(string Name, byte Type, ulong Size)> entries, string? longname = null)
	{
		PeerDataWriter packet = Reply(NAME, id).WriteUInt32((uint)entries.Count);

		foreach ((string name, byte type, ulong size) in entries)
		{
			packet.WriteString(name);

			if (version == 3)
			{
				packet.WriteString(longname ?? name);
			}

			WriteAttributes(packet, version, type, size);
		}

		return packet.ToArray();
	}

	/// <summary>Puts the length of a packet before it.</summary>
	public static byte[] Frame(ReadOnlySpan<byte> packet)
	{
		byte[] framed = new byte[packet.Length + 4];
		BinaryPrimitives.WriteUInt32BigEndian(framed, (uint)packet.Length);
		packet.CopyTo(framed.AsSpan(4));

		return framed;
	}

	private static PeerDataWriter WriteAttributes(PeerDataWriter packet, int version, byte type, ulong size)
	{
		uint permissions = type switch
		{
			DIRECTORY => 0x41ED,
			SYMLINK => 0xA1FF,
			_ => 0x81A4,
		};

		// Size and permissions; from version 4 the type is a field of its own and the permission flag is the same bit.
		packet.WriteUInt32(0x5);

		if (version >= 4)
		{
			packet.WriteByte(type);
		}

		return packet.WriteUInt64(size).WriteUInt32(permissions);
	}
}

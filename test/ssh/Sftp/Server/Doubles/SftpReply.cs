// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server.Tests.Doubles;

/// <summary>
/// The numbers of the drafts the server tests use.
/// </summary>
internal static class Sftp
{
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
	public const byte READLINK = 19;
	public const byte SYMLINK = 20;
	public const byte LINK = 21;
	public const byte BLOCK = 22;
	public const byte UNBLOCK = 23;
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
	public const uint PERMISSION_DENIED = 3;
	public const uint FAILURE = 4;
	public const uint BAD_MESSAGE = 5;
	public const uint OP_UNSUPPORTED = 8;
	public const uint INVALID_HANDLE = 9;
	public const uint FILE_ALREADY_EXISTS = 11;
	public const uint QUOTA_EXCEEDED = 15;
	public const uint LINK_LOOP = 21;
	public const uint INVALID_PARAMETER = 23;
	public const uint FILE_IS_A_DIRECTORY = 24;
	public const uint BYTE_RANGE_LOCK_REFUSED = 26;
	public const uint NO_MATCHING_BYTE_RANGE_LOCK = 31;

	// Open flags of versions 3 and 4.
	public const uint FXF_READ = 0x1;
	public const uint FXF_WRITE = 0x2;
	public const uint FXF_APPEND = 0x4;
	public const uint FXF_CREAT = 0x8;
	public const uint FXF_TRUNC = 0x10;
	public const uint FXF_EXCL = 0x20;
	public const uint FXF_TEXT = 0x40;

	// Open dispositions and flags of versions 5 and 6.
	public const uint CREATE_NEW = 0;
	public const uint CREATE_TRUNCATE = 1;
	public const uint OPEN_EXISTING = 2;
	public const uint OPEN_OR_CREATE = 3;
	public const uint TRUNCATE_EXISTING = 4;
	public const uint APPEND_DATA = 0x8;
	public const uint TEXT_MODE = 0x20;
	public const uint BLOCK_READ = 0x40;
	public const uint BLOCK_WRITE = 0x80;
	public const uint BLOCK_ADVISORY = 0x200;
	public const uint NOFOLLOW = 0x400;

	// Desired access of versions 5 and 6.
	public const uint ACE_READ_DATA = 0x1;
	public const uint ACE_WRITE_DATA = 0x2;
	public const uint ACE_APPEND_DATA = 0x4;
}

/// <summary>
/// One packet of the server.
/// </summary>
/// <param name="Type">The packet type.</param>
/// <param name="Id">The identifier of the request; the version for <c>VERSION</c>.</param>
/// <param name="Body">What follows the identifier.</param>
internal sealed record SftpReply(byte Type, uint Id, byte[] Body)
{
	public PeerDataReader Read() => new(Body);

	/// <summary>Gets the code of a <c>STATUS</c>.</summary>
	public uint Status
	{
		get
		{
			Assert.Equal(Sftp.STATUS, Type);

			return Read().ReadUInt32();
		}
	}

	/// <summary>Gets the handle of a <c>HANDLE</c>.</summary>
	public byte[] Handle
	{
		get
		{
			Assert.Equal(Sftp.HANDLE, Type);

			return Read().ReadString().ToArray();
		}
	}

	/// <summary>Gets the bytes of a <c>DATA</c>.</summary>
	public byte[] Data
	{
		get
		{
			Assert.Equal(Sftp.DATA, Type);

			return Read().ReadString().ToArray();
		}
	}

	/// <summary>Gets the first name of a <c>NAME</c>.</summary>
	public string Name
	{
		get
		{
			Assert.Equal(Sftp.NAME, Type);
			PeerDataReader body = Read();
			_ = body.ReadUInt32();

			return body.ReadText();
		}
	}
}

/// <summary>
/// The fields of an <c>ATTRS</c> a test reads.
/// </summary>
/// <param name="Type">The file type; 0 in version 3, which has no field for it.</param>
/// <param name="Size">The size, when the server sent it.</param>
/// <param name="Permissions">The permissions, when the server sent them.</param>
internal sealed record SftpFileAttributes(byte Type, ulong? Size, uint? Permissions)
{
	/// <summary>Gets the user identifier; only version 3 sends one as a number.</summary>
	public uint? UserId { get; init; }

	public static SftpFileAttributes Read(PeerDataReader body, uint version)
	{
		uint flags = body.ReadUInt32();
		byte type = version >= 4 ? body.ReadByte() : (byte)0;
		ulong? size = (flags & 0x1) != 0 ? body.ReadUInt64() : null;

		if (version >= 6 && (flags & 0x400) != 0)
		{
			_ = body.ReadUInt64();
		}

		uint? userId = null;

		if (version == 3 && (flags & 0x2) != 0)
		{
			userId = body.ReadUInt32();
			_ = body.ReadUInt32();
		}

		if (version >= 4 && (flags & 0x80) != 0)
		{
			_ = body.ReadString();
			_ = body.ReadString();
		}

		uint? permissions = (flags & 0x4) != 0 ? body.ReadUInt32() : null;

		// The two times of version 3 come last.
		if (version == 3 && (flags & 0x8) != 0)
		{
			_ = body.ReadUInt32();
			_ = body.ReadUInt32();
		}

		return new SftpFileAttributes(type, size, permissions) { UserId = userId };
	}
}

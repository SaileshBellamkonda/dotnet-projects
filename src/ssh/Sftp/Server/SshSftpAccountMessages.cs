// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Sftp.Server;

// The operations on the files of an account as the processes of a separated server send them to each other. Whatever is
// read may come from a process that is not trusted, so every count and value is checked, and a message that is not as
// written is refused as a whole. Specification: none (GoldBull design).

/// <summary>The file system operations.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal enum SshSftpAccountOperation : byte
{
	Folders = 1,
	ResolvePath = 2,
	OpenFile = 3,
	ReadFile = 4,
	WriteFile = 5,
	FileAttributes = 6,
	SetFileAttributes = 7,
	LockFile = 8,
	UnlockFile = 9,
	CloseHandle = 10,
	OpenDirectory = 11,
	ReadDirectory = 12,
	Attributes = 13,
	SetAttributes = 14,
	RemoveFile = 15,
	CreateDirectory = 16,
	RemoveDirectory = 17,
	Rename = 18,
	ReadLink = 19,
	CreateSymbolicLink = 20,
	CreateHardLink = 21,
	Space = 22,

	/// <summary>Where a file lies, which the monitor asks the process of the account for its locks; never a client.</summary>
	IdentifyFile = 23,

	// Asked of the monitor only: whether the quota has room for a content of a length in an open file.
	DemandRoom = 24,

	// Asked of the monitor only: whether two open files, the second named by the offset, are one.
	SameFile = 25,
}

/// <summary>A directory entry, or what a reply says of one path.</summary>
internal readonly record struct SshSftpAccountEntry(string Name, SshSftpAttributes? Attributes = null);

/// <summary>One operation; the fields an operation does not use are empty.</summary>
internal sealed record SshSftpAccountRequest
{
	/// <summary>The most bytes of data in one read or write.</summary>
	public const int BLOCK = 256 * 1024;

	/// <summary>The flag of <see cref="SshSftpAccountOperation.OpenDirectory"/>, <see cref="SshSftpAccountOperation.SetAttributes"/>
	/// and <see cref="SshSftpAccountOperation.Space"/> that a last link is not followed.</summary>
	public const uint NO_FOLLOW = 1;

	public SshSftpAccountOperation Operation { get; init; } = SshSftpAccountOperation.Folders;

	public uint Handle { get; init; }

	public string Path { get; init; } = "";

	/// <summary>Gets the second path of a rename or a link.</summary>
	public string TargetPath { get; init; } = "";

	public long Offset { get; init; }

	public long Length { get; init; }

	/// <summary>Gets the access, lock or rename flags, or whether a final link is followed.</summary>
	public uint Flags { get; init; }

	public uint Disposition { get; init; }

	public uint Options { get; init; }

	public ReadOnlyMemory<byte> Data { get; init; }

	public SshSftpAttributes Attributes { get; init; } = new();

	public byte[] Encode() => SshSftpAccountCoding.Write(SshAccountServiceLimits.MAXIMUM_REQUEST, writer =>
	{
		writer.Write((byte)Operation);
		writer.Write(Handle);
		writer.Write(Path);
		writer.Write(TargetPath);
		writer.Write(Offset);
		writer.Write(Length);
		writer.Write(Flags);
		writer.Write(Disposition);
		writer.Write(Options);
		SshSftpAccountCoding.Bytes(writer, Data.Span);
		SshSftpAccountCoding.Attributes(writer, Attributes);
	});

	public static SshSftpAccountRequest Decode(ReadOnlyMemory<byte> message) => SshSftpAccountCoding.Read(message, static reader =>
	{
		SshSftpAccountRequest request = new()
		{
			Operation = (SshSftpAccountOperation)reader.ReadByte(),
			Handle = reader.ReadUInt32(),
			Path = SshSftpAccountCoding.Text(reader),
			TargetPath = SshSftpAccountCoding.Text(reader),
			Offset = reader.ReadInt64(),
			Length = reader.ReadInt64(),
			Flags = reader.ReadUInt32(),
			Disposition = reader.ReadUInt32(),
			Options = reader.ReadUInt32(),
			Data = SshSftpAccountCoding.Bytes(reader, BLOCK),
			Attributes = SshSftpAccountCoding.Attributes(reader),
		};

		return Enum.IsDefined(request.Operation) && request.Offset >= 0 && request.Length is >= 0 and <= long.MaxValue
			&& (request.Operation != SshSftpAccountOperation.ReadFile || request.Length <= BLOCK)
				? request
				: throw SshSftpAccountCoding.Malformed();
	});
}

/// <summary>The status of an operation and what it gives.</summary>
internal sealed record SshSftpAccountReply
{
	/// <summary>The most entries of one reply.</summary>
	public const int ENTRIES = 64;

	/// <summary>Gets the status code of the SFTP protocol; zero is success.</summary>
	public SshSftpStatusCode Status { get; init; }

	public uint Handle { get; init; }

	public ReadOnlyMemory<byte> Data { get; init; }

	public SshSftpAccountEntry[] Entries { get; init; } = [];

	public SshSftpSpace Space { get; init; } = new();

	public byte[] Encode() => SshSftpAccountCoding.Write(SshAccountServiceLimits.MAXIMUM_REPLY, writer =>
	{
		writer.Write((uint)Status);
		writer.Write(Handle);
		SshSftpAccountCoding.Bytes(writer, Data.Span);
		writer.Write(Entries.Length);

		foreach ((string name, SshSftpAttributes? attributes) in Entries)
		{
			writer.Write(name);
			SshSftpAccountCoding.Attributes(writer, attributes ?? new());
		}

		SshSftpAccountCoding.Space(writer, Space);
	});

	public static SshSftpAccountReply Decode(ReadOnlyMemory<byte> message) => SshSftpAccountCoding.Read(message, static reader =>
	{
		SshSftpStatusCode status = (SshSftpStatusCode)reader.ReadUInt32();
		uint handle = reader.ReadUInt32();
		byte[] data = SshSftpAccountCoding.Bytes(reader, SshSftpAccountRequest.BLOCK);
		int count = reader.ReadInt32();

		if (count is < 0 or > ENTRIES)
		{
			throw SshSftpAccountCoding.Malformed();
		}

		SshSftpAccountEntry[] entries = new SshSftpAccountEntry[count];

		for (int index = 0; index < count; index++)
		{
			string name = SshSftpAccountCoding.Text(reader);
			entries[index] = new SshSftpAccountEntry(name, SshSftpAccountCoding.Attributes(reader));
		}

		return new SshSftpAccountReply { Status = status, Handle = handle, Data = data, Entries = entries, Space = SshSftpAccountCoding.Space(reader) };
	});
}

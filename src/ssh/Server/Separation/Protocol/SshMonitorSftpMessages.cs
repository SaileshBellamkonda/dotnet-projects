// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Server.Separation.Protocol;

// One file system operation each. The network process parses the SFTP protocol; the monitor applies path policy, approval,
// quota and audit. There is no operation that names another user.

/// <summary>The file system operations.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal enum SshMonitorSftpOperation : byte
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
}

/// <summary>Which optional attributes are present.</summary>
[Flags]
internal enum SshMonitorAttributeFields : uint
{
	None = 0,
	Type = 1 << 0,
	Size = 1 << 1,
	AllocationSize = 1 << 2,
	UserId = 1 << 3,
	GroupId = 1 << 4,
	Owner = 1 << 5,
	Group = 1 << 6,
	Permissions = 1 << 7,
	AccessTime = 1 << 8,
	CreateTime = 1 << 9,
	ModifyTime = 1 << 10,
	ChangeTime = 1 << 11,
	AttributeBits = 1 << 12,
	ValidAttributeBits = 1 << 13,
	TextHint = 1 << 14,
	MimeType = 1 << 15,
	LinkCount = 1 << 16,
	UntranslatedName = 1 << 17,
	AccessList = 1 << 18,
}

/// <summary>An extended attribute.</summary>
internal sealed class SshMonitorExtendedAttribute : SshMonitorPart
{
	public string Name { get; set; } = "";

	public byte[] Value { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		Name = wire.Text(Name, SshMonitorMaximum.HOST);
		Value = wire.Bytes(Value, SshMonitorMaximum.EXTENDED_VALUE);
	}
}

/// <summary>The attributes of a file. An absent field is not on the wire.</summary>
internal sealed class SshMonitorAttributes : SshMonitorPart
{
	private const SshMonitorAttributeFields EVERY_FIELD = (SshMonitorAttributeFields)((1u << 19) - 1);

	public SshMonitorAttributeFields Fields { get; set; }

	public byte FileType { get; set; }

	public ulong Size { get; set; }

	public ulong AllocationSize { get; set; }

	public uint UserId { get; set; }

	public uint GroupId { get; set; }

	public string Owner { get; set; } = "";

	public string Group { get; set; } = "";

	public uint Permissions { get; set; }

	/// <summary>Gets or sets the time of the last access as UTC ticks.</summary>
	public long AccessTime { get; set; }

	public long CreateTime { get; set; }

	public long ModifyTime { get; set; }

	public long ChangeTime { get; set; }

	public uint AttributeBits { get; set; }

	public uint ValidAttributeBits { get; set; }

	public byte TextHint { get; set; }

	public string MimeType { get; set; } = "";

	public uint LinkCount { get; set; }

	public byte[] UntranslatedName { get; set; } = [];

	public byte[] AccessList { get; set; } = [];

	public SshMonitorExtendedAttribute[] Extended { get; set; } = [];

	public override void Serialize(SshMonitorWire wire)
	{
		Fields = (SshMonitorAttributeFields)wire.UInt32((uint)Fields);

		if ((Fields & ~EVERY_FIELD) != 0)
		{
			throw SshMonitorWire.Malformed("An attribute field has no such value.");
		}

		if (Has(SshMonitorAttributeFields.Type))
		{
			FileType = wire.Byte(FileType);
		}

		if (Has(SshMonitorAttributeFields.Size))
		{
			Size = wire.UInt64(Size);
		}

		if (Has(SshMonitorAttributeFields.AllocationSize))
		{
			AllocationSize = wire.UInt64(AllocationSize);
		}

		if (Has(SshMonitorAttributeFields.UserId))
		{
			UserId = wire.UInt32(UserId);
		}

		if (Has(SshMonitorAttributeFields.GroupId))
		{
			GroupId = wire.UInt32(GroupId);
		}

		if (Has(SshMonitorAttributeFields.Owner))
		{
			Owner = wire.Text(Owner, SshMonitorMaximum.USER);
		}

		if (Has(SshMonitorAttributeFields.Group))
		{
			Group = wire.Text(Group, SshMonitorMaximum.USER);
		}

		if (Has(SshMonitorAttributeFields.Permissions))
		{
			Permissions = wire.UInt32(Permissions);
		}

		if (Has(SshMonitorAttributeFields.AccessTime))
		{
			AccessTime = wire.Int64(AccessTime);
		}

		if (Has(SshMonitorAttributeFields.CreateTime))
		{
			CreateTime = wire.Int64(CreateTime);
		}

		if (Has(SshMonitorAttributeFields.ModifyTime))
		{
			ModifyTime = wire.Int64(ModifyTime);
		}

		if (Has(SshMonitorAttributeFields.ChangeTime))
		{
			ChangeTime = wire.Int64(ChangeTime);
		}

		if (Has(SshMonitorAttributeFields.AttributeBits))
		{
			AttributeBits = wire.UInt32(AttributeBits);
		}

		if (Has(SshMonitorAttributeFields.ValidAttributeBits))
		{
			ValidAttributeBits = wire.UInt32(ValidAttributeBits);
		}

		if (Has(SshMonitorAttributeFields.TextHint))
		{
			TextHint = wire.Byte(TextHint);
		}

		if (Has(SshMonitorAttributeFields.MimeType))
		{
			MimeType = wire.Text(MimeType, SshMonitorMaximum.HOST);
		}

		if (Has(SshMonitorAttributeFields.LinkCount))
		{
			LinkCount = wire.UInt32(LinkCount);
		}

		if (Has(SshMonitorAttributeFields.UntranslatedName))
		{
			UntranslatedName = wire.Bytes(UntranslatedName, SshMonitorMaximum.PATH);
		}

		if (Has(SshMonitorAttributeFields.AccessList))
		{
			AccessList = wire.Bytes(AccessList, SshMonitorMaximum.ACCESS_LIST);
		}

		Extended = wire.Parts(Extended, SshMonitorMaximum.EXTENDED);
	}

	private bool Has(SshMonitorAttributeFields field) => (Fields & field) != 0;
}

/// <summary>One file system operation. Only the fields the operation uses are on the wire.</summary>
internal sealed class SshMonitorSftp : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.Sftp;

	public SshMonitorSftpOperation Operation { get; set; } = SshMonitorSftpOperation.Folders;

	public uint Handle { get; set; }

	public string Path { get; set; } = "";

	/// <summary>Gets or sets the second path of a rename or a link.</summary>
	public string TargetPath { get; set; } = "";

	public long Offset { get; set; }

	public long Length { get; set; }

	/// <summary>Gets or sets the access, lock or rename flags, or whether a final link is followed.</summary>
	public uint Flags { get; set; }

	public uint Disposition { get; set; }

	public uint Options { get; set; }

	public byte[] Data { get; set; } = [];

	public SshMonitorAttributes Attributes { get; set; } = new();

	public override void Serialize(SshMonitorWire wire)
	{
		Operation = wire.Choice(Operation);

		switch (Operation)
		{
			case SshMonitorSftpOperation.Folders:
				break;
			case SshMonitorSftpOperation.ResolvePath:
				WirePath(wire);
				Flags = wire.UInt32(Flags);
				break;
			case SshMonitorSftpOperation.OpenFile:
				WirePath(wire);
				Flags = wire.UInt32(Flags);
				Disposition = wire.UInt32(Disposition);
				Options = wire.UInt32(Options);
				Attributes.Serialize(wire);
				break;
			case SshMonitorSftpOperation.ReadFile:
				Handle = wire.UInt32(Handle);
				Offset = wire.Offset(Offset);
				Length = wire.Offset(Length);

				if (Length > SshMonitorMaximum.DATA)
				{
					throw SshMonitorWire.Malformed("A read asks for more than one reply holds.");
				}

				break;
			case SshMonitorSftpOperation.WriteFile:
				Handle = wire.UInt32(Handle);
				Offset = wire.Offset(Offset);
				Data = wire.Bytes(Data, SshMonitorMaximum.DATA);
				break;
			case SshMonitorSftpOperation.FileAttributes:
			case SshMonitorSftpOperation.CloseHandle:
			case SshMonitorSftpOperation.ReadDirectory:
				Handle = wire.UInt32(Handle);
				break;
			case SshMonitorSftpOperation.SetFileAttributes:
				Handle = wire.UInt32(Handle);
				Attributes.Serialize(wire);
				break;
			case SshMonitorSftpOperation.LockFile:
				Handle = wire.UInt32(Handle);
				Offset = wire.Offset(Offset);
				Length = wire.Offset(Length);
				Flags = wire.UInt32(Flags);
				break;
			case SshMonitorSftpOperation.UnlockFile:
				Handle = wire.UInt32(Handle);
				Offset = wire.Offset(Offset);
				Length = wire.Offset(Length);
				break;
			case SshMonitorSftpOperation.OpenDirectory:
			case SshMonitorSftpOperation.Attributes:
			case SshMonitorSftpOperation.RemoveFile:
			case SshMonitorSftpOperation.RemoveDirectory:
			case SshMonitorSftpOperation.ReadLink:
			case SshMonitorSftpOperation.Space:
				WirePath(wire);
				break;
			case SshMonitorSftpOperation.SetAttributes:
			case SshMonitorSftpOperation.CreateDirectory:
				WirePath(wire);
				Attributes.Serialize(wire);
				break;
			case SshMonitorSftpOperation.Rename:
				WirePath(wire);
				TargetPath = wire.Text(TargetPath, SshMonitorMaximum.PATH);
				Flags = wire.UInt32(Flags);
				break;
			default:
				// The two links; Choice has refused every value without a name.
				WirePath(wire);
				TargetPath = wire.Text(TargetPath, SshMonitorMaximum.PATH);
				break;
		}
	}

	public override void Erase() => CryptographicOperations.ZeroMemory(Data);

	private void WirePath(SshMonitorWire wire) => Path = wire.Text(Path, SshMonitorMaximum.PATH);
}

/// <summary>A directory entry, or the only item of a result that names a path.</summary>
internal sealed class SshMonitorEntry : SshMonitorPart
{
	public string Name { get; set; } = "";

	public string LongName { get; set; } = "";

	public SshMonitorAttributes Attributes { get; set; } = new();

	public override void Serialize(SshMonitorWire wire)
	{
		Name = wire.Text(Name, SshMonitorMaximum.PATH);
		LongName = wire.Text(LongName, SshMonitorMaximum.PATH);
		Attributes.Serialize(wire);
	}
}

/// <summary>The sizes of a file system; a size that is not known has its bit unset.</summary>
internal sealed class SshMonitorSpace : SshMonitorPart
{
	public byte Known { get; set; }

	public ulong BytesOnDevice { get; set; }

	public ulong UnusedBytesOnDevice { get; set; }

	public ulong BytesAvailableToUser { get; set; }

	public ulong UnusedBytesAvailableToUser { get; set; }

	public uint BytesPerAllocationUnit { get; set; }

	public override void Serialize(SshMonitorWire wire)
	{
		Known = wire.Byte(Known);
		BytesOnDevice = wire.UInt64(BytesOnDevice);
		UnusedBytesOnDevice = wire.UInt64(UnusedBytesOnDevice);
		BytesAvailableToUser = wire.UInt64(BytesAvailableToUser);
		UnusedBytesAvailableToUser = wire.UInt64(UnusedBytesAvailableToUser);
		BytesPerAllocationUnit = wire.UInt32(BytesPerAllocationUnit);
	}
}

/// <summary>The SFTP status of an operation and what it gives.</summary>
internal sealed class SshMonitorSftpResult : SshMonitorMessage
{
	public override SshMonitorMessageType Type => SshMonitorMessageType.SftpResult;

	/// <summary>Gets or sets the status code of the SFTP protocol; zero is success.</summary>
	public uint Status { get; set; }

	public string Message { get; set; } = "";

	public uint Handle { get; set; }

	public byte[] Data { get; set; } = [];

	public SshMonitorEntry[] Entries { get; set; } = [];

	public SshMonitorSpace Space { get; set; } = new();

	public override void Serialize(SshMonitorWire wire)
	{
		Status = wire.UInt32(Status);
		Message = wire.Text(Message, SshMonitorMaximum.TEXT);
		Handle = wire.UInt32(Handle);
		Data = wire.Bytes(Data, SshMonitorMaximum.DATA);
		Entries = wire.Parts(Entries, SshMonitorMaximum.ENTRIES);
		Space.Serialize(wire);
	}

	public override void Erase() => CryptographicOperations.ZeroMemory(Data);
}

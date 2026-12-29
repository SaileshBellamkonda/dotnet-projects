// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Protocol;

// Specification: draft-ietf-secsh-filexfer-02 section 6.3; draft-ietf-secsh-filexfer-04 section 6.3;
// draft-ietf-secsh-filexfer-05 section 6.3; draft-ietf-secsh-filexfer-13 section 8.1.
public static partial class SshSftpCodec
{
	// The open flags of versions 3 and 4; TEXT came with version 4.
	private const uint READ_FLAG = 0x1;
	private const uint WRITE_FLAG = 0x2;
	private const uint APPEND_FLAG = 0x4;
	private const uint CREATE_FLAG = 0x8;
	private const uint TRUNCATE_FLAG = 0x10;
	private const uint EXCLUSIVE_FLAG = 0x20;
	private const uint TEXT_FLAG = 0x40;
	private const uint VERSION_3_FLAGS = READ_FLAG | WRITE_FLAG | APPEND_FLAG | CREATE_FLAG | TRUNCATE_FLAG | EXCLUSIVE_FLAG;

	// From version 5 the low bits hold the disposition, and the access has a field of its own, an access mask
	// (draft-ietf-secsh-filexfer-13 sections 8.1.1.2 and 7.8) with the values of NFS version 4 (RFC 7530 section
	// 6.2.1.3).
	private const uint DISPOSITION_MASK = 0x7;
	private const uint READ_DATA = 0x1;
	private const uint WRITE_DATA = 0x2;
	private const uint APPEND_DATA = 0x4;
	private const uint READ_ATTRIBUTES = 0x80;
	private const uint WRITE_ATTRIBUTES = 0x100;
	private const uint WRITE_OWNER = 0x0008_0000;

	private const SshSftpOpenOptions VERSION_4_OPTIONS = SshSftpOpenOptions.Append | SshSftpOpenOptions.Text;

	private const SshSftpOpenOptions VERSION_5_OPTIONS = VERSION_4_OPTIONS | SshSftpOpenOptions.AtomicAppend
		| SshSftpOpenOptions.BlockRead | SshSftpOpenOptions.BlockWrite | SshSftpOpenOptions.BlockDelete;

	private const SshSftpOpenOptions VERSION_6_OPTIONS = VERSION_5_OPTIONS | SshSftpOpenOptions.BlockAdvisory | SshSftpOpenOptions.NoFollow
		| SshSftpOpenOptions.DeleteOnClose | SshSftpOpenOptions.AccessAuditAlarmInfo | SshSftpOpenOptions.Backup
		| SshSftpOpenOptions.BackupStream | SshSftpOpenOptions.OverrideOwner;

	private static SshSftpOpenRequest ReadOpen(ref SshDataReader reader, ReadOnlyMemory<byte> packet, int version)
	{
		SshSftpAccessModes access;
		SshSftpOpenDisposition disposition;
		SshSftpOpenOptions options;

		if (version >= 5)
		{
			uint desired = reader.ReadUInt32();
			uint flags = reader.ReadUInt32();
			access = ((desired & READ_DATA) != 0 ? SshSftpAccessModes.Read : SshSftpAccessModes.None)
				| ((desired & (WRITE_DATA | APPEND_DATA)) != 0 ? SshSftpAccessModes.Write : SshSftpAccessModes.None);
			disposition = (flags & DISPOSITION_MASK) <= (uint)SshSftpOpenDisposition.TruncateExisting
				? (SshSftpOpenDisposition)(flags & DISPOSITION_MASK)
				: throw Bad("An open names no disposition.");
			options = (SshSftpOpenOptions)(flags & ~DISPOSITION_MASK);

			if ((options & ~OptionsOf(version)) != 0)
			{
				throw Bad("An open flag is not one of the version.");
			}
		}
		else
		{
			(access, disposition, options) = ReadOpenFlags(reader.ReadUInt32(), version);
		}

		return new SshSftpOpenRequest
		{
			Access = access,
			Disposition = disposition,
			Options = options,
			Attributes = ReadAttributes(ref reader, packet, version),
		};
	}

	private static void WriteOpen(ref SshDataWriter writer, SshSftpOpenRequest request, int version)
	{
		ArgumentNullException.ThrowIfNull(request);

		if ((request.Options & ~OptionsOf(version)) != 0)
		{
			throw Unsupported($"Version {version} cannot open on these terms.");
		}

		if (version >= 5)
		{
			bool append = (request.Options & (SshSftpOpenOptions.Append | SshSftpOpenOptions.AtomicAppend)) != 0;
			writer.WriteUInt32(((request.Access & SshSftpAccessModes.Read) != 0 ? READ_DATA | READ_ATTRIBUTES : 0)
				| ((request.Access & SshSftpAccessModes.Write) != 0 ? WRITE_DATA | WRITE_ATTRIBUTES : 0)
				| (append ? APPEND_DATA : 0)
				// Revision 13 wants the flag that overrides the owner always together with the right to write the owner.
				| ((request.Options & SshSftpOpenOptions.OverrideOwner) != 0 ? WRITE_OWNER : 0));

			if (request.Disposition is < SshSftpOpenDisposition.CreateNew or > SshSftpOpenDisposition.TruncateExisting)
			{
				throw new ArgumentException("There is no such disposition.", nameof(request));
			}

			writer.WriteUInt32((uint)request.Disposition | (uint)request.Options);
		}
		else
		{
			writer.WriteUInt32(OpenFlags(request, version));
		}

		WriteAttributes(ref writer, request.Attributes, version, asked: true, SshSftpFileType.Regular);
	}

	private static SshSftpOpenOptions OptionsOf(int version) => version switch
	{
		3 => SshSftpOpenOptions.Append,
		4 => VERSION_4_OPTIONS,
		5 => VERSION_5_OPTIONS,
		_ => VERSION_6_OPTIONS,
	};

	private static (SshSftpAccessModes Access, SshSftpOpenDisposition Disposition, SshSftpOpenOptions Options) ReadOpenFlags(uint flags, int version)
	{
		if ((flags & ~(VERSION_3_FLAGS | (version > LOWEST_VERSION ? TEXT_FLAG : 0))) != 0)
		{
			throw Bad("An open flag is not one of the version.");
		}

		bool create = (flags & CREATE_FLAG) != 0;

		if (!create && (flags & (TRUNCATE_FLAG | EXCLUSIVE_FLAG)) != 0)
		{
			throw Bad("An open truncates or excludes without creating.");
		}

		SshSftpAccessModes access = ((flags & READ_FLAG) != 0 ? SshSftpAccessModes.Read : SshSftpAccessModes.None)
			| ((flags & WRITE_FLAG) != 0 ? SshSftpAccessModes.Write : SshSftpAccessModes.None);
		SshSftpOpenDisposition disposition = !create ? SshSftpOpenDisposition.OpenExisting
			: (flags & EXCLUSIVE_FLAG) != 0 ? SshSftpOpenDisposition.CreateNew
			: (flags & TRUNCATE_FLAG) != 0 ? SshSftpOpenDisposition.CreateOrTruncate
			: SshSftpOpenDisposition.OpenOrCreate;
		SshSftpOpenOptions options = ((flags & APPEND_FLAG) != 0 ? SshSftpOpenOptions.Append : SshSftpOpenOptions.None)
			| ((flags & TEXT_FLAG) != 0 ? SshSftpOpenOptions.Text : SshSftpOpenOptions.None);

		return (access, disposition, options);
	}

	private static uint OpenFlags(SshSftpOpenRequest request, int version)
	{
		uint flags = ((request.Access & SshSftpAccessModes.Read) != 0 ? READ_FLAG : 0)
			| ((request.Access & SshSftpAccessModes.Write) != 0 ? WRITE_FLAG : 0)
			| ((request.Options & SshSftpOpenOptions.Append) != 0 ? APPEND_FLAG : 0)
			| ((request.Options & SshSftpOpenOptions.Text) != 0 ? TEXT_FLAG : 0);

		return flags | request.Disposition switch
		{
			SshSftpOpenDisposition.OpenExisting => 0,
			SshSftpOpenDisposition.OpenOrCreate => CREATE_FLAG,
			SshSftpOpenDisposition.CreateOrTruncate => CREATE_FLAG | TRUNCATE_FLAG,
			SshSftpOpenDisposition.CreateNew => CREATE_FLAG | EXCLUSIVE_FLAG,
			_ => throw Unsupported($"Version {version} cannot truncate a file without also creating a missing one."),
		};
	}
}

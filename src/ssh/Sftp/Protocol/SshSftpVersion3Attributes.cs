// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Protocol;

/// <summary>The <c>ATTRS</c> structure of version 3.</summary>
/// <remarks>
/// <para>
/// Version 3 has no field for the type of a file; its permissions carry it, as POSIX modes do. The permissions that are
/// read keep those bits, and permissions that are written without them get the ones of the type.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 5; draft-ietf-secsh-filexfer-05 section 5.5.
/// </para>
/// </remarks>
internal static class SshSftpVersion3Attributes
{
	private const uint SIZE = 0x1;
	private const uint IDENTIFIERS = 0x2;
	private const uint PERMISSIONS = 0x4;
	private const uint TIMES = 0x8;
	private const uint EXTENDED = 0x8000_0000;
	private const uint KNOWN = SIZE | IDENTIFIERS | PERMISSIONS | TIMES | EXTENDED;

	// The bits of a POSIX mode that say what kind of file it is.
	private const uint TYPE_MASK = 0xF000;
	private const uint FIFO = 0x1000;
	private const uint CHARACTER_DEVICE = 0x2000;
	private const uint DIRECTORY = 0x4000;
	private const uint BLOCK_DEVICE = 0x6000;
	private const uint REGULAR = 0x8000;
	private const uint SYMBOLIC_LINK = 0xA000;
	private const uint SOCKET = 0xC000;

	public static SshSftpAttributes Read(ref SshDataReader reader, ReadOnlyMemory<byte> packet)
	{
		uint flags = reader.ReadUInt32();

		if ((flags & ~KNOWN) != 0)
		{
			throw Bad("An attribute flag is not one of version 3.");
		}

		ulong? size = (flags & SIZE) != 0 ? reader.ReadUInt64() : null;
		uint? userId = null;
		uint? groupId = null;

		if ((flags & IDENTIFIERS) != 0)
		{
			userId = reader.ReadUInt32();
			groupId = reader.ReadUInt32();
		}

		uint? permissions = (flags & PERMISSIONS) != 0 ? reader.ReadUInt32() : null;
		DateTimeOffset? accessTime = null;
		DateTimeOffset? modifyTime = null;

		if ((flags & TIMES) != 0)
		{
			accessTime = DateTimeOffset.FromUnixTimeSeconds(reader.ReadUInt32());
			modifyTime = DateTimeOffset.FromUnixTimeSeconds(reader.ReadUInt32());
		}

		return new SshSftpAttributes
		{
			Type = permissions is uint mode ? TypeOf(mode) : null,
			Size = size,
			UserId = userId,
			GroupId = groupId,
			Permissions = permissions,
			AccessTime = accessTime,
			ModifyTime = modifyTime,
			ExtendedAttributes = (flags & EXTENDED) != 0 ? ReadExtended(ref reader, packet) : [],
		};
	}

	/// <summary>Writes the structure.</summary>
	/// <param name="writer">Where it goes.</param>
	/// <param name="attributes">The attributes.</param>
	/// <param name="asked">
	/// Whether a request asks for them to be set; what version 3 cannot carry then fails, and is left out otherwise.
	/// </param>
	public static void Write(ref SshDataWriter writer, SshSftpAttributes attributes, bool asked)
	{
		ArgumentNullException.ThrowIfNull(attributes);

		if (asked && SaysMore(attributes))
		{
			throw Unsupported("Version 3 cannot set every attribute that is asked for.");
		}

		bool identifiers = attributes.UserId is not null && attributes.GroupId is not null;
		bool times = attributes.AccessTime is not null && attributes.ModifyTime is not null;

		if (asked && (identifiers != (attributes.UserId is not null || attributes.GroupId is not null)
			|| times != (attributes.AccessTime is not null || attributes.ModifyTime is not null)))
		{
			throw Unsupported("Version 3 sets the two ids only together, and the two times only together.");
		}

		uint access = 0;
		uint modify = 0;

		if (times)
		{
			times = TrySeconds(attributes.AccessTime!.Value, out access) & TrySeconds(attributes.ModifyTime!.Value, out modify);

			if (asked && !times)
			{
				throw Unsupported("Version 3 has no time before 1970 or after early 2106.");
			}
		}

		writer.WriteUInt32((attributes.Size is null ? 0 : SIZE)
			| (identifiers ? IDENTIFIERS : 0)
			| (attributes.Permissions is null ? 0 : PERMISSIONS)
			| (times ? TIMES : 0)
			| (attributes.ExtendedAttributes.Count == 0 ? 0 : EXTENDED));

		if (attributes.Size is ulong size)
		{
			writer.WriteUInt64(size);
		}

		if (identifiers)
		{
			writer.WriteUInt32(attributes.UserId!.Value);
			writer.WriteUInt32(attributes.GroupId!.Value);
		}

		if (attributes.Permissions is uint permissions)
		{
			writer.WriteUInt32((permissions & TYPE_MASK) != 0 ? permissions : permissions | BitsOf(attributes.Type));
		}

		if (times)
		{
			writer.WriteUInt32(access);
			writer.WriteUInt32(modify);
		}

		if (attributes.ExtendedAttributes.Count > 0)
		{
			writer.WriteUInt32((uint)attributes.ExtendedAttributes.Count);

			foreach (SshSftpExtendedAttribute extended in attributes.ExtendedAttributes)
			{
				SshSftpText.Write(ref writer, extended.Name);
				writer.WriteString(extended.Value.Span);
			}
		}
	}

	private static SshSftpException Bad(string message) => new(message) { Status = SshSftpStatusCode.BadMessage };

	private static SshSftpException Unsupported(string message) => new(message) { Status = SshSftpStatusCode.OperationUnsupported };

	// The fields of later versions.
	private static bool SaysMore(SshSftpAttributes attributes) => attributes.AllocationSize is not null || attributes.Owner is not null
		|| attributes.Group is not null || attributes.CreateTime is not null || attributes.ChangeTime is not null
		|| attributes.AttributeBits is not null || attributes.ValidAttributeBits is not null || attributes.TextHint is not null
		|| attributes.MimeType is not null || attributes.LinkCount is not null || attributes.UntranslatedName is not null
		|| attributes.AccessControlList is not null;

	private static bool TrySeconds(DateTimeOffset time, out uint seconds)
	{
		long since = time.ToUnixTimeSeconds();
		seconds = unchecked((uint)since);

		return since is >= 0 and <= uint.MaxValue;
	}

	private static List<SshSftpExtendedAttribute> ReadExtended(ref SshDataReader reader, ReadOnlyMemory<byte> packet)
	{
		uint count = reader.ReadUInt32();

		// Each pair has at least the two lengths.
		if (count > reader.Remaining / (2 * sizeof(uint)))
		{
			throw Bad("A packet cannot hold as many attributes as it says.");
		}

		List<SshSftpExtendedAttribute> pairs = new((int)count);

		for (uint i = 0; i < count; i++)
		{
			string name = reader.ReadText();
			int length = reader.ReadString().Length;
			pairs.Add(new SshSftpExtendedAttribute(name, packet.Slice(packet.Length - reader.Remaining - length, length)));
		}

		return pairs;
	}

	private static SshSftpFileType? TypeOf(uint mode) => (mode & TYPE_MASK) switch
	{
		0 => null,
		REGULAR => SshSftpFileType.Regular,
		DIRECTORY => SshSftpFileType.Directory,
		SYMBOLIC_LINK => SshSftpFileType.SymbolicLink,
		SOCKET => SshSftpFileType.Socket,
		CHARACTER_DEVICE => SshSftpFileType.CharacterDevice,
		BLOCK_DEVICE => SshSftpFileType.BlockDevice,
		FIFO => SshSftpFileType.Fifo,
		_ => SshSftpFileType.Unknown,
	};

	private static uint BitsOf(SshSftpFileType? type) => type switch
	{
		SshSftpFileType.Regular => REGULAR,
		SshSftpFileType.Directory => DIRECTORY,
		SshSftpFileType.SymbolicLink => SYMBOLIC_LINK,
		SshSftpFileType.Socket => SOCKET,
		SshSftpFileType.CharacterDevice => CHARACTER_DEVICE,
		SshSftpFileType.BlockDevice => BLOCK_DEVICE,
		SshSftpFileType.Fifo => FIFO,
		_ => 0,
	};
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Ssh.Sftp.Protocol;

/// <summary>The <c>ATTRS</c> structure of versions 4 to 6.</summary>
/// <remarks>
/// <para>
/// Version 5 adds the attribute bits and more file types; version 6 adds further fields. A flag or a field of a later
/// version than the one in use is neither written nor accepted.
/// </para>
/// <para>
/// Version 4 is that of revision 04. Revision 03 also calls itself version 4, with times of 32 bits and no nanoseconds,
/// and nothing on the wire tells the two apart: a peer built from revision 03 does not interoperate.
/// </para>
/// <para>
/// Where the drafts leave a question open: PERMISSIONS is 0x4, as in revisions 03 and 05, since revision 04 prints the
/// value of ACL for it. A time outside the years 1 to 9999 is read as the nearest one that can be held. An empty owner
/// or group is one that is not given.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-04 section 5; draft-ietf-secsh-filexfer-05 section 5;
/// draft-ietf-secsh-filexfer-13 section 7.
/// </para>
/// </remarks>
internal static class SshSftpVersion4Attributes
{
	private const uint SIZE = 0x1;
	// Gap SFT-G2.
	private const uint PERMISSIONS = 0x4;
	private const uint ACCESS_TIME = 0x8;
	private const uint CREATE_TIME = 0x10;
	private const uint MODIFY_TIME = 0x20;
	private const uint ACL = 0x40;
	private const uint OWNER_GROUP = 0x80;
	private const uint SUBSECOND_TIMES = 0x100;
	private const uint BITS = 0x200;
	private const uint ALLOCATION_SIZE = 0x400;
	private const uint TEXT_HINT = 0x800;
	private const uint MIME_TYPE = 0x1000;
	private const uint LINK_COUNT = 0x2000;
	private const uint UNTRANSLATED_NAME = 0x4000;
	private const uint CHANGE_TIME = 0x8000;
	private const uint EXTENDED = 0x8000_0000;

	private const uint VERSION_4_FLAGS = SIZE | PERMISSIONS | ACCESS_TIME | CREATE_TIME | MODIFY_TIME | ACL | OWNER_GROUP | SUBSECOND_TIMES | EXTENDED;
	private const uint VERSION_5_FLAGS = VERSION_4_FLAGS | BITS;
	private const uint VERSION_6_FLAGS = VERSION_5_FLAGS | ALLOCATION_SIZE | TEXT_HINT | MIME_TYPE | LINK_COUNT | UNTRANSLATED_NAME | CHANGE_TIME;

	// The permission bits version 5 lists: the three of each of owner, group and others, set-id and sticky.
	private const uint PERMISSION_BITS = 0xFFF;

	private const SshSftpAttributeBits DEFINED_BITS = (SshSftpAttributeBits)0xFFF;

	// Version 5 ends at SYNC; the bit for a name that could not be translated is of version 6.
	private const uint VERSION_5_BITS = 0x7FF;

	private const uint NANOSECONDS_PER_SECOND = 1_000_000_000;

	/// <summary>Gets the attribute flags of a version.</summary>
	public static uint Flags(int version) => version switch
	{
		4 => VERSION_4_FLAGS,
		5 => VERSION_5_FLAGS,
		_ => VERSION_6_FLAGS,
	};

	public static SshSftpAttributes Read(ref SshDataReader reader, ReadOnlyMemory<byte> packet, int version)
	{
		uint flags = reader.ReadUInt32();

		if ((flags & ~Flags(version)) != 0)
		{
			throw SshSftpCodec.Bad("An attribute flag is not one of the version.");
		}

		bool Has(uint flag) => (flags & flag) != 0;

		byte type = reader.ReadByte();
		ulong? size = Has(SIZE) ? reader.ReadUInt64() : null;
		ulong? allocation = Has(ALLOCATION_SIZE) ? reader.ReadUInt64() : null;
		string? owner = null;
		string? group = null;

		if (Has(OWNER_GROUP))
		{
			owner = Given(reader.ReadText());
			group = Given(reader.ReadText());
		}

		uint? permissions = Has(PERMISSIONS) ? reader.ReadUInt32() : null;
		bool fraction = Has(SUBSECOND_TIMES);
		DateTimeOffset? accessTime = Has(ACCESS_TIME) ? ReadTime(ref reader, fraction) : null;
		DateTimeOffset? createTime = Has(CREATE_TIME) ? ReadTime(ref reader, fraction) : null;
		DateTimeOffset? modifyTime = Has(MODIFY_TIME) ? ReadTime(ref reader, fraction) : null;
		DateTimeOffset? changeTime = Has(CHANGE_TIME) ? ReadTime(ref reader, fraction) : null;
		SshSftpAccessControlList? list = Has(ACL) ? ReadList(reader.ReadString(), version) : null;
		SshSftpAttributeBits? bits = null;
		SshSftpAttributeBits? valid = null;

		if (Has(BITS))
		{
			bits = (SshSftpAttributeBits)reader.ReadUInt32();
			valid = version >= 6 ? (SshSftpAttributeBits)reader.ReadUInt32() : null;
		}

		byte? hint = Has(TEXT_HINT) ? reader.ReadByte() : null;
		string? mimeType = Has(MIME_TYPE) ? reader.ReadText() : null;
		uint? links = Has(LINK_COUNT) ? reader.ReadUInt32() : null;
		ReadOnlyMemory<byte>? untranslated = null;

		// A conditional expression would turn a missing name into an empty one.
		if (Has(UNTRANSLATED_NAME))
		{
			untranslated = SshSftpCodec.ReadBytes(ref reader, packet);
		}

		return new SshSftpAttributes
		{
			Type = TypeOf(type, version),
			Size = size,
			AllocationSize = allocation,
			Owner = owner,
			Group = group,
			Permissions = permissions,
			AccessTime = accessTime,
			CreateTime = createTime,
			ModifyTime = modifyTime,
			ChangeTime = changeTime,
			AccessControlList = list,
			AttributeBits = bits,
			ValidAttributeBits = valid,
			TextHint = hint is <= (byte)SshSftpTextHint.GuessedBinary ? (SshSftpTextHint)hint.Value : null,
			MimeType = mimeType,
			LinkCount = links,
			UntranslatedName = untranslated,
			ExtendedAttributes = Has(EXTENDED) ? SshSftpExtendedAttributes.Read(ref reader, packet) : [],
		};
	}

	/// <summary>Writes the structure.</summary>
	/// <param name="writer">Where it goes.</param>
	/// <param name="attributes">The attributes.</param>
	/// <param name="version">The version, from 4.</param>
	/// <param name="asked">
	/// Whether a request asks for them to be set; what the version cannot carry then fails, and is left out otherwise.
	/// </param>
	/// <param name="type">The type written when the attributes name none; the field is always there.</param>
	public static void Write(ref SshDataWriter writer, SshSftpAttributes attributes, int version, bool asked, SshSftpFileType type)
	{
		ArgumentNullException.ThrowIfNull(attributes);

		if (asked)
		{
			Refuse(attributes, version);
		}

		// The name before translation goes out only with the bit that says the translation failed.
		if (version >= 6 && attributes.UntranslatedName is not null)
		{
			attributes = attributes with
			{
				AttributeBits = (attributes.AttributeBits ?? SshSftpAttributeBits.None) | SshSftpAttributeBits.TranslationError,
				ValidAttributeBits = (attributes.ValidAttributeBits ?? (attributes.AttributeBits is null ? SshSftpAttributeBits.None : DEFINED_BITS))
					| SshSftpAttributeBits.TranslationError,
			};
		}

		uint flags = Present(attributes) & Flags(version);
		bool Has(uint flag) => (flags & flag) != 0;

		writer.WriteUInt32(flags);
		writer.WriteByte(CodeOf(attributes.Type ?? type, version));

		if (Has(SIZE))
		{
			writer.WriteUInt64(attributes.Size!.Value);
		}

		if (Has(ALLOCATION_SIZE))
		{
			writer.WriteUInt64(attributes.AllocationSize!.Value);
		}

		if (Has(OWNER_GROUP))
		{
			SshSftpText.Write(ref writer, attributes.Owner ?? string.Empty);
			SshSftpText.Write(ref writer, attributes.Group ?? string.Empty);
		}

		if (Has(PERMISSIONS))
		{
			writer.WriteUInt32(version >= 5 ? attributes.Permissions!.Value & PERMISSION_BITS : attributes.Permissions!.Value);
		}

		foreach ((uint flag, DateTimeOffset? time) in (ReadOnlySpan<(uint, DateTimeOffset?)>)[
			(ACCESS_TIME, attributes.AccessTime), (CREATE_TIME, attributes.CreateTime),
			(MODIFY_TIME, attributes.ModifyTime), (CHANGE_TIME, attributes.ChangeTime)])
		{
			if (Has(flag))
			{
				WriteTime(ref writer, time!.Value, Has(SUBSECOND_TIMES));
			}
		}

		if (Has(ACL))
		{
			WriteList(ref writer, attributes.AccessControlList!, version);
		}

		if (Has(BITS))
		{
			uint bits = (uint)(attributes.AttributeBits ?? SshSftpAttributeBits.None);
			writer.WriteUInt32(version >= 6 ? bits : bits & VERSION_5_BITS);

			if (version >= 6)
			{
				writer.WriteUInt32((uint)(attributes.ValidAttributeBits ?? DEFINED_BITS));
			}
		}

		if (Has(TEXT_HINT))
		{
			writer.WriteByte((byte)attributes.TextHint!.Value);
		}

		if (Has(MIME_TYPE))
		{
			SshSftpText.Write(ref writer, attributes.MimeType!);
		}

		if (Has(LINK_COUNT))
		{
			writer.WriteUInt32(attributes.LinkCount!.Value);
		}

		if (Has(UNTRANSLATED_NAME))
		{
			writer.WriteString(attributes.UntranslatedName!.Value.Span);
		}

		if (Has(EXTENDED))
		{
			SshSftpExtendedAttributes.Write(ref writer, attributes.ExtendedAttributes);
		}
	}

	private static uint Present(SshSftpAttributes attributes)
	{
		bool fraction = HasFraction(attributes.AccessTime) || HasFraction(attributes.CreateTime)
			|| HasFraction(attributes.ModifyTime) || HasFraction(attributes.ChangeTime);

		return (attributes.Size is null ? 0 : SIZE)
			| (attributes.AllocationSize is null ? 0 : ALLOCATION_SIZE)
			| (attributes.Owner is null && attributes.Group is null ? 0 : OWNER_GROUP)
			| (attributes.Permissions is null ? 0 : PERMISSIONS)
			| (attributes.AccessTime is null ? 0 : ACCESS_TIME)
			| (attributes.CreateTime is null ? 0 : CREATE_TIME)
			| (attributes.ModifyTime is null ? 0 : MODIFY_TIME)
			| (attributes.ChangeTime is null ? 0 : CHANGE_TIME)
			| (fraction ? SUBSECOND_TIMES : 0)
			| (attributes.AccessControlList is null ? 0 : ACL)
			| (attributes.AttributeBits is null && attributes.ValidAttributeBits is null ? 0 : BITS)
			| (attributes.TextHint is null ? 0 : TEXT_HINT)
			| (attributes.MimeType is null ? 0 : MIME_TYPE)
			| (attributes.LinkCount is null ? 0 : LINK_COUNT)
			| (attributes.UntranslatedName is null ? 0 : UNTRANSLATED_NAME)
			| (attributes.ExtendedAttributes.Count == 0 ? 0 : EXTENDED);
	}

	private static void Refuse(SshSftpAttributes attributes, int version)
	{
		if (attributes.UserId is not null || attributes.GroupId is not null)
		{
			throw SshSftpCodec.Unsupported("From version 4 owners and groups are named, not numbered.");
		}

		if (attributes.TextHint is not null || attributes.LinkCount is not null || attributes.UntranslatedName is not null)
		{
			throw SshSftpCodec.Unsupported("A text hint, a link count and an untranslated name cannot be set.");
		}

		if (version < 6 && (attributes.AllocationSize is not null || attributes.ChangeTime is not null
			|| attributes.ValidAttributeBits is not null || attributes.MimeType is not null
			|| (version < 5 && (attributes.AttributeBits is not null || attributes.Owner is null != attributes.Group is null))))
		{
			throw SshSftpCodec.Unsupported($"Version {version} cannot set every attribute that is asked for.");
		}
	}

	private static string? Given(string name) => name.Length == 0 ? null : name;

	private static bool HasFraction(DateTimeOffset? time) => time is DateTimeOffset at && at.UtcTicks % TimeSpan.TicksPerSecond != 0;

	private static DateTimeOffset ReadTime(ref SshDataReader reader, bool fraction)
	{
		long seconds = unchecked((long)reader.ReadUInt64());
		uint nanoseconds = fraction ? reader.ReadUInt32() : 0;

		if (nanoseconds >= NANOSECONDS_PER_SECOND)
		{
			throw SshSftpCodec.Bad("A time has more nanoseconds than a second.");
		}

		long first = DateTimeOffset.MinValue.ToUnixTimeSeconds();
		long last = DateTimeOffset.MaxValue.ToUnixTimeSeconds();

		return DateTimeOffset.FromUnixTimeSeconds(Math.Clamp(seconds, first, last))
			.AddTicks(nanoseconds / TimeSpan.NanosecondsPerTick);
	}

	private static void WriteTime(ref SshDataWriter writer, DateTimeOffset time, bool fraction)
	{
		writer.WriteUInt64(unchecked((ulong)time.ToUnixTimeSeconds()));

		if (fraction)
		{
			writer.WriteUInt32((uint)(time.UtcTicks % TimeSpan.TicksPerSecond * TimeSpan.NanosecondsPerTick));
		}
	}

	// Types 6 to 9 came with version 5; a code that is not one of the version says nothing.
	private static SshSftpFileType TypeOf(byte code, int version)
	{
		SshSftpFileType last = version == 4 ? SshSftpFileType.Unknown : SshSftpFileType.Fifo;

		return code >= (byte)SshSftpFileType.Regular && code <= (byte)last ? (SshSftpFileType)code : SshSftpFileType.Unknown;
	}

	// What version 4 has no code for is one of the special files.
	private static byte CodeOf(SshSftpFileType type, int version) =>
		(byte)(version == 4 && type > SshSftpFileType.Unknown ? SshSftpFileType.Special : type);

	private static SshSftpAccessControlList ReadList(ReadOnlySpan<byte> data, int version)
	{
		SshDataReader reader = new(data);
		uint flags = version >= 6 ? reader.ReadUInt32() : 0;
		uint count = reader.ReadUInt32();

		// An entry has at least its three numbers and the length of who it is for.
		if (count > reader.Remaining / (4 * sizeof(uint)))
		{
			throw SshSftpCodec.Bad("An access control list cannot hold as many entries as it says.");
		}

		List<SshSftpAccessControlEntry> entries = new((int)count);

		for (uint i = 0; i < count; i++)
		{
			entries.Add(new SshSftpAccessControlEntry(reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadText()));
		}

		return reader.Remaining == 0 || version >= 6
			? new SshSftpAccessControlList { Flags = flags, Entries = entries }
			: throw SshSftpCodec.Bad("An access control list holds more than its entries.");
	}

	private static void WriteList(ref SshDataWriter writer, SshSftpAccessControlList list, int version)
	{
		ArrayBufferWriter<byte> data = new();
		SshDataWriter inner = new(data);

		if (version >= 6)
		{
			inner.WriteUInt32(list.Flags);
		}

		inner.WriteUInt32((uint)list.Entries.Count);

		foreach (SshSftpAccessControlEntry entry in list.Entries)
		{
			inner.WriteUInt32(entry.Type);
			inner.WriteUInt32(entry.Flags);
			inner.WriteUInt32(entry.Mask);
			SshSftpText.Write(ref inner, entry.Who);
		}

		writer.WriteString(data.WrittenSpan);
	}
}

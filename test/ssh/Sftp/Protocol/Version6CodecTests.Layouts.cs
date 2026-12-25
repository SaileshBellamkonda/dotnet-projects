// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Protocol.Tests;

// Specification: draft-ietf-secsh-filexfer-04 sections 5 to 7; draft-ietf-secsh-filexfer-05 sections 5 to 7;
// draft-ietf-secsh-filexfer-13 sections 7 to 9. The packets of each version, against bytes written apart from the codec.
public sealed partial class Version6CodecTests
{
	private const long SECONDS = 1_000_000_000;
	private const uint NANOSECONDS = 500;

	private static readonly byte[] Handle = [0, 1, 0xFF, 0x80];
	private static readonly byte[] Content = [9, 8, 7];

	public static TheoryData<string, int> PacketNames()
	{
		TheoryData<string, int> names = [];

		for (int version = 4; version <= 6; version++)
		{
			foreach (string name in Packets(version).Keys)
			{
				names.Add(name, version);
			}
		}

		return names;
	}

	[Theory]
	[MemberData(nameof(PacketNames))]
	[Trait("Case", "TC-SFTP6-001")]
	public void EveryPacket_IsWrittenAndReadAsTheLayoutOfItsVersionSays(string name, int version)
	{
		(SshSftpMessage message, byte[] layout, _) = Packets(version)[name];

		Assert.Equal(layout, SshSftpCodec.Encode(message, version).ToArray());

		SshSftpMessage read = SshSftpCodec.Decode(layout, version);

		Assert.IsType(message.GetType(), read);
		Assert.Equal(layout, SshSftpCodec.Encode(read, version).ToArray());
	}

	private static PeerDataWriter Packet(byte type) => new PeerDataWriter().WriteByte(type).WriteUInt32(1);

	private static DateTimeOffset Time => DateTimeOffset.FromUnixTimeSeconds(SECONDS).AddTicks(NANOSECONDS / 100);

	// Every field the version has, and the bytes the drafts give them.
	private static SshSftpAttributes Everything(int version) => new()
	{
		Type = SshSftpFileType.Regular,
		Size = 0x1_0000_0001,
		AllocationSize = version >= 6 ? 4096UL : null,
		Owner = "owner@example.com",
		Group = "group@example.com",
		Permissions = 0x9A4,
		AccessTime = Time,
		CreateTime = DateTimeOffset.FromUnixTimeSeconds(-5),
		ModifyTime = Time.AddSeconds(1),
		ChangeTime = version >= 6 ? Time.AddSeconds(2) : null,
		AccessControlList = new SshSftpAccessControlList
		{
			Flags = version >= 6 ? 3U : 0U,
			Entries = [new SshSftpAccessControlEntry(1, 2, 4, "who@example.com")],
		},
		AttributeBits = version switch
		{
			4 => null,
			5 => SshSftpAttributeBits.Hidden,
			_ => SshSftpAttributeBits.Hidden | SshSftpAttributeBits.TranslationError,
		},
		ValidAttributeBits = version >= 6
			? SshSftpAttributeBits.Hidden | SshSftpAttributeBits.System | SshSftpAttributeBits.TranslationError
			: null,
		TextHint = version >= 6 ? SshSftpTextHint.KnownBinary : null,
		MimeType = version >= 6 ? "text/plain" : null,
		LinkCount = version >= 6 ? 2U : null,
		UntranslatedName = version >= 6 ? Content : null,
		ExtendedAttributes = [new SshSftpExtendedAttribute("a@example.com", Content)],
	};

	private static PeerDataWriter WriteEverything(PeerDataWriter writer, int version)
	{
		writer.WriteUInt32(version switch { 4 => 0x800001FDU, 5 => 0x800003FDU, _ => 0x8000FFFDU }).WriteByte(REGULAR)
			.WriteUInt64(0x1_0000_0001);

		if (version >= 6)
		{
			writer.WriteUInt64(4096);
		}

		writer.WriteString("owner@example.com").WriteString("group@example.com").WriteUInt32(0x9A4)
			.WriteUInt64(SECONDS).WriteUInt32(NANOSECONDS)
			.WriteUInt64(unchecked((ulong)-5L)).WriteUInt32(0)
			.WriteUInt64(SECONDS + 1).WriteUInt32(NANOSECONDS);

		if (version >= 6)
		{
			writer.WriteUInt64(SECONDS + 2).WriteUInt32(NANOSECONDS);
		}

		PeerDataWriter list = new();

		if (version >= 6)
		{
			list.WriteUInt32(3);
		}

		writer.WriteString(list.WriteUInt32(1).WriteUInt32(1).WriteUInt32(2).WriteUInt32(4).WriteString("who@example.com").ToArray());

		if (version >= 5)
		{
			writer.WriteUInt32(version == 5 ? 0x4U : 0x804U);
		}

		if (version >= 6)
		{
			writer.WriteUInt32(0x806).WriteByte(2).WriteString("text/plain").WriteUInt32(2).WriteString(Content);
		}

		return writer.WriteUInt32(1).WriteString("a@example.com").WriteString(Content);
	}

	// The third value says that the packet ends in a part that may be left out, so that cutting it is no fault.
	private static Dictionary<string, (SshSftpMessage Message, byte[] Layout, bool OpenEnded)> Packets(int version)
	{
		uint wanted = version switch { 4 => 0x800001FDU, 5 => 0x800003FDU, _ => 0x8000FFFDU };
		SshSftpAttributes none = new() { Type = SshSftpFileType.Unknown };
		SshSftpAttributes everything = Everything(version);
		Dictionary<string, (SshSftpMessage, byte[], bool)> packets = new(StringComparer.Ordinal)
		{
			["fstat"] = (new SshSftpHandleMessage(1, SshSftpPacketTypes.FSTAT, Handle),
				Packet(SshSftpPacketTypes.FSTAT).WriteString(Handle).WriteUInt32(wanted).ToArray(), false),
			["stat"] = (new SshSftpPathMessage(1, SshSftpPacketTypes.STAT, "a"),
				Packet(SshSftpPacketTypes.STAT).WriteString("a").WriteUInt32(wanted).ToArray(), false),
			["lstat"] = (new SshSftpPathMessage(1, SshSftpPacketTypes.LSTAT, "a"),
				Packet(SshSftpPacketTypes.LSTAT).WriteString("a").WriteUInt32(wanted).ToArray(), false),
			["mkdir"] = (new SshSftpPathAttributesMessage(1, SshSftpPacketTypes.MKDIR, "d", new SshSftpAttributes()),
				Packet(SshSftpPacketTypes.MKDIR).WriteString("d").WriteUInt32(0).WriteByte(2).ToArray(), false),
			["setstat"] = (new SshSftpPathAttributesMessage(1, SshSftpPacketTypes.SETSTAT, "d", new SshSftpAttributes { Size = 5 }),
				Packet(SshSftpPacketTypes.SETSTAT).WriteString("d").WriteUInt32(1).WriteByte(5).WriteUInt64(5).ToArray(), false),
			["rename"] = (
				new SshSftpRenameMessage(1, "a", "b", version >= 5 ? SshSftpRenameOptions.Overwrite | SshSftpRenameOptions.Native : SshSftpRenameOptions.None),
				version >= 5
					? Packet(SshSftpPacketTypes.RENAME).WriteString("a").WriteString("b").WriteUInt32(5).ToArray()
					: Packet(SshSftpPacketTypes.RENAME).WriteString("a").WriteString("b").ToArray(),
				false),
			["status"] = (new SshSftpStatusMessage(1, SshSftpStatusCode.NoMedia, "m"),
				Packet(SshSftpPacketTypes.STATUS).WriteUInt32(13).WriteString("m").WriteString(string.Empty).ToArray(), false),
			["attrs"] = (new SshSftpAttributesMessage(1, everything), WriteEverything(Packet(SshSftpPacketTypes.ATTRS), version).ToArray(), false),
			["no attributes"] = (new SshSftpAttributesMessage(1, none), Packet(SshSftpPacketTypes.ATTRS).WriteUInt32(0).WriteByte(5).ToArray(), false),
			["name"] = (new SshSftpNameMessage(1, [new SshSftpEntry("n", everything), new SshSftpEntry("m", none)], EndOfList: false),
				WriteEverything(Packet(SshSftpPacketTypes.NAME).WriteUInt32(2).WriteString("n"), version).WriteString("m").WriteUInt32(0).WriteByte(5).ToArray(),
				false),
			["data"] = (new SshSftpDataMessage(1, Content, EndOfFile: false), Packet(SshSftpPacketTypes.DATA).WriteString(Content).ToArray(), false),
			["handle"] = (new SshSftpHandleReplyMessage(1, Handle), Packet(SshSftpPacketTypes.HANDLE).WriteString(Handle).ToArray(), false),
		};

		AddOpens(packets, version);
		AddNewPackets(packets, version);

		return packets;
	}

	private static void AddOpens(Dictionary<string, (SshSftpMessage, byte[], bool)> packets, int version)
	{
		SshSftpOpenRequest read = new()
		{
			Access = SshSftpAccessModes.Read,
			Disposition = SshSftpOpenDisposition.OpenExisting,
			Options = SshSftpOpenOptions.Text,
		};
		SshSftpOpenRequest replace = new() { Access = SshSftpAccessModes.Write, Disposition = SshSftpOpenDisposition.CreateOrTruncate };
		PeerDataWriter Open() => Packet(SshSftpPacketTypes.OPEN).WriteString("f");

		// Version 3 and 4 have one word of flags; later the access is in the mask of NFS version 4 and the disposition a number.
		packets["open text"] = (new SshSftpOpenMessage(1, "f", read), version == 4
			? Open().WriteUInt32(0x41).WriteUInt32(0).WriteByte(REGULAR).ToArray()
			: Open().WriteUInt32(0x81).WriteUInt32(0x22).WriteUInt32(0).WriteByte(REGULAR).ToArray(), false);
		packets["open to replace"] = (new SshSftpOpenMessage(1, "f", replace), version == 4
			? Open().WriteUInt32(0x1A).WriteUInt32(0).WriteByte(REGULAR).ToArray()
			: Open().WriteUInt32(0x102).WriteUInt32(0x1).WriteUInt32(0).WriteByte(REGULAR).ToArray(), false);
	}

	private static void AddNewPackets(Dictionary<string, (SshSftpMessage, byte[], bool)> packets, int version)
	{
		if (version < 6)
		{
			packets["symlink"] = (new SshSftpLinkMessage(1, "l", "t", Symbolic: true),
				Packet(SshSftpPacketTypes.SYMLINK).WriteString("l").WriteString("t").ToArray(), false);
		}

		if (version == 5)
		{
			SshSftpOpenRequest locked = new()
			{
				Access = SshSftpAccessModes.Write,
				Disposition = SshSftpOpenDisposition.TruncateExisting,
				Options = SshSftpOpenOptions.AtomicAppend | SshSftpOpenOptions.BlockWrite,
			};
			packets["open locked"] = (new SshSftpOpenMessage(1, "f", locked), Packet(SshSftpPacketTypes.OPEN).WriteString("f")
				.WriteUInt32(0x106).WriteUInt32(0x94).WriteUInt32(0).WriteByte(REGULAR).ToArray(), false);
		}

		if (version == 6)
		{
			packets["symlink"] = (new SshSftpLinkMessage(1, "l", "t", Symbolic: true),
				Packet(SshSftpPacketTypes.LINK).WriteString("l").WriteString("t").WriteByte(1).ToArray(), false);
			packets["hard link"] = (new SshSftpLinkMessage(1, "l", "t", Symbolic: false),
				Packet(SshSftpPacketTypes.LINK).WriteString("l").WriteString("t").WriteByte(0).ToArray(), false);
			packets["block"] = (new SshSftpLockMessage(1, Handle, 2, 3, SshSftpLockModes.Write | SshSftpLockModes.Advisory),
				Packet(SshSftpPacketTypes.BLOCK).WriteString(Handle).WriteUInt64(2).WriteUInt64(3).WriteUInt32(0x280).ToArray(), false);
			packets["unblock"] = (new SshSftpLockMessage(1, Handle, 2, 3, SshSftpLockModes.None),
				Packet(SshSftpPacketTypes.UNBLOCK).WriteString(Handle).WriteUInt64(2).WriteUInt64(3).ToArray(), false);
			packets["realpath checked"] = (
				new SshSftpPathMessage(1, SshSftpPacketTypes.REALPATH, "a") { RealPathControl = 2, ComposePaths = ["b", "c"] },
				Packet(SshSftpPacketTypes.REALPATH).WriteString("a").WriteByte(2).WriteString("b").WriteString("c").ToArray(),
				true);
			packets["last data"] = (new SshSftpDataMessage(1, Content, EndOfFile: true),
				Packet(SshSftpPacketTypes.DATA).WriteString(Content).WriteByte(1).ToArray(), true);
			packets["last names"] = (new SshSftpNameMessage(1, [], EndOfList: true),
				Packet(SshSftpPacketTypes.NAME).WriteUInt32(0).WriteByte(1).ToArray(), true);
		}
	}
}

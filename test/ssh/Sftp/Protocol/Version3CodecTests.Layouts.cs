// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Protocol.Tests;

// Specification: draft-ietf-secsh-filexfer-02 sections 5 to 8. Every packet, against bytes written apart from the codec.
public sealed partial class Version3CodecTests
{
	private static readonly byte[] Handle = [0, 1, 0xFF, 0x80];
	private static readonly byte[] Content = [9, 8, 7];

	public static TheoryData<string> PacketNames => [.. Packets().Keys];

	[Theory]
	[MemberData(nameof(PacketNames))]
	[Trait("Case", "TC-SFTP3-008")]
	public void EveryPacket_IsWrittenAndReadAsItsLayoutSays(string name)
	{
		(SshSftpMessage message, byte[] layout) = Packets()[name];

		Assert.Equal(layout, SshSftpCodec.Encode(message, VERSION).ToArray());

		SshSftpMessage read = SshSftpCodec.Decode(layout, VERSION);

		Assert.IsType(message.GetType(), read);
		Assert.Equal(layout, SshSftpCodec.Encode(read, VERSION).ToArray());
	}

	private static Dictionary<string, (SshSftpMessage Message, byte[] Layout)> Packets()
	{
		SshSftpAttributes all = new()
		{
			Size = 0x1_0000_0001,
			UserId = 1000,
			GroupId = 100,
			Permissions = 0x81A4,
			AccessTime = DateTimeOffset.FromUnixTimeSeconds(10),
			ModifyTime = DateTimeOffset.FromUnixTimeSeconds(uint.MaxValue),
			ExtendedAttributes = [new SshSftpExtendedAttribute("a@example.com", Content)],
		};

		static PeerDataWriter All(PeerDataWriter writer) => writer.WriteUInt32(0x8000000F).WriteUInt64(0x1_0000_0001)
			.WriteUInt32(1000).WriteUInt32(100).WriteUInt32(0x81A4).WriteUInt32(10).WriteUInt32(uint.MaxValue)
			.WriteUInt32(1).WriteString("a@example.com").WriteString(Content);

		static PeerDataWriter Packet(byte type, uint id = 0xFEDCBA98) => new PeerDataWriter().WriteByte(type).WriteUInt32(id);

		const uint ID = 0xFEDCBA98;
		Dictionary<string, (SshSftpMessage, byte[])> packets = new(StringComparer.Ordinal)
		{
			["init"] = (new SshSftpInitMessage(3, []), Packet(SshSftpPacketTypes.INIT, 3).ToArray()),
			["version"] = (
				new SshSftpVersionMessage(3, [new SshSftpExtension("a@example.com", Content), new SshSftpExtension("b", default)]),
				Packet(SshSftpPacketTypes.VERSION, 3).WriteString("a@example.com").WriteString(Content).WriteString("b").WriteString([]).ToArray()),
			["close"] = (new SshSftpHandleMessage(ID, SshSftpPacketTypes.CLOSE, Handle), Packet(SshSftpPacketTypes.CLOSE).WriteString(Handle).ToArray()),
			["fstat"] = (new SshSftpHandleMessage(ID, SshSftpPacketTypes.FSTAT, Handle), Packet(SshSftpPacketTypes.FSTAT).WriteString(Handle).ToArray()),
			["readdir"] = (new SshSftpHandleMessage(ID, SshSftpPacketTypes.READDIR, Handle), Packet(SshSftpPacketTypes.READDIR).WriteString(Handle).ToArray()),
			["read"] = (new SshSftpReadMessage(ID, Handle, ulong.MaxValue, uint.MaxValue),
				Packet(SshSftpPacketTypes.READ).WriteString(Handle).WriteUInt64(ulong.MaxValue).WriteUInt32(uint.MaxValue).ToArray()),
			["write"] = (new SshSftpWriteMessage(ID, Handle, 5, Content),
				Packet(SshSftpPacketTypes.WRITE).WriteString(Handle).WriteUInt64(5).WriteString(Content).ToArray()),
			["setstat"] = (new SshSftpPathAttributesMessage(ID, SshSftpPacketTypes.SETSTAT, "d/é", all),
				All(Packet(SshSftpPacketTypes.SETSTAT).WriteString("d/é")).ToArray()),
			["mkdir"] = (new SshSftpPathAttributesMessage(ID, SshSftpPacketTypes.MKDIR, "d", new SshSftpAttributes()),
				Packet(SshSftpPacketTypes.MKDIR).WriteString("d").WriteUInt32(0).ToArray()),
			["fsetstat"] = (new SshSftpHandleAttributesMessage(ID, Handle, new SshSftpAttributes { Size = 0 }),
				Packet(SshSftpPacketTypes.FSETSTAT).WriteString(Handle).WriteUInt32(0x1).WriteUInt64(0).ToArray()),
			["rename"] = (new SshSftpRenameMessage(ID, "old", "new", SshSftpRenameOptions.None),
				Packet(SshSftpPacketTypes.RENAME).WriteString("old").WriteString("new").ToArray()),
			["symlink"] = (new SshSftpLinkMessage(ID, "link", "target", Symbolic: true),
				Packet(SshSftpPacketTypes.SYMLINK).WriteString("link").WriteString("target").ToArray()),
			["extended"] = (new SshSftpExtendedMessage(ID, "a@example.com", Content),
				Packet(SshSftpPacketTypes.EXTENDED).WriteString("a@example.com").WriteRaw(Content).ToArray()),
			["status"] = (new SshSftpStatusMessage(ID, SshSftpStatusCode.NoSuchFile, "gone"),
				Packet(SshSftpPacketTypes.STATUS).WriteUInt32(2).WriteString("gone").WriteString(string.Empty).ToArray()),
			["handle"] = (new SshSftpHandleReplyMessage(ID, Handle), Packet(SshSftpPacketTypes.HANDLE).WriteString(Handle).ToArray()),
			["data"] = (new SshSftpDataMessage(ID, Content, EndOfFile: false), Packet(SshSftpPacketTypes.DATA).WriteString(Content).ToArray()),
			["name"] = (
				new SshSftpNameMessage(ID, [new SshSftpEntry("a", all), new SshSftpEntry("b", new SshSftpAttributes())], EndOfList: false),
				All(Packet(SshSftpPacketTypes.NAME).WriteUInt32(2).WriteString("a").WriteString("a")).WriteString("b").WriteString("b").WriteUInt32(0).ToArray()),
			["attrs"] = (new SshSftpAttributesMessage(ID, all), All(Packet(SshSftpPacketTypes.ATTRS)).ToArray()),
			["extended reply"] = (new SshSftpExtendedReplyMessage(ID, Content), Packet(SshSftpPacketTypes.EXTENDED_REPLY).WriteRaw(Content).ToArray()),
		};

		foreach ((string label, byte type) in (IEnumerable<(string, byte)>)[
			("lstat", SshSftpPacketTypes.LSTAT), ("opendir", SshSftpPacketTypes.OPENDIR), ("remove", SshSftpPacketTypes.REMOVE),
			("rmdir", SshSftpPacketTypes.RMDIR), ("realpath", SshSftpPacketTypes.REALPATH), ("stat", SshSftpPacketTypes.STAT),
			("readlink", SshSftpPacketTypes.READLINK)])
		{
			packets[label] = (new SshSftpPathMessage(ID, type, "p/q"), Packet(type).WriteString("p/q").ToArray());
		}

		foreach ((string label, SshSftpAccessModes access, SshSftpOpenDisposition disposition, SshSftpOpenOptions options, uint flags) in OpenFlags())
		{
			SshSftpOpenRequest request = new() { Access = access, Disposition = disposition, Options = options };
			packets[label] = (new SshSftpOpenMessage(ID, "f", request), Packet(SshSftpPacketTypes.OPEN).WriteString("f").WriteUInt32(flags).WriteUInt32(0).ToArray());
		}

		return packets;
	}

	private static IEnumerable<(string, SshSftpAccessModes, SshSftpOpenDisposition, SshSftpOpenOptions, uint)> OpenFlags() =>
	[
		("open to read", SshSftpAccessModes.Read, SshSftpOpenDisposition.OpenExisting, SshSftpOpenOptions.None, 0x1),
		("open to append", SshSftpAccessModes.Write, SshSftpOpenDisposition.OpenOrCreate, SshSftpOpenOptions.Append, 0xE),
		("open to replace", SshSftpAccessModes.Read | SshSftpAccessModes.Write, SshSftpOpenDisposition.CreateOrTruncate, SshSftpOpenOptions.None, 0x1B),
		("open a new file", SshSftpAccessModes.Write, SshSftpOpenDisposition.CreateNew, SshSftpOpenOptions.None, 0x2A),
	];
}

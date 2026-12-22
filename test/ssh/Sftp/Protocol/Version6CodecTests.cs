// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Protocol.Tests;

/// <summary>
/// The packets of versions 4 to 6, where they differ from version 3.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class Version6CodecTests
{
	private const byte REGULAR = 1;

	private static PeerDataWriter Request(byte type) => new PeerDataWriter().WriteByte(type).WriteUInt32(1);

	[Fact]
	[Trait("Case", "TC-SFTP6-009")]
	public void OverlongUtf8Name_IsABadMessage()
	{
		byte[] packet = Request(SshSftpPacketTypes.OPENDIR).WriteString([0xC0, 0xAF]).ToArray();

		SshSftpException failure = Assert.Throws<SshSftpException>(() => SshSftpCodec.Decode(packet, 4));

		Assert.Equal(SshSftpStatusCode.BadMessage, failure.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-013")]
	public void AttributeFlag2_IsABadMessage()
	{
		byte[] packet = Request(SshSftpPacketTypes.SETSTAT).WriteString("a").WriteUInt32(0x2).WriteByte(REGULAR)
			.WriteUInt32(0).WriteUInt32(0).ToArray();

		SshSftpException failure = Assert.Throws<SshSftpException>(() => SshSftpCodec.Decode(packet, 4));

		Assert.Equal(SshSftpStatusCode.BadMessage, failure.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-014")]
	public void AttributeFlag4_HoldsThePermissions()
	{
		byte[] packet = Request(SshSftpPacketTypes.ATTRS).WriteUInt32(0x4).WriteByte(REGULAR).WriteUInt32(0x1A0).ToArray();

		SshSftpAttributesMessage reply = Assert.IsType<SshSftpAttributesMessage>(SshSftpCodec.Decode(packet, 4));

		Assert.Equal(0x1A0U, reply.Attributes.Permissions);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-030")]
	public void DataAfterAKnownRequest_IsIgnored()
	{
		byte[] packet = Request(SshSftpPacketTypes.STAT).WriteString("a").WriteUInt32(0).WriteUInt64(0x0102030405060708).ToArray();

		SshSftpMessage request = SshSftpCodec.Decode(packet, 6);

		Assert.Equal(1U, Assert.IsAssignableFrom<SshSftpIdentifiedMessage>(request).RequestId);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-032")]
	public void NamesOutsideAscii_GoAndComeBackAsUtf8()
	{
		const string NAME = "r\u00E9sum\u00E9/\u65E5\u672C";

		ReadOnlyMemory<byte> packet = SshSftpCodec.Encode(new SshSftpPathMessage(1, SshSftpPacketTypes.OPENDIR, NAME), 6);

		Assert.Equal(Request(SshSftpPacketTypes.OPENDIR).WriteString(NAME).ToArray(), packet.ToArray());
		Assert.Equal(NAME, Assert.IsType<SshSftpPathMessage>(SshSftpCodec.Decode(packet, 6)).Path);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-040")]
	public void UnknownStatusCode_ReadsAsFailure()
	{
		byte[] packet = Request(SshSftpPacketTypes.STATUS).WriteUInt32(200).WriteString("?").WriteString("").ToArray();

		SshSftpStatusMessage status = Assert.IsType<SshSftpStatusMessage>(SshSftpCodec.Decode(packet, 6));

		Assert.Equal(SshSftpStatusCode.Failure, status.Code);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-043")]
	public void NameEntry_HoldsNoLongname()
	{
		SshSftpNameMessage names = new(1, [new SshSftpEntry("a", new SshSftpAttributes { Type = SshSftpFileType.Regular })], EndOfList: false);

		PeerDataReader packet = new(SshSftpCodec.Encode(names, 6));

		Assert.Equal(SshSftpPacketTypes.NAME, packet.ReadByte());
		Assert.Equal(1U, packet.ReadUInt32());
		Assert.Equal(1U, packet.ReadUInt32());
		Assert.Equal("a", packet.ReadText());
		Assert.Equal(0U, packet.ReadUInt32());
		Assert.Equal(REGULAR, packet.ReadByte());
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-044")]
	public void AclCountBeyondThePacket_IsABadMessage()
	{
		byte[] acl = new PeerDataWriter().WriteUInt32(0).WriteUInt32(1000).ToArray();
		byte[] packet = Request(SshSftpPacketTypes.SETSTAT).WriteString("a").WriteUInt32(0x40).WriteByte(REGULAR)
			.WriteString(acl).ToArray();

		SshSftpException failure = Assert.Throws<SshSftpException>(() => SshSftpCodec.Decode(packet, 6));

		Assert.Equal(SshSftpStatusCode.BadMessage, failure.Status);
	}
}

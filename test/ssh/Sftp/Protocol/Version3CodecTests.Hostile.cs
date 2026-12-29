// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Protocol.Tests;

// Specification: draft-ietf-secsh-filexfer-02 sections 3, 5 and 6. What a hostile peer sends, and what cannot be said.
public sealed partial class Version3CodecTests
{
	[Theory]
	[MemberData(nameof(PacketNames))]
	[Trait("Case", "TC-SFTP3-026")]
	public void PacketCutShortAnywhere_IsABadMessage(string name)
	{
		(SshSftpMessage message, byte[] layout) = Packets()[name];

		// The last field of these is the rest of the packet, and the extensions of a version end where the packet does.
		if (message is SshSftpExtendedMessage or SshSftpExtendedReplyMessage or SshSftpVersionMessage)
		{
			return;
		}

		for (int length = 0; length < layout.Length; length++)
		{
			AssertBad(layout.AsSpan(0, length).ToArray());
		}
	}

	[Theory]
	[MemberData(nameof(PacketNames))]
	[Trait("Case", "TC-SFTP3-026")]
	public void PacketWithAByteTooMany_IsABadMessage(string name)
	{
		(SshSftpMessage message, byte[] layout) = Packets()[name];

		if (message is not (SshSftpExtendedMessage or SshSftpExtendedReplyMessage or SshSftpInitMessage or SshSftpVersionMessage))
		{
			AssertBad([.. layout, 0]);
		}
	}

	// A length or a count far past the packet must fail by the comparison, not by running out of memory.
	[Fact]
	[Trait("Case", "TC-SFTP3-026")]
	public void LengthsAndCountsBeyondThePacket_AreBadMessages()
	{
		static PeerDataWriter Start(byte type) => new PeerDataWriter().WriteByte(type).WriteUInt32(1);

		foreach (uint huge in (uint[])[5, 0x10000, int.MaxValue, uint.MaxValue])
		{
			AssertBad(Start(SshSftpPacketTypes.DATA).WriteUInt32(huge).WriteUInt32(0).ToArray());
			AssertBad(Start(SshSftpPacketTypes.STAT).WriteUInt32(huge).WriteUInt32(0).ToArray());
			AssertBad(Start(SshSftpPacketTypes.NAME).WriteUInt32(huge).WriteUInt32(0).ToArray());
			AssertBad(Start(SshSftpPacketTypes.ATTRS).WriteUInt32(0x80000000).WriteUInt32(huge).WriteUInt32(0).ToArray());
		}
	}

	[Theory]
	[InlineData(256, true)]
	[InlineData(257, false)]
	[Trait("Case", "TC-SFTP3-014")]
	public void HandleOfAReply_IsAtMost256Bytes(int length, bool accepted)
	{
		byte[] packet = new PeerDataWriter().WriteByte(SshSftpPacketTypes.HANDLE).WriteUInt32(1).WriteString(new byte[length]).ToArray();
		SshSftpHandleReplyMessage reply = new(1, new byte[length]);

		if (accepted)
		{
			Assert.Equal(packet, SshSftpCodec.Encode(reply, VERSION).ToArray());
			Assert.Equal(length, Assert.IsType<SshSftpHandleReplyMessage>(SshSftpCodec.Decode(packet, VERSION)).Handle.Length);

			return;
		}

		AssertBad(packet);
		Assert.Throws<ArgumentException>(() => SshSftpCodec.Encode(reply, VERSION));
	}

	[Theory]
	[InlineData(0x40u)]
	[InlineData(0x80000001u)]
	[InlineData(0x10u)]
	[InlineData(0x20u)]
	[InlineData(0x11u)]
	[Trait("Case", "TC-SFTP3-028")]
	public void OpenFlagsThatDoNotGoTogetherOrAreNoFlags_AreABadMessage(uint flags) => AssertBad(
		new PeerDataWriter().WriteByte(SshSftpPacketTypes.OPEN).WriteUInt32(1).WriteString("f").WriteUInt32(flags).WriteUInt32(0).ToArray());

	// Nothing follows the flags, so only the flag itself can be what is refused.
	[Theory]
	[InlineData(0x10u)]
	[InlineData(0x40u)]
	[InlineData(0x40000000u)]
	[Trait("Case", "TC-SFTP3-029")]
	public void AttributeFlagThatVersion3DoesNotHave_IsABadMessage(uint flags) => AssertBad(
		new PeerDataWriter().WriteByte(SshSftpPacketTypes.ATTRS).WriteUInt32(1).WriteUInt32(flags).ToArray());

	[Theory]
	[InlineData(0)]
	[InlineData(21)]
	[InlineData(22)]
	[InlineData(23)]
	[InlineData(25)]
	[InlineData(106)]
	[InlineData(210)]
	[InlineData(255)]
	[Trait("Case", "TC-SFTP3-019")]
	public void PacketTypeThatVersion3DoesNotHave_IsAnUnsupportedOperation(int type)
	{
		byte[] packet = new PeerDataWriter().WriteByte((byte)type).WriteUInt32(1).ToArray();

		SshSftpException failure = Assert.Throws<SshSftpException>(() => SshSftpCodec.Decode(packet, VERSION));

		Assert.Equal(SshSftpStatusCode.OperationUnsupported, failure.Status);
	}

	[Theory]
	[InlineData("path")]
	[InlineData("extension")]
	[Trait("Case", "TC-SFTP3-026")]
	public void NameThatIsNotUtf8_IsABadMessage(string where)
	{
		byte[] bad = [(byte)'a', 0xFF];

		AssertBad(where switch
		{
			"path" => new PeerDataWriter().WriteByte(SshSftpPacketTypes.REMOVE).WriteUInt32(1).WriteString(bad).ToArray(),
			_ => new PeerDataWriter().WriteByte(SshSftpPacketTypes.VERSION).WriteUInt32(3).WriteString(bad).WriteString("1").ToArray(),
		});
	}

	// A server can hold such a name. The listing keeps it, marked, so that it does not pass for another one.
	[Fact]
	[Trait("Case", "TC-SFTP3-031")]
	public void FileNameThatIsNotUtf8_IsFlaggedWithItsBytes_AndTheOtherNamesStay()
	{
		byte[] bad = [(byte)'a', 0xFF];
		byte[] packet = new PeerDataWriter().WriteByte(SshSftpPacketTypes.NAME).WriteUInt32(1).WriteUInt32(2)
			.WriteString(bad).WriteString("x").WriteUInt32(0)
			.WriteString("b\uFFFD").WriteString("x").WriteUInt32(0).ToArray();

		IReadOnlyList<SshSftpEntry> entries = Assert.IsType<SshSftpNameMessage>(SshSftpCodec.Decode(packet, VERSION)).Entries;

		Assert.Equal("a\uFFFD", entries[0].Name);
		Assert.Equal(bad, entries[0].Attributes.UntranslatedName?.ToArray());
		Assert.Equal(SshSftpAttributeBits.TranslationError, entries[0].Attributes.AttributeBits);
		Assert.Equal(SshSftpAttributeBits.TranslationError, entries[0].Attributes.ValidAttributeBits);
		Assert.Equal("b\uFFFD", entries[1].Name);
		Assert.Null(entries[1].Attributes.UntranslatedName);
		Assert.Null(entries[1].Attributes.AttributeBits);
	}

	// The message of a status is only shown, so a peer with another encoding does not lose its result.
	[Fact]
	[Trait("Case", "TC-SFTP3-008")]
	public void StatusMessageThatIsNotUtf8_KeepsTheResult_AndAnUnknownCodeIsAFailure()
	{
		byte[] packet = new PeerDataWriter().WriteByte(SshSftpPacketTypes.STATUS).WriteUInt32(1).WriteUInt32(1000)
			.WriteString([0xFF]).WriteString([0xFF]).ToArray();

		SshSftpStatusMessage status = Assert.IsType<SshSftpStatusMessage>(SshSftpCodec.Decode(packet, VERSION));

		Assert.Equal(SshSftpStatusCode.Failure, status.Code);
		Assert.Equal("\uFFFD", status.Message);
	}

	[Theory]
	[InlineData(SshSftpStatusCode.OperationUnsupported, 8u)]
	[InlineData(SshSftpStatusCode.InvalidHandle, 4u)]
	[InlineData(SshSftpStatusCode.FileAlreadyExists, 4u)]
	[Trait("Case", "TC-SFTP3-032")]
	public void StatusCodeOfALaterVersion_IsSentAsAFailure(SshSftpStatusCode code, uint sent)
	{
		byte[] expected = new PeerDataWriter().WriteByte(SshSftpPacketTypes.STATUS).WriteUInt32(1).WriteUInt32(sent)
			.WriteString("m").WriteString(string.Empty).ToArray();

		Assert.Equal(expected, SshSftpCodec.Encode(new SshSftpStatusMessage(1, code, "m"), VERSION).ToArray());
	}

	[Theory]
	[InlineData(0x1000u, SshSftpFileType.Fifo)]
	[InlineData(0x2000u, SshSftpFileType.CharacterDevice)]
	[InlineData(0x4000u, SshSftpFileType.Directory)]
	[InlineData(0x6000u, SshSftpFileType.BlockDevice)]
	[InlineData(0x8000u, SshSftpFileType.Regular)]
	[InlineData(0xA000u, SshSftpFileType.SymbolicLink)]
	[InlineData(0xC000u, SshSftpFileType.Socket)]
	[InlineData(0x3000u, SshSftpFileType.Unknown)]
	[InlineData(0u, null)]
	[Trait("Case", "TC-SFTP3-048")]
	public void TypeBitsOfThePermissions_SayTheType_AndAreWrittenForIt(uint bits, SshSftpFileType? type)
	{
		byte[] packet = new PeerDataWriter().WriteByte(SshSftpPacketTypes.ATTRS).WriteUInt32(1).WriteUInt32(0x4)
			.WriteUInt32(bits | 0x1A0).ToArray();

		SshSftpAttributesMessage read = Assert.IsType<SshSftpAttributesMessage>(SshSftpCodec.Decode(packet, VERSION));

		Assert.Equal(type, read.Attributes.Type);
		Assert.Equal(bits | 0x1A0, read.Attributes.Permissions);

		if (type is not SshSftpFileType.Unknown)
		{
			SshSftpAttributesMessage written = new(1, new SshSftpAttributes { Type = type, Permissions = 0x1A0 });
			Assert.Equal(packet, SshSftpCodec.Encode(written, VERSION).ToArray());
		}
	}

	[Theory]
	[InlineData("owner")]
	[InlineData("created")]
	[InlineData("one id")]
	[InlineData("one time")]
	[InlineData("early time")]
	[InlineData("late time")]
	[Trait("Case", "TC-SFTP3-049")]
	public void AttributeThatVersion3CannotCarry_FailsARequest_AndIsLeftOutOfAReply(string what)
	{
		DateTimeOffset now = DateTimeOffset.FromUnixTimeSeconds(1000);
		SshSftpAttributes attributes = what switch
		{
			"owner" => new SshSftpAttributes { Size = 1, Owner = "alice" },
			"created" => new SshSftpAttributes { Size = 1, CreateTime = now },
			"one id" => new SshSftpAttributes { Size = 1, UserId = 1 },
			"one time" => new SshSftpAttributes { Size = 1, ModifyTime = now },
			"early time" => new SshSftpAttributes { Size = 1, AccessTime = now, ModifyTime = DateTimeOffset.FromUnixTimeSeconds(-1) },
			_ => new SshSftpAttributes { Size = 1, AccessTime = DateTimeOffset.FromUnixTimeSeconds(1L << 32), ModifyTime = now },
		};

		AssertUnsupported(new SshSftpPathAttributesMessage(1, SshSftpPacketTypes.SETSTAT, "f", attributes));

		byte[] size = new PeerDataWriter().WriteByte(SshSftpPacketTypes.ATTRS).WriteUInt32(1).WriteUInt32(0x1).WriteUInt64(1).ToArray();
		Assert.Equal(size, SshSftpCodec.Encode(new SshSftpAttributesMessage(1, attributes), VERSION).ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-008")]
	public void RequestThatVersion3CannotSay_IsUnsupported_AndOneThatMakesNoSense_IsRefused()
	{
		SshSftpOpenRequest truncate = new() { Access = SshSftpAccessModes.Write, Disposition = SshSftpOpenDisposition.TruncateExisting };
		SshSftpOpenRequest text = new() { Access = SshSftpAccessModes.Read, Disposition = SshSftpOpenDisposition.OpenExisting, Options = SshSftpOpenOptions.Text };

		AssertUnsupported(new SshSftpOpenMessage(1, "f", truncate));
		AssertUnsupported(new SshSftpOpenMessage(1, "f", text));
		AssertUnsupported(new SshSftpRenameMessage(1, "a", "b", SshSftpRenameOptions.Overwrite));
		AssertUnsupported(new SshSftpLinkMessage(1, "a", "b", Symbolic: false));
		AssertUnsupported(new SshSftpLockMessage(1, Handle, 0, 1, SshSftpLockModes.None));
		Assert.Throws<ArgumentException>(() => SshSftpCodec.Encode(new SshSftpHandleMessage(1, SshSftpPacketTypes.STAT, Handle), VERSION));
		Assert.Throws<ArgumentException>(() => SshSftpCodec.Encode(new SshSftpPathMessage(1, SshSftpPacketTypes.CLOSE, "p"), VERSION));
		Assert.Throws<ArgumentException>(() => SshSftpCodec.Encode(
			new SshSftpPathAttributesMessage(1, SshSftpPacketTypes.STAT, "p", new SshSftpAttributes()), VERSION));
		// Half of a character has no UTF-8, and is not sent as another one.
		Assert.ThrowsAny<ArgumentException>(() => SshSftpCodec.Encode(new SshSftpPathMessage(1, SshSftpPacketTypes.STAT, "a\uD800"), VERSION));
	}

	[Theory]
	[InlineData(2)]
	[InlineData(7)]
	[Trait("Case", "TC-SFTP3-007")]
	public void VersionOutsideTheProtocol_IsAWrongArgument(int version)
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => SshSftpCodec.Decode(new byte[] { 1 }, version));
		Assert.Throws<ArgumentOutOfRangeException>(() => SshSftpCodec.Encode(new SshSftpInitMessage(3, []), version));
	}

	private static void AssertBad(byte[] packet)
	{
		SshSftpException failure = Assert.Throws<SshSftpException>(() => SshSftpCodec.Decode(packet, VERSION));

		Assert.Equal(SshSftpStatusCode.BadMessage, failure.Status);
	}

	private static void AssertUnsupported(SshSftpMessage message)
	{
		SshSftpException failure = Assert.Throws<SshSftpException>(() => SshSftpCodec.Encode(message, VERSION));

		Assert.Equal(SshSftpStatusCode.OperationUnsupported, failure.Status);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Protocol.Tests;

// Specification: draft-ietf-secsh-filexfer-04 sections 5 to 7; draft-ietf-secsh-filexfer-05 sections 5 to 7;
// draft-ietf-secsh-filexfer-13 sections 4 and 7 to 9. Nothing of another version is taken, and nothing a hostile peer
// sends comes out as anything but the exception of the protocol.
public sealed partial class Version6CodecTests
{
	private const int MUTATIONS = 60_000;

	private static void AssertBad(byte[] packet, int version)
	{
		SshSftpException failure = Assert.Throws<SshSftpException>(() => SshSftpCodec.Decode(packet, version));

		Assert.Equal(SshSftpStatusCode.BadMessage, failure.Status);
	}

	private static void AssertUnsupported(Action call)
	{
		SshSftpException failure = Assert.Throws<SshSftpException>(call);

		Assert.Equal(SshSftpStatusCode.OperationUnsupported, failure.Status);
	}

	[Theory]
	[MemberData(nameof(PacketNames))]
	[Trait("Case", "TC-SFTP6-044")]
	public void PacketCutShortAnywhere_IsABadMessage(string name, int version)
	{
		(_, byte[] layout, bool openEnded) = Packets(version)[name];

		if (openEnded)
		{
			return;
		}

		for (int length = 0; length < layout.Length; length++)
		{
			AssertBad(layout.AsSpan(0, length).ToArray(), version);
		}
	}

	// Version 6 passes over what follows; a STATUS of version 5 can end in data about the error.
	[Theory]
	[MemberData(nameof(PacketNames))]
	[Trait("Case", "TC-SFTP6-030")]
	public void PacketWithMore_IsReadByVersion6_AndRefusedBefore(string name, int version)
	{
		(SshSftpMessage message, byte[] layout, bool openEnded) = Packets(version)[name];
		byte[] longer = [.. layout, 0, 0, 0, 0, 0];

		if (version == 6 ? !openEnded : version == 5 && message is SshSftpStatusMessage)
		{
			Assert.IsType(message.GetType(), SshSftpCodec.Decode(longer, version));
		}
		else if (version < 6)
		{
			AssertBad(longer, version);
		}
	}

	[Theory]
	[InlineData(SshSftpPacketTypes.LINK, 4)]
	[InlineData(SshSftpPacketTypes.LINK, 5)]
	[InlineData(SshSftpPacketTypes.BLOCK, 5)]
	[InlineData(SshSftpPacketTypes.UNBLOCK, 5)]
	[InlineData(SshSftpPacketTypes.SYMLINK, 6)]
	[InlineData((byte)24, 6)]
	[InlineData((byte)250, 6)]
	[Trait("Case", "TC-SFTP6-031")]
	public void PacketTypeTheVersionDoesNotHave_IsAnUnsupportedOperation(byte type, int version)
	{
		byte[] packet = Request(type).WriteString("a").WriteString("b").WriteByte(1).ToArray();

		AssertUnsupported(() => SshSftpCodec.Decode(packet, version));
	}

	[Theory]
	// The field a later version would read follows the flag, so that nothing but the flag is wrong with the packet.
	[InlineData(4, 0x200U, 4)]
	[InlineData(4, 0x8000U, 8)]
	[InlineData(5, 0x400U, 8)]
	[InlineData(5, 0x800U, 1)]
	[InlineData(5, 0x1000U, 4)]
	[InlineData(5, 0x2000U, 4)]
	[InlineData(5, 0x4000U, 4)]
	[InlineData(5, 0x8000U, 8)]
	[InlineData(6, 0x2U, 0)]
	[InlineData(6, 0x10000U, 0)]
	[Trait("Case", "TC-SFTP6-013")]
	public void AttributeFlagOfAnotherVersion_IsABadMessage(int version, uint flag, int field)
	{
		PeerDataWriter packet = Request(SshSftpPacketTypes.ATTRS).WriteUInt32(flag).WriteByte(REGULAR);

		for (int i = 0; i < field; i++)
		{
			packet.WriteByte(0);
		}

		AssertBad(packet.ToArray(), version);
	}

	[Theory]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	[Trait("Case", "TC-SFTP6-001")]
	public void EndMarkOfVersion6_IsNotWrittenForAnEarlierVersion(int version)
	{
		byte[] data = Request(SshSftpPacketTypes.DATA).WriteString(Content).ToArray();
		byte[] names = Request(SshSftpPacketTypes.NAME).WriteUInt32(0).ToArray();

		Assert.Equal(data, SshSftpCodec.Encode(new SshSftpDataMessage(1, Content, EndOfFile: true), version).ToArray());
		Assert.Equal(names, SshSftpCodec.Encode(new SshSftpNameMessage(1, [], EndOfList: true), version).ToArray());
	}

	[Theory]
	[InlineData(4, 0x80U, null)]
	[InlineData(4, 0x10U, null)]
	[InlineData(5, 0x1U, 0x200U)]
	[InlineData(5, 0x1U, 0x400U)]
	[InlineData(5, 0x1U, 0x5U)]
	[InlineData(6, 0x1U, 0x10000U)]
	[InlineData(6, 0x1U, 0x7U)]
	[Trait("Case", "TC-SFTP6-001")]
	public void OpenFlagTheVersionDoesNotHave_IsABadMessage(int version, uint first, uint? flags)
	{
		PeerDataWriter packet = Request(SshSftpPacketTypes.OPEN).WriteString("f").WriteUInt32(first);

		if (flags is uint second)
		{
			packet.WriteUInt32(second);
		}

		AssertBad(packet.WriteUInt32(0).WriteByte(REGULAR).ToArray(), version);
	}

	[Theory]
	[InlineData(3, 8U, SshSftpStatusCode.OperationUnsupported)]
	[InlineData(3, 9U, SshSftpStatusCode.Failure)]
	[InlineData(4, 13U, SshSftpStatusCode.NoMedia)]
	[InlineData(4, 14U, SshSftpStatusCode.Failure)]
	[InlineData(5, 17U, SshSftpStatusCode.LockConflict)]
	[InlineData(5, 18U, SshSftpStatusCode.Failure)]
	[InlineData(6, 31U, SshSftpStatusCode.NoMatchingByteRangeLock)]
	[InlineData(6, 32U, SshSftpStatusCode.Failure)]
	[Trait("Case", "TC-SFTP6-041")]
	public void StatusCodeOfALaterVersion_IsAFailure_BothWays(int version, uint sent, SshSftpStatusCode read)
	{
		byte[] packet = Request(SshSftpPacketTypes.STATUS).WriteUInt32(sent).WriteString("m").WriteString(string.Empty).ToArray();

		Assert.Equal(read, Assert.IsType<SshSftpStatusMessage>(SshSftpCodec.Decode(packet, version)).Code);

		byte[] written = SshSftpCodec.Encode(new SshSftpStatusMessage(1, (SshSftpStatusCode)sent, "m"), version).ToArray();
		PeerDataReader reader = new(written.AsMemory(5));
		Assert.Equal((uint)read, reader.ReadUInt32());
	}

	[Theory]
	[InlineData(4, "size on the medium")]
	[InlineData(4, "bits")]
	[InlineData(4, "owner alone")]
	[InlineData(5, "change time")]
	[InlineData(5, "valid bits")]
	[InlineData(5, "media type")]
	[InlineData(5, "owner alone")]
	[InlineData(6, "numbers")]
	[InlineData(6, "text hint")]
	[InlineData(6, "link count")]
	[InlineData(6, "raw name")]
	[Trait("Case", "TC-SFTP6-001")]
	public void AttributeARequestCannotSet_IsUnsupported(int version, string what)
	{
		SshSftpAttributes attributes = what switch
		{
			"size on the medium" => new SshSftpAttributes { AllocationSize = 1 },
			"bits" => new SshSftpAttributes { AttributeBits = SshSftpAttributeBits.Hidden },
			"owner alone" => new SshSftpAttributes { Owner = "o" },
			"change time" => new SshSftpAttributes { ChangeTime = DateTimeOffset.UnixEpoch },
			"valid bits" => new SshSftpAttributes { ValidAttributeBits = SshSftpAttributeBits.Hidden },
			"media type" => new SshSftpAttributes { MimeType = "a/b" },
			"numbers" => new SshSftpAttributes { UserId = 1, GroupId = 1 },
			"text hint" => new SshSftpAttributes { TextHint = SshSftpTextHint.KnownText },
			"link count" => new SshSftpAttributes { LinkCount = 1 },
			_ => new SshSftpAttributes { UntranslatedName = Content },
		};

		AssertUnsupported(() => SshSftpCodec.Encode(new SshSftpPathAttributesMessage(1, SshSftpPacketTypes.SETSTAT, "f", attributes), version));

		// The same in a reply is left out or written, and never fails.
		SshSftpMessage reply = SshSftpCodec.Decode(SshSftpCodec.Encode(new SshSftpAttributesMessage(1, attributes), version), version);
		Assert.IsType<SshSftpAttributesMessage>(reply);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-001")]
	public void VersionSixSetsOneNameOfTheTwo_WithTheOtherEmpty()
	{
		SshSftpPathAttributesMessage request = new(1, SshSftpPacketTypes.SETSTAT, "f", new SshSftpAttributes { Group = "g" });

		byte[] expected = Request(SshSftpPacketTypes.SETSTAT).WriteString("f").WriteUInt32(0x80).WriteByte(5)
			.WriteString(string.Empty).WriteString("g").ToArray();

		Assert.Equal(expected, SshSftpCodec.Encode(request, 6).ToArray());
		SshSftpAttributes read = Assert.IsType<SshSftpPathAttributesMessage>(SshSftpCodec.Decode(expected, 6)).Attributes;
		Assert.Null(read.Owner);
		Assert.Equal("g", read.Group);
	}

	[Theory]
	[InlineData(5)]
	[InlineData(6)]
	[Trait("Case", "TC-SFTP6-026")]
	public void PermissionsOfVersion5_HoldNoBitOutsideTheListedOnes(int version)
	{
		SshSftpAttributesMessage reply = new(1, new SshSftpAttributes { Type = SshSftpFileType.Regular, Permissions = 0x89A4 });

		byte[] expected = Request(SshSftpPacketTypes.ATTRS).WriteUInt32(0x4).WriteByte(REGULAR).WriteUInt32(0x9A4).ToArray();

		Assert.Equal(expected, SshSftpCodec.Encode(reply, version).ToArray());
	}

	[Theory]
	[InlineData(SshSftpFileType.Socket, 4, 4)]
	[InlineData(SshSftpFileType.Fifo, 4, 4)]
	[InlineData(SshSftpFileType.Fifo, 5, 9)]
	[Trait("Case", "TC-SFTP6-001")]
	public void FileTypeOfVersion5_IsASpecialFileInVersion4(SshSftpFileType type, int version, byte code)
	{
		byte[] written = SshSftpCodec.Encode(new SshSftpAttributesMessage(1, new SshSftpAttributes { Type = type }), version).ToArray();

		Assert.Equal(Request(SshSftpPacketTypes.ATTRS).WriteUInt32(0).WriteByte(code).ToArray(), written);
		byte[] later = Request(SshSftpPacketTypes.ATTRS).WriteUInt32(0).WriteByte(7).ToArray();
		SshSftpAttributesMessage read = Assert.IsType<SshSftpAttributesMessage>(SshSftpCodec.Decode(later, version));
		Assert.Equal(version == 4 ? SshSftpFileType.Unknown : SshSftpFileType.CharacterDevice, read.Attributes.Type);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-001")]
	public void RequestAnEarlierVersionCannotSay_IsUnsupported()
	{
		SshSftpOpenRequest truncate = new() { Access = SshSftpAccessModes.Write, Disposition = SshSftpOpenDisposition.TruncateExisting };
		SshSftpOpenRequest follow = new()
		{
			Access = SshSftpAccessModes.Read,
			Disposition = SshSftpOpenDisposition.OpenExisting,
			Options = SshSftpOpenOptions.NoFollow,
		};

		AssertUnsupported(() => SshSftpCodec.Encode(new SshSftpOpenMessage(1, "f", truncate), 4));
		AssertUnsupported(() => SshSftpCodec.Encode(new SshSftpOpenMessage(1, "f", follow), 5));
		AssertUnsupported(() => SshSftpCodec.Encode(new SshSftpRenameMessage(1, "a", "b", SshSftpRenameOptions.Atomic), 4));
		AssertUnsupported(() => SshSftpCodec.Encode(new SshSftpLinkMessage(1, "a", "b", Symbolic: false), 5));
		AssertUnsupported(() => SshSftpCodec.Encode(new SshSftpLockMessage(1, Handle, 0, 1, SshSftpLockModes.Read), 5));
		AssertUnsupported(() => SshSftpCodec.Encode(new SshSftpPathMessage(1, SshSftpPacketTypes.REALPATH, "a") { RealPathControl = 1 }, 5));
		AssertBad(Request(SshSftpPacketTypes.RENAME).WriteString("a").WriteString("b").WriteUInt32(8).ToArray(), 5);
		AssertBad(Request(SshSftpPacketTypes.BLOCK).WriteString(Handle).WriteUInt64(0).WriteUInt64(1).WriteUInt32(0).ToArray(), 6);
		AssertBad(Request(SshSftpPacketTypes.BLOCK).WriteString(Handle).WriteUInt64(0).WriteUInt64(1).WriteUInt32(0x20).ToArray(), 6);
		AssertBad(Request(SshSftpPacketTypes.REALPATH).WriteString("a").WriteByte(4).ToArray(), 6);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-044")]
	public void CountsBeyondThePacket_AndImpossibleTimes_AreBadMessages()
	{
		foreach (uint huge in (uint[])[1000, int.MaxValue, uint.MaxValue])
		{
			AssertBad(Request(SshSftpPacketTypes.NAME).WriteUInt32(huge).WriteUInt32(0).ToArray(), 4);
			AssertBad(Request(SshSftpPacketTypes.ATTRS).WriteUInt32(0x80000000).WriteByte(REGULAR).WriteUInt32(huge).ToArray(), 5);
			AssertBad(Request(SshSftpPacketTypes.ATTRS).WriteUInt32(0x40).WriteByte(REGULAR)
				.WriteString(new PeerDataWriter().WriteUInt32(huge).ToArray()).ToArray(), 4);
		}

		// More than the entries it counts.
		AssertBad(Request(SshSftpPacketTypes.ATTRS).WriteUInt32(0x40).WriteByte(REGULAR)
			.WriteString(new PeerDataWriter().WriteUInt32(0).WriteByte(0).ToArray()).ToArray(), 4);
		AssertBad(Request(SshSftpPacketTypes.ATTRS).WriteUInt32(0x108).WriteByte(REGULAR).WriteUInt64(0).WriteUInt32(1_000_000_000).ToArray(), 6);
	}

	[Theory]
	[InlineData(long.MaxValue, 9999)]
	[InlineData(long.MinValue, 1)]
	[Trait("Case", "TC-SFTP6-001")]
	public void TimeOutsideTheYearsThatCanBeHeld_IsTheNearestOne(long seconds, int year)
	{
		byte[] packet = Request(SshSftpPacketTypes.ATTRS).WriteUInt32(0x8).WriteByte(REGULAR).WriteUInt64(unchecked((ulong)seconds)).ToArray();

		SshSftpAttributesMessage read = Assert.IsType<SshSftpAttributesMessage>(SshSftpCodec.Decode(packet, 4));

		Assert.Equal(year, read.Attributes.AccessTime?.Year);
	}

	// Whatever the bytes and the version, a packet is read or refused by the exception of the protocol.
	[Fact]
	[Trait("Case", "TC-SFTP6-044")]
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seed gives the same changes at every run.")]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any other exception is the failure the test reports.")]
	public void ChangedPackets_AreReadOrRefusedByTheProtocolException()
	{
		(int Version, byte[] Layout)[] seeds = [.. Enumerable.Range(4, 3).SelectMany(version => Packets(version).Values.Select(packet => (version, packet.Layout)))];
		Random random = new(20261223);
		int refused = 0;

		for (int i = 0; i < MUTATIONS; i++)
		{
			(int version, byte[] layout) = seeds[i % seeds.Length];
			byte[] packet = [.. layout];

			for (int change = random.Next(1, 5); change > 0 && packet.Length > 0; change--)
			{
				int at = random.Next(packet.Length);

				packet = random.Next(4) switch
				{
					0 => [.. packet[..at], (byte)(packet[at] ^ (1 << random.Next(8))), .. packet[(at + 1)..]],
					1 => [.. packet[..at], (byte)random.Next(256), .. packet[(at + 1)..]],
					2 => [.. packet[..at], 0xFF, 0xFF, 0xFF, 0xFF, .. packet[Math.Min(packet.Length, at + 4)..]],
					_ => packet[..at],
				};
			}

			try
			{
				// Also read as another version than it was written for.
				_ = SshSftpCodec.Decode(packet, i % 7 == 0 ? random.Next(3, 7) : version);
			}
			catch (SshSftpException)
			{
				refused++;
			}
			catch (Exception exception)
			{
				Assert.Fail($"{exception.GetType().Name} for version {version}, {Convert.ToHexString(packet)}: {exception.Message}");
			}
		}

		Assert.InRange(refused, MUTATIONS / 10, MUTATIONS - (MUTATIONS / 20));
	}
}

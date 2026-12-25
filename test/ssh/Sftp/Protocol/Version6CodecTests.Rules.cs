// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Protocol.Tests;

// Specification: draft-ietf-secsh-filexfer-05 sections 5.4, 5.8 and 7; draft-ietf-secsh-filexfer-13 sections 7.5, 7.9,
// 7.13, 8.1.1.3 and 9.1. Rules of single fields that the order of the fields does not show.
public sealed partial class Version6CodecTests
{
	private const uint WRITE_OWNER = 0x0008_0000;

	[Theory]
	[InlineData(SshSftpAccessModes.Read, 0x81U)]
	[InlineData(SshSftpAccessModes.Write, 0x102U)]
	[Trait("Case", "TC-SFTP6-001")]
	public void OverridingTheOwner_AsksForTheRightToWriteIt(SshSftpAccessModes access, uint desired)
	{
		SshSftpOpenRequest request = new()
		{
			Access = access,
			Disposition = SshSftpOpenDisposition.OpenExisting,
			Options = SshSftpOpenOptions.OverrideOwner,
		};

		byte[] expected = Request(SshSftpPacketTypes.OPEN).WriteString("f").WriteUInt32(desired | WRITE_OWNER).WriteUInt32(0x8002)
			.WriteUInt32(0).WriteByte(REGULAR).ToArray();

		Assert.Equal(expected, SshSftpCodec.Encode(new SshSftpOpenMessage(1, "f", request), 6).ToArray());
	}

	[Theory]
	[InlineData(5, "o", null)]
	[InlineData(5, null, "g")]
	[InlineData(6, "o", null)]
	[InlineData(6, null, "g")]
	[Trait("Case", "TC-SFTP6-001")]
	public void OneNameOfTheTwo_IsSetWithTheOtherEmpty(int version, string? owner, string? group)
	{
		SshSftpAttributes attributes = new() { Owner = owner, Group = group };
		SshSftpPathAttributesMessage request = new(1, SshSftpPacketTypes.SETSTAT, "f", attributes);

		byte[] expected = Request(SshSftpPacketTypes.SETSTAT).WriteString("f").WriteUInt32(0x80).WriteByte(5)
			.WriteString(owner ?? string.Empty).WriteString(group ?? string.Empty).ToArray();

		Assert.Equal(expected, SshSftpCodec.Encode(request, version).ToArray());
		SshSftpAttributes read = Assert.IsType<SshSftpPathAttributesMessage>(SshSftpCodec.Decode(expected, version)).Attributes;
		Assert.Equal(owner, read.Owner);
		Assert.Equal(group, read.Group);
	}

	// Which of the two is valid when the caller does not say: only the one that comes with the name.
	[Theory]
	[InlineData(null, null, 0x800U, 0x800U)]
	[InlineData(SshSftpAttributeBits.Hidden, null, 0x804U, 0xFFFU)]
	[InlineData(SshSftpAttributeBits.Hidden, SshSftpAttributeBits.Hidden, 0x804U, 0x804U)]
	[Trait("Case", "TC-SFTP6-032")]
	public void UntranslatedName_GoesOutOnlyWithTheBitThatSaysSo(SshSftpAttributeBits? bits, SshSftpAttributeBits? valid, uint sent, uint sentValid)
	{
		SshSftpAttributes attributes = new() { AttributeBits = bits, ValidAttributeBits = valid, UntranslatedName = Content };

		byte[] expected = Request(SshSftpPacketTypes.ATTRS).WriteUInt32(0x4200).WriteByte(5).WriteUInt32(sent).WriteUInt32(sentValid)
			.WriteString(Content).ToArray();

		Assert.Equal(expected, SshSftpCodec.Encode(new SshSftpAttributesMessage(1, attributes), 6).ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-001")]
	public void AttributeBitVersion6Added_IsNotSentToVersion5()
	{
		SshSftpAttributesMessage reply = new(1, new SshSftpAttributes
		{
			AttributeBits = SshSftpAttributeBits.Hidden | SshSftpAttributeBits.TranslationError,
		});

		byte[] expected = Request(SshSftpPacketTypes.ATTRS).WriteUInt32(0x200).WriteByte(5).WriteUInt32(0x4).ToArray();

		Assert.Equal(expected, SshSftpCodec.Encode(reply, 5).ToArray());
	}

	[Theory]
	[InlineData(5)]
	[InlineData(6)]
	[Trait("Case", "TC-SFTP6-041")]
	public void UnknownPrincipalStatus_NamesThem(int version)
	{
		byte[] packet = Request(SshSftpPacketTypes.STATUS).WriteUInt32(16).WriteString("m").WriteString(string.Empty)
			.WriteString("ann@example.com").WriteString("staff@example.com").ToArray();

		SshSftpStatusMessage status = Assert.IsType<SshSftpStatusMessage>(SshSftpCodec.Decode(packet, version));

		Assert.Equal(SshSftpStatusCode.UnknownPrincipal, status.Code);
		Assert.Equal(["ann@example.com", "staff@example.com"], status.UnknownPrincipals);
		Assert.Equal(packet, SshSftpCodec.Encode(status, version).ToArray());
		AssertBad(packet[..^1], version);
	}

	// The data belongs to that one status, and version 4 has neither.
	[Theory]
	[InlineData(4, SshSftpStatusCode.UnknownPrincipal, 4U)]
	[InlineData(5, SshSftpStatusCode.Failure, 4U)]
	[InlineData(6, SshSftpStatusCode.Failure, 4U)]
	[Trait("Case", "TC-SFTP6-041")]
	public void NamesOfAnotherStatus_AreNotSent(int version, SshSftpStatusCode code, uint sent)
	{
		SshSftpStatusMessage status = new(1, code, "m") { UnknownPrincipals = ["ann@example.com"] };

		byte[] expected = Request(SshSftpPacketTypes.STATUS).WriteUInt32(sent).WriteString("m").WriteString(string.Empty).ToArray();

		Assert.Equal(expected, SshSftpCodec.Encode(status, version).ToArray());
	}
}

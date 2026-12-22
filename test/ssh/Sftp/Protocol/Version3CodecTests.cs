// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Protocol.Tests;

/// <summary>
/// The packets of version 3, byte for byte.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class Version3CodecTests
{
	private const int VERSION = 3;

	[Fact]
	[Trait("Case", "TC-SFTP3-001")]
	public void InitAndVersion_HoldTheNumberAndThePairs()
	{
		byte[] init = new PeerDataWriter().WriteByte(SshSftpPacketTypes.INIT).WriteUInt32(3).ToArray();
		byte[] version = new PeerDataWriter().WriteByte(SshSftpPacketTypes.VERSION).WriteUInt32(3)
			.WriteString("copy-data").WriteString("1").ToArray();

		SshSftpInitMessage opening = Assert.IsType<SshSftpInitMessage>(SshSftpCodec.Decode(init, VERSION));
		SshSftpVersionMessage answer = Assert.IsType<SshSftpVersionMessage>(SshSftpCodec.Decode(version, VERSION));

		Assert.Equal(3, opening.Version);
		Assert.Empty(opening.Extensions);
		Assert.Equal("copy-data", Assert.Single(answer.Extensions).Name);
		Assert.Equal(version, SshSftpCodec.Encode(answer, VERSION).ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-025")]
	public async Task LengthOverTheLimit_FailsBeforeTheBodyIsRead()
	{
		using MemoryStream stream = new(new PeerDataWriter().WriteUInt32(262145).ToArray());
		SshSftpPacketTransport transport = new(stream);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(
			async () => await transport.ReadAsync(TestContext.Current.CancellationToken));

		Assert.Equal(SshSftpStatusCode.BadMessage, failure.Status);
		Assert.Equal(4, stream.Position);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-027")]
	public void PacketWithoutAnIdentifier_IsNotARequest()
	{
		byte[] packet = [SshSftpPacketTypes.READ];

		SshSftpException failure = Assert.Throws<SshSftpException>(() => SshSftpCodec.Decode(packet, VERSION));

		Assert.Equal(SshSftpStatusCode.BadMessage, failure.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-029")]
	public void UndefinedAttributeFlag_IsABadMessage()
	{
		byte[] packet = new PeerDataWriter().WriteByte(SshSftpPacketTypes.SETSTAT).WriteUInt32(1)
			.WriteString("a").WriteUInt32(0x10).WriteUInt32(0).ToArray();

		SshSftpException failure = Assert.Throws<SshSftpException>(() => SshSftpCodec.Decode(packet, VERSION));

		Assert.Equal(SshSftpStatusCode.BadMessage, failure.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-030")]
	public void UnknownExtendedAttribute_IsReadAndDoesNotFail()
	{
		byte[] packet = new PeerDataWriter().WriteByte(SshSftpPacketTypes.SETSTAT).WriteUInt32(1)
			.WriteString("a").WriteUInt32(0x80000000).WriteUInt32(1)
			.WriteString("made-up@example.com").WriteString("x").ToArray();

		SshSftpPathAttributesMessage request = Assert.IsType<SshSftpPathAttributesMessage>(SshSftpCodec.Decode(packet, VERSION));

		Assert.Equal("made-up@example.com", Assert.Single(request.Attributes.ExtendedAttributes).Name);
		Assert.Null(request.Attributes.Size);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-031")]
	public void Longname_IsNotTakenAsAnAttribute()
	{
		byte[] packet = new PeerDataWriter().WriteByte(SshSftpPacketTypes.NAME).WriteUInt32(1).WriteUInt32(1)
			.WriteString("notes.txt").WriteString("drwxr-xr-x 1 root root 999999 Jan 1 1970 notes.txt")
			.WriteUInt32(0x5).WriteUInt64(12).WriteUInt32(0x81A4).ToArray();

		SshSftpNameMessage names = Assert.IsType<SshSftpNameMessage>(SshSftpCodec.Decode(packet, VERSION));

		SshSftpEntry entry = Assert.Single(names.Entries);
		Assert.Equal("notes.txt", entry.Name);
		Assert.Equal(12UL, entry.Attributes.Size);
		Assert.Equal(SshSftpFileType.Regular, entry.Attributes.Type);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-047")]
	public void Symlink_HoldsTheLinkPathBeforeTheTarget()
	{
		byte[] expected = new PeerDataWriter().WriteByte(SshSftpPacketTypes.SYMLINK).WriteUInt32(7)
			.WriteString("link").WriteString("target").ToArray();

		ReadOnlyMemory<byte> packet = SshSftpCodec.Encode(new SshSftpLinkMessage(7, "link", "target", Symbolic: true), VERSION);

		Assert.Equal(expected, packet.ToArray());
	}
}

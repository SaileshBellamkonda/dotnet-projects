// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Models;
using GoldBull.Ssh.Sftp.Protocol;

namespace GoldBull.Ssh.Fuzz;

/// <summary>
/// The packets of SFTP, versions 3 to 6 (draft-ietf-secsh-filexfer-02 and -13), as a server takes them from a client
/// and a client from a server: the codec decodes or refuses each with an <see cref="SshSftpException"/>, and so does
/// the framing below it.
/// </summary>
public sealed class SftpFuzzTests
{
	[Theory]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	[InlineData(6)]
	public Task Packets(int version) => Fuzzer.RunAsync(
		[.. Messages(version).Select(message => SshSftpCodec.Encode(message, version).ToArray())],
		input => _ = SshSftpCodec.Decode(input, version),
		20_000,
		typeof(SshSftpException));

	[Fact]
	public Task Framing() => Fuzzer.RunAsync(
		[Seeds.Join([0, 0, 0, 5, 1, 0, 0, 0, 3], [0, 0, 0, 1, 4])],
		static async (input, token) =>
		{
			SshSftpPacketTransport transport = new(new MemoryStream(input));

			while (await transport.ReadAsync(token) is not null)
			{
			}
		},
		20_000,
		typeof(SshSftpException));

	private static List<SshSftpMessage> Messages(int version)
	{
		SshSftpAttributes attributes = new()
		{
			Type = version == 3 ? null : SshSftpFileType.Regular,
			Size = 42,
			UserId = version == 3 ? 1000u : null,
			GroupId = version == 3 ? 1000u : null,
			Owner = version == 3 ? null : "alice@example",
			Group = version == 3 ? null : "staff@example",
			Permissions = 0x1a4,
			AccessTime = DateTimeOffset.UnixEpoch.AddDays(1),
			ModifyTime = DateTimeOffset.UnixEpoch.AddDays(2),
			AccessControlList = version == 3 ? null : new() { Entries = [new(0, 0, 1, "alice@example")] },
			ExtendedAttributes = [new("name@example.com", new byte[] { 1, 2, 3 })],
		};
		byte[] handle = Seeds.Utf8("handle");

		return
		[
			new SshSftpInitMessage(version, [new("posix-rename@openssh.com", Seeds.Utf8("1"))]),
			new SshSftpVersionMessage(version, [new("newline", Seeds.Utf8("\n"))]),
			new SshSftpOpenMessage(1, "/srv/file", new SshSftpOpenRequest { Access = SshSftpAccessModes.Read, Disposition = SshSftpOpenDisposition.OpenExisting, Attributes = attributes }),
			new SshSftpPathMessage(2, SshSftpPacketTypes.REALPATH, "."),
			new SshSftpPathMessage(3, SshSftpPacketTypes.LSTAT, "/srv"),
			new SshSftpPathAttributesMessage(4, SshSftpPacketTypes.MKDIR, "/srv/new", attributes),
			new SshSftpHandleMessage(5, SshSftpPacketTypes.FSTAT, handle),
			new SshSftpHandleAttributesMessage(6, handle, attributes),
			new SshSftpReadMessage(7, handle, 0, 32768),
			new SshSftpWriteMessage(8, handle, 0, Seeds.Utf8("content")),
			new SshSftpRenameMessage(9, "/a", "/b", SshSftpRenameOptions.None),
			new SshSftpLinkMessage(10, "/link", "/target", Symbolic: true),
			new SshSftpExtendedMessage(11, "statvfs@openssh.com", Seeds.Fields(static (ref writer) => writer.WriteString("/"))),
			new SshSftpStatusMessage(12, SshSftpStatusCode.NoSuchFile, "no such file"),
			new SshSftpHandleReplyMessage(13, handle),
			new SshSftpDataMessage(14, Seeds.Utf8("content"), EndOfFile: false),
			new SshSftpNameMessage(15, [new("file", attributes), new("other", attributes)], EndOfList: false),
			new SshSftpAttributesMessage(16, attributes),
			new SshSftpExtendedReplyMessage(17, Seeds.Utf8("reply")),
		];
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// What a request does by the agreed version: text (draft-ietf-secsh-filexfer-04 section 6.3), unknown attributes,
// REALPATH and handles of the wrong kind (draft-ietf-secsh-filexfer-13 sections 7.14, 8.9 and 8.2).
public sealed partial class FileSystemBackendTests
{
	private const uint EXTENDED_ATTRIBUTES = 0x8000_0000;
	private const byte REGULAR = 1;
	private const byte UNKNOWN_TYPE = 5;
	private const byte STAT_IF = 2;
	private const byte STAT_ALWAYS = 3;

	// Attributes that hold one extension, and a size when one is given.
	private static void WriteExtended(PeerDataWriter fields, uint version, ulong? size = null)
	{
		_ = fields.WriteUInt32(EXTENDED_ATTRIBUTES | (size is null ? 0U : 0x1U));

		if (version >= 4)
		{
			_ = fields.WriteByte(REGULAR);
		}

		if (size is not null)
		{
			_ = fields.WriteUInt64(size.Value);
		}

		_ = fields.WriteUInt32(1).WriteString("colour@example.com").WriteString("blue");
	}

	[Theory]
	[Trait("Case", "TC-SFTP6-011")]
	[InlineData(4U)]
	[InlineData(6U)]
	public async Task TextMode_ReadsInSequence(uint version)
	{
		(SftpHost host, SftpClient client) = await StartAsync(version);
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("a"), "abcdef", Token);
		byte[] handle = version >= 5
			? (await client.OpenFileAsync("a", ACE_READ_DATA, OPEN_EXISTING | TEXT_MODE, Token)).Handle
			: (await client.OpenFileAsync("a", FXF_READ | FXF_TEXT, Token)).Handle;

		Assert.Equal("abc"u8.ToArray(), (await client.ReadAsync(handle, 100, 3, Token)).Data);
		Assert.Equal("def"u8.ToArray(), (await client.ReadAsync(handle, 0, 3, Token)).Data);
		Assert.Equal(EOF, (await client.ReadAsync(handle, 0, 3, Token)).Status);
	}

	// What is appended goes to the end and leaves the place of reading where it is.
	[Fact]
	[Trait("Case", "TC-SFTP6-011")]
	public async Task TextModeThatAppends_ReadsFromTheStart()
	{
		(SftpHost host, SftpClient client) = await StartAsync(6);
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("a"), "ab", Token);
		byte[] handle = (await client.OpenFileAsync("a", ACE_READ_DATA | ACE_WRITE_DATA, OPEN_EXISTING | APPEND_DATA | TEXT_MODE, Token)).Handle;

		Assert.Equal(OK, await client.WriteAsync(handle, 0, "cd"u8.ToArray(), Token));

		Assert.Equal("abcd"u8.ToArray(), (await client.ReadAsync(handle, 100, 10, Token)).Data);
	}

	// The server converts no line end and does the sequence itself, so a consumer's file system is not told of text.
	[Fact]
	[Trait("Case", "TC-SFTP6-011")]
	public async Task TextMode_IsKeptByTheServer()
	{
		MemoryFiles files = new();
		(SftpHost host, SftpClient client) = await StartAsync(6, files);
		await using SftpHost owned = host;
		byte[] handle = (await client.OpenFileAsync("a", ACE_WRITE_DATA, CREATE_TRUNCATE | TEXT_MODE, Token)).Handle;

		Assert.Equal(OK, await client.WriteAsync(handle, 1000, "one\r\n"u8.ToArray(), Token));
		Assert.Equal(OK, await client.WriteAsync(handle, 1000, "two"u8.ToArray(), Token));

		Assert.Equal(SshSftpOpenOptions.None, files.LastOpen!.Options);
		Assert.Equal("one\r\ntwo"u8.ToArray(), files.Files["/a"]);
	}

	[Theory]
	[Trait("Case", "TC-SFTP6-033")]
	[InlineData(SETSTAT)]
	[InlineData(FSETSTAT)]
	[InlineData(MKDIR)]
	[InlineData(OPEN)]
	public async Task UnknownAttributeInVersion6_NeverReachesTheFileSystem(byte type)
	{
		MemoryFiles files = new();
		files.Files["/a"] = Content(10);
		(SftpHost host, SftpClient client) = await StartAsync(6, files);
		await using SftpHost owned = host;
		byte[] handle = (await client.OpenFileAsync("a", ACE_WRITE_DATA, OPEN_EXISTING, Token)).Handle;
		int before = files.Calls.Count;

		SftpReply reply = await client.RequestAsync(type, Token, fields =>
		{
			if (type == FSETSTAT)
			{
				_ = fields.WriteString(handle);
			}
			else
			{
				_ = fields.WriteString(type == SETSTAT ? "a" : "b");
			}

			if (type == OPEN)
			{
				_ = fields.WriteUInt32(ACE_WRITE_DATA).WriteUInt32(CREATE_NEW);
			}

			WriteExtended(fields, version: 6);
		});

		Assert.Equal(OP_UNSUPPORTED, reply.Status);
		Assert.Equal(before, files.Calls.Count);
	}

	// Before version 6 a server passes over what it does not know.
	[Theory]
	[Trait("Case", "TC-SFTP6-033")]
	[InlineData(3U)]
	[InlineData(5U)]
	public async Task UnknownAttributeBeforeVersion6_IsPassedOver(uint version)
	{
		(SftpHost host, SftpClient client) = await StartAsync(version);
		await using SftpHost owned = host;
		await File.WriteAllBytesAsync(host.Local("a"), Content(10), Token);

		SftpReply reply = await client.RequestAsync(SETSTAT, Token, fields => WriteExtended(fields.WriteString("a"), version, size: 4));

		Assert.Equal(OK, reply.Status);
		Assert.Equal(4, new FileInfo(host.Local("a")).Length);
	}

	private async Task<(SftpHost Host, SftpClient Client)> StartWithALinkAsync(ISshPathPolicy? policy = null)
	{
		SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Policy = policy });
		await File.WriteAllTextAsync(host.Local("a"), "xyz", Token);
		File.CreateSymbolicLink(host.Local("link"), "a");

		return (host, await host.OpenAsync(Token, 6));
	}

	private Task<SftpReply> RealPathAsync(SftpClient client, string path, byte? control) =>
		client.RequestAsync(REALPATH, Token, fields =>
		{
			_ = fields.WriteString(path);

			if (control is byte check)
			{
				_ = fields.WriteByte(check);
			}
		});

	private static (string Name, SftpFileAttributes Attributes) Named(SftpReply reply)
	{
		Assert.Equal(NAME, reply.Type);
		PeerDataReader body = reply.Read();
		Assert.Equal(1U, body.ReadUInt32());

		return (body.ReadText(), SftpFileAttributes.Read(body, 6));
	}

	// Version 6 takes a request that does not say what to check as one that asks for no check.
	[Fact]
	[Trait("Case", "TC-SFTP6-038")]
	public async Task RealpathThatSaysNothingToCheck_LeavesLinksUnresolved()
	{
		(SftpHost host, SftpClient client) = await StartWithALinkAsync();
		await using SftpHost owned = host;

		Assert.Equal("/link", Named(await RealPathAsync(client, "link", control: null)).Name);
		Assert.Equal("/missing", Named(await RealPathAsync(client, "./missing", control: null)).Name);
	}

	[Theory]
	[Trait("Case", "TC-SFTP6-038")]
	[InlineData(STAT_IF)]
	[InlineData(STAT_ALWAYS)]
	public async Task RealpathThatStats_DescribesWhereTheLinkLeads(byte control)
	{
		(SftpHost host, SftpClient client) = await StartWithALinkAsync();
		await using SftpHost owned = host;

		(string name, SftpFileAttributes attributes) = Named(await RealPathAsync(client, "link", control));

		Assert.Equal(("/a", REGULAR, 3UL), (name, attributes.Type, attributes.Size!.Value));
	}

	[Theory]
	[Trait("Case", "TC-SFTP6-038")]
	[InlineData("missing", "/missing")]
	[InlineData("link/missing", "/link/missing")]
	[InlineData("../../x", "/../../x")]
	public async Task RealpathThatStatsIfThere_DoesNotFail(string path, string expected)
	{
		(SftpHost host, SftpClient client) = await StartWithALinkAsync();
		await using SftpHost owned = host;

		(string name, SftpFileAttributes attributes) = Named(await RealPathAsync(client, path, STAT_IF));

		Assert.Equal((expected, UNKNOWN_TYPE, (ulong?)null), (name, attributes.Type, attributes.Size));
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-038")]
	public async Task RealpathThatHasToStat_FailsForWhatIsMissing()
	{
		(SftpHost host, SftpClient client) = await StartWithALinkAsync();
		await using SftpHost owned = host;

		Assert.Equal(NO_SUCH_FILE, (await RealPathAsync(client, "missing", STAT_ALWAYS)).Status);
		Assert.Equal(PERMISSION_DENIED, (await RealPathAsync(client, "../../x", STAT_ALWAYS)).Status);
	}

	// A path a rule keeps from the user is composed and no more: where a link in it leads is not told.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-016")]
	public async Task RealpathThatStats_TellsNothingAboutADeniedPath()
	{
		(SftpHost host, SftpClient client) = await StartWithALinkAsync(new DenyPrivate());
		await using SftpHost owned = host;
		Directory.CreateDirectory(host.Local("private"));
		await File.WriteAllTextAsync(host.Local("private/a"), "x", Token);
		File.CreateSymbolicLink(host.Local("way"), "private/a");

		(string name, SftpFileAttributes attributes) = Named(await RealPathAsync(client, "way", STAT_IF));

		Assert.Equal(("/way", UNKNOWN_TYPE), (name, attributes.Type));
		Assert.Equal(PERMISSION_DENIED, (await RealPathAsync(client, "way", STAT_ALWAYS)).Status);
	}

	// Version 6 calls a handle of the wrong kind an invalid one; before it, the request makes no sense.
	[Theory]
	[Trait("Case", "TC-SFTP6-042")]
	[InlineData(3U, BAD_MESSAGE)]
	[InlineData(6U, INVALID_HANDLE)]
	public async Task HandleOfTheWrongKind_IsAnsweredByTheVersion(uint version, uint expected)
	{
		(SftpHost host, SftpClient client) = await StartAsync(version);
		await using SftpHost owned = host;
		byte[] file = await client.CreateAsync("a", Token);
		byte[] folder = (await client.PathAsync(OPENDIR, "/", Token)).Handle;

		Assert.Equal(expected, (await client.HandleAsync(READDIR, file, Token)).Status);
		Assert.Equal(expected, (await client.ReadAsync(folder, 0, 1, Token)).Status);
		Assert.Equal(expected, await client.WriteAsync(folder, 0, [1], Token));
	}
}

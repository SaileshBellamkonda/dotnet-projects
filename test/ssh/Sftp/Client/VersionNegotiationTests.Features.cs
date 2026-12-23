// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

// Specification: draft-ietf-secsh-filexfer-04 sections 4 and 6; draft-ietf-secsh-filexfer-05 section 6;
// draft-ietf-secsh-filexfer-13 sections 5, 8 and 9. What the agreed version lets the client do.
public sealed partial class VersionNegotiationTests
{
	private const uint TEXT = 0x20;
	private const uint DELETE_ON_CLOSE = 0x800;
	private const uint TRANSLATION_ERROR = 0x800;

	private static SshSftpOpenRequest Open(SshSftpOpenOptions options, SshSftpAccessModes access = SshSftpAccessModes.Read) => new()
	{
		Access = access,
		Disposition = access == SshSftpAccessModes.Read ? SshSftpOpenDisposition.OpenExisting : SshSftpOpenDisposition.OpenOrCreate,
		Options = options,
	};

	private static async Task<string> ReadToEndAsync(ISshSftpFile file, int length, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(file);
		List<byte> all = [];
		byte[] buffer = new byte[length];
		int read;

		// The offset of a text file means nothing, so a wrong one shows that it is not used.
		while ((read = await file.ReadAsync(1000, buffer, cancellationToken)) > 0)
		{
			all.AddRange(buffer.AsSpan(0, read));
		}

		return Encoding.UTF8.GetString([.. all]);
	}

	[Theory]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	[InlineData(6)]
	[Trait("Case", "TC-SFTP6-003")]
	public async Task HighestAllowedVersion_IsOfferedAndUsed(int highest)
	{
		await using FakeSftpServer server = new() { Version = 6 };
		server.Files["/a"] = new MemoryStream(new byte[5]);
		server.Folders["/d"] = ["f"];
		await using ISshSftpClient client = await server.OpenClientAsync(Token, new SshSftpClientOptions { Enabled = true, MaximumVersion = highest });

		SshSftpAttributes attributes = await client.GetAttributesAsync("/a", followFinalLink: true, Token);
		List<SshSftpEntry> entries = await client.ReadDirectoryAsync("/d", Token).ToListAsync(Token);
		string path = await client.GetRealPathAsync("x", Token);

		await using ISshSftpFile file = await client.OpenFileAsync("/a", Open(SshSftpOpenOptions.None), Token);
		int read = await file.ReadAsync(0, new byte[16], Token);

		Assert.Equal((uint)highest, Assert.Single(server.Received(INIT)).Id);
		Assert.Equal(highest, client.Version);
		Assert.Equal(5UL, attributes.Size);
		Assert.Equal("f", Assert.Single(entries).Name);
		Assert.Equal("/users/tester/x", path);
		Assert.Equal(5, read);
	}

	// Version 6 takes a REALPATH without a control byte as one that resolves nothing, so the client asks for the check
	// that resolves what is there and does not fail for what is not (draft-ietf-secsh-filexfer-13 section 8.9).
	[Theory]
	[InlineData(3, null)]
	[InlineData(4, null)]
	[InlineData(5, null)]
	[InlineData(6, 2)]
	[Trait("Case", "TC-SFTP6-038")]
	public async Task RealPath_AsksToHaveLinksResolved(int version, int? control)
	{
		await using FakeSftpServer server = new() { Version = version };
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		_ = await client.GetRealPathAsync("x", Token);

		PeerDataReader body = Assert.Single(server.Received(REALPATH)).Read();
		Assert.Equal("x", body.ReadText());
		Assert.Equal(control, body.Remaining == 0 ? null : (int?)body.ReadByte());
		Assert.Equal(0, body.Remaining);
	}

	[Theory]
	[InlineData(4)]
	[InlineData(5)]
	[InlineData(6)]
	[Trait("Case", "TC-SFTP6-023")]
	public async Task RenameTermsAndLinks_AreSentAsTheVersionSaysOrNotAtAll(int version)
	{
		await using FakeSftpServer server = new() { Version = version };
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException? renamed = await Record.ExceptionAsync(async () =>
			await client.RenameAsync("/a", "/b", SshSftpRenameOptions.Overwrite, Token)) as SshSftpException;
		SshSftpException? hard = await Record.ExceptionAsync(async () =>
			await client.CreateHardLinkAsync("/new", "/old", Token)) as SshSftpException;
		await client.CreateSymbolicLinkAsync("/link", "/target", Token);

		Assert.Equal(version < 5 ? SshSftpStatusCode.OperationUnsupported : null, renamed?.Status);
		Assert.Equal(version < 6 ? SshSftpStatusCode.OperationUnsupported : null, hard?.Status);
		Assert.Equal(version < 5 ? 0 : 1, server.Received(RENAME).Count());

		if (version < 6)
		{
			Assert.Empty(server.Received(LINK));
			Assert.Single(server.Received(SYMBOLIC_LINK));
		}
		else
		{
			Assert.Empty(server.Received(SYMBOLIC_LINK));
			byte[][] sent = [.. server.Received(LINK).Select(request => request.Body)];
			Assert.Equal(new PeerDataWriter().WriteString("/new").WriteString("/old").WriteByte(0).ToArray(), sent[0]);
			Assert.Equal(new PeerDataWriter().WriteString("/link").WriteString("/target").WriteByte(1).ToArray(), sent[1]);
		}
	}

	[Theory]
	[InlineData("\r\n", null)]
	[InlineData("|", "|")]
	[InlineData("<|>", "<|>")]
	[Trait("Case", "TC-SFTP6-010")]
	public async Task LineEndCutBetweenReplies_IsStillConverted(string newline, string? extension)
	{
		await using FakeSftpServer server = new() { Version = 4, MaximumReadLength = 1 };

		if (extension is not null)
		{
			server.Extensions.Add(("newline", Encoding.UTF8.GetBytes(extension)));
		}

		ArgumentNullException.ThrowIfNull(newline);

		// Parts that only look like the start of a line end stay as they are, the one at the very end too.
		string part = newline[..1];
		server.Files["/a"] = new MemoryStream(Encoding.UTF8.GetBytes($"a{newline}{newline}b{part}"));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		await using ISshSftpFile file = await client.OpenFileAsync("/a", Open(SshSftpOpenOptions.Text), Token);

		string text = await ReadToEndAsync(file, 2, Token);

		string rest = newline.Length == 1 ? Environment.NewLine : part;
		Assert.Equal($"a{Environment.NewLine}{Environment.NewLine}b{rest}", text);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(7)]
	[InlineData(4096)]
	[Trait("Case", "TC-SFTP6-011")]
	public async Task LongText_ArrivesWholeAndInOrder_HoweverItIsRead(int length)
	{
		await using FakeSftpServer server = new() { Version = 4, MaximumReadLength = 100 };
		server.Extensions.Add(("newline", "|"u8.ToArray()));
		string[] lines = [.. Enumerable.Range(0, 300).Select(line => $"line {line}")];
		server.Files["/a"] = new MemoryStream(Encoding.UTF8.GetBytes(string.Join('|', lines)));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		await using ISshSftpFile file = await client.OpenFileAsync("/a", Open(SshSftpOpenOptions.Text), Token);

		string text = await ReadToEndAsync(file, length, Token);

		Assert.Equal(string.Join(Environment.NewLine, lines), text);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-011")]
	public async Task TextWrites_FollowOneAnother_WithTheServersLineEnd()
	{
		await using FakeSftpServer server = new() { Version = 4 };
		server.Extensions.Add(("newline", "|"u8.ToArray()));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		await using (ISshSftpFile file = await client.OpenFileAsync("/a", Open(SshSftpOpenOptions.Text, SshSftpAccessModes.Write), Token))
		{
			await file.WriteAsync(1000, Encoding.UTF8.GetBytes($"a{Environment.NewLine}"), Token);
			await file.WriteAsync(1000, Encoding.UTF8.GetBytes("b" + Environment.NewLine[..1]), Token);
			await file.WriteAsync(0, Encoding.UTF8.GetBytes(Environment.NewLine[1..] + "c"), Token);
			await file.WriteAsync(0, "x\r"u8.ToArray(), Token);
		}

		Assert.Equal("a|b|cx\r", Encoding.UTF8.GetString(server.Files["/a"].ToArray()));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(17)]
	[Trait("Case", "TC-SFTP6-010")]
	public async Task LineEndThatCannotBeConverted_RefusesTextOnly(int length)
	{
		await using FakeSftpServer server = new() { Version = 4 };
		server.Extensions.Add(("newline", new byte[length]));
		server.Files["/a"] = new MemoryStream();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(
			async () => await client.OpenFileAsync("/a", Open(SshSftpOpenOptions.Text), Token));

		Assert.Equal(SshSftpStatusCode.OperationUnsupported, failure.Status);
		Assert.Empty(server.Received(OPEN));
		await using ISshSftpFile file = await client.OpenFileAsync("/a", Open(SshSftpOpenOptions.None), Token);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-012")]
	public async Task TextOfVersion3_IsRefusedBeforeItIsSent()
	{
		await using FakeSftpServer server = new();
		server.Extensions.Add(("newline", "|"u8.ToArray()));
		server.Files["/a"] = new MemoryStream();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(
			async () => await client.OpenFileAsync("/a", Open(SshSftpOpenOptions.Text), Token));

		Assert.Equal(SshSftpStatusCode.OperationUnsupported, failure.Status);
		Assert.Empty(server.Received(OPEN));
		await client.RemoveFileAsync("/a", Token);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-011")]
	public async Task CancelledTextRead_LosesNothing()
	{
		await using FakeSftpServer server = new() { Version = 4 };
		server.Extensions.Add(("newline", "|"u8.ToArray()));
		// The server has moved past the first piece once it answered for it, whatever offset is asked for next.
		server.Files["/a"] = new MemoryStream("xxx|two|"u8.ToArray());
		bool hold = true;
		server.Override = request => request.Type == READ && hold ? [] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		await using ISshSftpFile file = await client.OpenFileAsync("/a", Open(SshSftpOpenOptions.Text), Token);
		using CancellationTokenSource impatient = CancellationTokenSource.CreateLinkedTokenSource(Token);
		byte[] buffer = new byte[64];

		Task<int> first = file.ReadAsync(0, buffer, impatient.Token).AsTask();
		FakeRequest asked = await server.NextAsync(READ, Token);

		// Only one is outstanding, or a short answer could not be completed in its place.
		Assert.Null(await server.NextWithinAsync(READ, TimeSpan.FromMilliseconds(200), Token));
		await impatient.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
		hold = false;
		await server.SendAsync(Data(asked.Id, "one|"u8), Token);

		string text = await ReadToEndAsync(file, 64, Token);

		Assert.Equal($"one{Environment.NewLine}two{Environment.NewLine}", text);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SFTP6-001")]
	public async Task ReplyThatSaysTheFileEnds_IsNotFollowedByAnotherRead(bool asText)
	{
		await using FakeSftpServer server = new() { Version = 6 };
		server.Extensions.Add(("supported2", Supported(TEXT, 1, 1)));
		server.Files["/a"] = new MemoryStream();
		server.Override = request => request.Type == READ ? [LastData(request.Id, "abc"u8)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		await using ISshSftpFile file = await client.OpenFileAsync("/a", Open(asText ? SshSftpOpenOptions.Text : SshSftpOpenOptions.None), Token);

		int read = await file.ReadAsync(0, new byte[64], Token);

		Assert.Equal(3, read);
		Assert.Single(server.Received(READ));
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-015")]
	public async Task ListingThatSaysItEnds_IsNotAskedForMore()
	{
		await using FakeSftpServer server = new() { Version = 6 };
		server.Folders["/d"] = [];
		server.Override = request => request.Type == READDIR
			? [new PeerDataWriter().WriteByte(NAME).WriteUInt32(request.Id).WriteUInt32(1).WriteString("f").WriteUInt32(0).WriteByte(REGULAR)
				.WriteByte(1).ToArray()]
			: null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		List<SshSftpEntry> entries = await client.ReadDirectoryAsync("/d", Token).ToListAsync(Token);

		Assert.Equal("f", Assert.Single(entries).Name);
		Assert.Single(server.Received(READDIR));
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-032")]
	public async Task NameTheServerCouldNotTranslate_IsNotTakenForAPath()
	{
		await using FakeSftpServer server = new() { Version = 6 };
		server.Override = request => request.Type == REALPATH
			? [new PeerDataWriter().WriteByte(NAME).WriteUInt32(request.Id).WriteUInt32(1).WriteString("/a?").WriteUInt32(0x200)
				.WriteByte(REGULAR).WriteUInt32(TRANSLATION_ERROR).WriteUInt32(TRANSLATION_ERROR).ToArray()]
			: null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await client.GetRealPathAsync("a", Token));

		Assert.Equal(SshSftpStatusCode.InvalidFilename, failure.Status);
	}

	[Theory]
	[InlineData(SshSftpLockModes.Read, 0x0002, true)]
	[InlineData(SshSftpLockModes.Write, 0x0004, true)]
	[InlineData(SshSftpLockModes.Read | SshSftpLockModes.Write, 0x0008, true)]
	[InlineData(SshSftpLockModes.Delete, 0x0010, true)]
	[InlineData(SshSftpLockModes.Advisory, 0x0100, true)]
	[InlineData(SshSftpLockModes.Write, 0x0002, false)]
	[InlineData(SshSftpLockModes.Read | SshSftpLockModes.Write, 0x0006, false)]
	[Trait("Case", "TC-SFTP6-028")]
	public async Task Lock_IsSentOnlyWhenTheServerListsIt(SshSftpLockModes modes, int vector, bool listed)
	{
		await using FakeSftpServer server = new() { Version = 6 };
		server.Extensions.Add(("supported2", Supported(0, 1, (ushort)vector)));
		server.Files["/a"] = new MemoryStream();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		await using ISshSftpFile file = await client.OpenFileAsync("/a", Open(SshSftpOpenOptions.None), Token);

		SshSftpException? failure = await Record.ExceptionAsync(async () => await file.LockAsync(2, 3, modes, Token)) as SshSftpException;
		await file.UnlockAsync(2, 3, Token);

		Assert.Equal(listed ? null : SshSftpStatusCode.OperationUnsupported, failure?.Status);
		Assert.Equal(listed ? 1 : 0, server.Received(BLOCK).Count());
		byte[] range = new PeerDataWriter().WriteString("h1").WriteUInt64(2).WriteUInt64(3).ToArray();
		Assert.Equal(range, Assert.Single(server.Received(UNBLOCK)).Body);

		if (listed)
		{
			Assert.Equal([.. range, .. new PeerDataWriter().WriteUInt32((uint)modes).ToArray()], Assert.Single(server.Received(BLOCK)).Body);
		}
	}

	[Theory]
	[InlineData(SshSftpOpenOptions.DeleteOnClose, true)]
	[InlineData(SshSftpOpenOptions.BlockWrite, true)]
	[InlineData(SshSftpOpenOptions.DeleteOnClose | SshSftpOpenOptions.BlockWrite, true)]
	[InlineData(SshSftpOpenOptions.BlockRead, false)]
	[InlineData(SshSftpOpenOptions.NoFollow, false)]
	[InlineData(SshSftpOpenOptions.Text, false)]
	[Trait("Case", "TC-SFTP6-028")]
	public async Task OpenTerms_AreSentOnlyWhenTheServerListsThem(SshSftpOpenOptions options, bool listed)
	{
		await using FakeSftpServer server = new() { Version = 6 };
		server.Extensions.Add(("supported2", Supported(DELETE_ON_CLOSE, 0x0005, 1)));
		server.Files["/a"] = new MemoryStream();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException? failure = await Record.ExceptionAsync(async () =>
		{
			await using ISshSftpFile file = await client.OpenFileAsync("/a", Open(options), Token);
		}) as SshSftpException;

		Assert.Equal(listed ? null : SshSftpStatusCode.OperationUnsupported, failure?.Status);
		Assert.Equal(listed ? 1 : 0, server.Received(OPEN).Count());
	}

	[Theory]
	[InlineData(SshSftpOpenOptions.Append, 0x8U, true)]
	[InlineData(SshSftpOpenOptions.BlockWrite, 0x88U, true)]
	[InlineData(SshSftpOpenOptions.None, 0U, true)]
	[InlineData(SshSftpOpenOptions.BlockRead, 0x88U, false)]
	[InlineData(SshSftpOpenOptions.Text, 0x8U, false)]
	[InlineData(SshSftpOpenOptions.BlockRead, null, true)]
	[Trait("Case", "TC-SFTP6-028")]
	public async Task OpenTermsOfVersion5_FollowTheListWhenThereIsOne(SshSftpOpenOptions options, uint? listed, bool sent)
	{
		await using FakeSftpServer server = new() { Version = 5 };

		// Without the list the server says what it cannot do when it is asked.
		if (listed is uint flags)
		{
			server.Extensions.Add(("supported", SupportedByVersion5(flags)));
		}

		server.Files["/a"] = new MemoryStream();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException? failure = await Record.ExceptionAsync(async () =>
		{
			await using ISshSftpFile file = await client.OpenFileAsync("/a", Open(options), Token);
		}) as SshSftpException;

		Assert.Equal(sent ? null : SshSftpStatusCode.OperationUnsupported, failure?.Status);
		Assert.Equal(sent ? 1 : 0, server.Received(OPEN).Count());
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-028")]
	public async Task ListOfVersion5ThatIsCutShort_OpensNothing()
	{
		await using FakeSftpServer server = new() { Version = 5 };
		server.Extensions.Add(("supported", SupportedByVersion5(0)[..11]));

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await server.OpenClientAsync(Token));

		Assert.Equal(SshSftpStatusCode.BadMessage, failure.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-041")]
	public async Task UnknownPrincipals_ReachTheCaller()
	{
		await using FakeSftpServer server = new() { Version = 6 };
		server.Override = request => request.Type == SETSTAT ? [UnknownPrincipal(request.Id, "ann@example.com")] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () =>
			await client.SetAttributesAsync("/a", new SshSftpAttributes { Owner = "ann@example.com" }, Token));

		Assert.Equal(SshSftpStatusCode.UnknownPrincipal, failure.Status);
		Assert.Equal("ann@example.com", Assert.Single(failure.UnknownPrincipals));
	}

	[Theory]
	[InlineData(5)]
	[InlineData(6)]
	[Trait("Case", "TC-SFTP6-029")]
	public async Task LockWithoutVersion6AndItsList_IsUnsupported(int version)
	{
		await using FakeSftpServer server = new() { Version = version };
		server.Files["/a"] = new MemoryStream();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		await using ISshSftpFile file = await client.OpenFileAsync("/a", Open(SshSftpOpenOptions.None), Token);

		SshSftpException locked = await Assert.ThrowsAsync<SshSftpException>(async () => await file.LockAsync(0, 1, SshSftpLockModes.Read, Token));
		SshSftpException unlocked = await Assert.ThrowsAsync<SshSftpException>(async () => await file.UnlockAsync(0, 1, Token));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await file.LockAsync(0, 1, SshSftpLockModes.None, Token));

		Assert.Equal(SshSftpStatusCode.OperationUnsupported, locked.Status);
		Assert.Equal(SshSftpStatusCode.OperationUnsupported, unlocked.Status);
		Assert.Empty(server.Received(BLOCK));
		Assert.Empty(server.Received(UNBLOCK));
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-028")]
	public async Task ListOfWhatIsSupportedThatIsCutShort_OpensNothing()
	{
		await using FakeSftpServer server = new() { Version = 6 };
		server.Extensions.Add(("supported2", Supported(0, 1, 1)[..19]));

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await server.OpenClientAsync(Token));

		Assert.Equal(SshSftpStatusCode.BadMessage, failure.Status);
		Assert.True(await server.ClientClosedAsync(Token));
	}
}

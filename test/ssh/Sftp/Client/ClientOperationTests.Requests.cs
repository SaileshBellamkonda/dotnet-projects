// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

// Specification: draft-ietf-secsh-filexfer-02 sections 6 and 7. What each operation sends and makes of the answer.
public sealed partial class ClientOperationTests
{
	private const byte READLINK = 19;
	private const byte SYMBOLIC_LINK = 20;

	private static TimeSpan Pause => TimeSpan.FromMilliseconds(100);

	private static byte[] Bytes(int length) => [.. Enumerable.Range(0, length).Select(static value => (byte)(value % 251))];

	private static (ulong Offset, int Length) Range(FakeRequest request)
	{
		PeerDataReader body = request.Read();
		_ = body.ReadString();
		ulong offset = body.ReadUInt64();

		return (offset, request.Type == READ ? (int)body.ReadUInt32() : body.ReadString().Length);
	}

	private static string[] Texts(FakeRequest request, int count)
	{
		PeerDataReader body = request.Read();

		return [.. Enumerable.Range(0, count).Select(_ => body.ReadText())];
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-040")]
	public async Task PathOperations_SendTheirRequests()
	{
		await using FakeSftpServer server = new();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		await client.CreateDirectoryAsync("/d", new SshSftpAttributes(), Token);
		await client.RenameAsync("/d", "/e", cancellationToken: Token);
		await client.RemoveDirectoryAsync("/e", Token);
		await client.RemoveFileAsync("/f", Token);
		await client.SetAttributesAsync("/g", new SshSftpAttributes { Permissions = 0x1A0 }, Token);
		SshSftpException refused = await Assert.ThrowsAsync<SshSftpException>(
			async () => await client.RenameAsync("/h", "/i", SshSftpRenameOptions.Overwrite, Token));
		Assert.Equal(SshSftpStatusCode.OperationUnsupported, refused.Status);

		Assert.Equal([MKDIR, RENAME, RMDIR, REMOVE, SETSTAT], server.Requests.Skip(1).Select(static request => request.Type));
		Assert.Equal(["/d", "/e"], Texts(Assert.Single(server.Received(RENAME)), 2));
		Assert.Equal("/e", Texts(Assert.Single(server.Received(RMDIR)), 1)[0]);
		PeerDataReader attributes = Assert.Single(server.Received(SETSTAT)).Read();
		Assert.Equal("/g", attributes.ReadText());
		Assert.Equal(0x4u, attributes.ReadUInt32());
		Assert.Equal(0x1A0u, attributes.ReadUInt32());
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-045")]
	public async Task Attributes_OfALinkAndOfWhatItPointsTo_AreAskedApart()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream(new byte[7]);
		server.Links.Add("/a");
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		Assert.Equal(SshSftpFileType.Regular, (await client.GetAttributesAsync("/a", followFinalLink: true, Token)).Type);
		Assert.Equal(SshSftpFileType.SymbolicLink, (await client.GetAttributesAsync("/a", followFinalLink: false, Token)).Type);
		Assert.Single(server.Received(STAT));
		Assert.Single(server.Received(LSTAT));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-046")]
	public async Task RealPathAndLinkTarget_AreTheOneNameOfTheReply()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == READLINK ? [Names(request.Id, 3, [("../target", REGULAR, 0)])] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		Assert.Equal("/users/tester", await client.GetRealPathAsync(".", Token));
		Assert.Equal("../target", await client.ReadLinkAsync("/a", Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-047")]
	public async Task SymbolicLink_NamesTheLinkBeforeTheTarget()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == SYMBOLIC_LINK ? [Status(request.Id, OK)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		await client.CreateSymbolicLinkAsync("/link", "/target", Token);

		Assert.Equal(["/link", "/target"], Texts(Assert.Single(server.Received(SYMBOLIC_LINK)), 2));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-052")]
	public async Task SymbolicLink_WithTheSwapOn_NamesTheTargetFirst()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == SYMBOLIC_LINK ? [Status(request.Id, OK)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token, new SshSftpClientOptions { Enabled = true, SwapSymbolicLinkPaths = true });

		await client.CreateSymbolicLinkAsync("/link", "/target", Token);

		Assert.Equal(["/target", "/link"], Texts(Assert.Single(server.Received(SYMBOLIC_LINK)), 2));
	}

	// Version 6 makes links with LINK, whose order no peer is known to differ on.
	[Fact]
	[Trait("Case", "TC-SFTP3-054")]
	public async Task SymbolicLinkOfVersion6_WithTheSwapOn_KeepsItsOrder()
	{
		await using FakeSftpServer server = new() { Version = 6 };
		server.Override = request => request.Type == LINK ? [Status(request.Id, OK)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token, new SshSftpClientOptions { Enabled = true, SwapSymbolicLinkPaths = true });

		await client.CreateSymbolicLinkAsync("/link", "/target", Token);

		Assert.Equal(["/link", "/target"], Texts(Assert.Single(server.Received(LINK)), 2));
	}

	[Theory]
	[InlineData(NO_SUCH_FILE, SshSftpStatusCode.NoSuchFile)]
	[InlineData(3u, SshSftpStatusCode.PermissionDenied)]
	[InlineData(FAILURE, SshSftpStatusCode.Failure)]
	[InlineData(OP_UNSUPPORTED, SshSftpStatusCode.OperationUnsupported)]
	[InlineData(EOF, SshSftpStatusCode.Eof)]
	[Trait("Case", "TC-SFTP3-020")]
	public async Task StatusOfTheServer_IsTheStatusOfTheFailure_AndTheClientStaysUsable(uint code, SshSftpStatusCode status)
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == STAT ? [Status(request.Id, code)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await client.GetAttributesAsync("/a", followFinalLink: true, Token));

		Assert.Equal(status, failure.Status);
		await client.RemoveFileAsync("/a", Token);
	}

	// The message is the server's: nothing in it may start a line of its own in a log.
	[Fact]
	[Trait("Case", "TC-SFTP3-020")]
	public async Task MessageOfAStatus_HasNoControlCharactersAndAnEnd()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == REMOVE
			? [new PeerDataWriter().WriteByte(STATUS).WriteUInt32(request.Id).WriteUInt32(FAILURE)
				.WriteString("a\r\nforged\u2028" + new string('x', 5000)).WriteString(string.Empty).ToArray()]
			: null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(async () => await client.RemoveFileAsync("/a", Token));

		Assert.DoesNotContain('\r', failure.Message);
		Assert.DoesNotContain('\n', failure.Message);
		Assert.DoesNotContain('\u2028', failure.Message);
		Assert.Contains("a  forged ", failure.Message, StringComparison.Ordinal);
		Assert.InRange(failure.Message.Length, 1, 400);
	}

	[Theory]
	[InlineData(0, 100, 100)]
	[InlineData(9_990, 100, 10)]
	[InlineData(10_000, 100, 0)]
	[InlineData(20_000, 100, 0)]
	[InlineData(0, 20_000, 10_000)]
	[InlineData(5, 0, 0)]
	[Trait("Case", "TC-SFTP3-036")]
	public async Task Read_FillsTheBufferUnlessTheFileEnds(int offset, int length, int expected)
	{
		byte[] content = Bytes(10_000);
		await using FakeSftpServer server = new() { MaximumReadLength = 700 };
		server.Files["/a"] = new MemoryStream(content);
		await using ISshSftpClient client = await server.OpenClientAsync(
			Token, new SshSftpClientOptions { Enabled = true, RequestLength = 1024, MaximumOutstandingRequests = 4 });
		await using ISshSftpFile file = await client.OpenFileAsync("/a", ForReading, Token);
		byte[] buffer = new byte[length];

		int read = await file.ReadAsync(offset, buffer, Token);

		Assert.Equal(expected, read);
		Assert.Equal(content.Skip(offset).Take(expected), buffer.Take(read));
		Assert.All(server.Received(READ), static request => Assert.InRange(Range(request).Length, 1, 1024));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-034")]
	public async Task LongRead_HasSeveralRequestsOutstanding()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == READ ? [] : null;
		server.Files["/a"] = new MemoryStream();
		await using ISshSftpClient client = await server.OpenClientAsync(
			Token, new SshSftpClientOptions { Enabled = true, RequestLength = 10, MaximumOutstandingRequests = 3 });
		await using ISshSftpFile file = await client.OpenFileAsync("/a", ForReading, Token);
		byte[] buffer = new byte[50];

		Task<int> read = file.ReadAsync(0, buffer, Token).AsTask();
		List<FakeRequest> first = [await server.NextAsync(READ, Token), await server.NextAsync(READ, Token), await server.NextAsync(READ, Token)];

		Assert.Null(await server.NextWithinAsync(READ, Pause, Token));
		Assert.Equal([(0UL, 10), (10UL, 10), (20UL, 10)], first.Select(Range));

		// The last one first: the bytes still land where they were asked for.
		first.Reverse();
		Queue<FakeRequest> open = new(first);

		for (int answered = 0; answered < 5; answered++)
		{
			FakeRequest request = open.Count > 0 ? open.Dequeue() : await server.NextAsync(READ, Token);
			(ulong offset, int length) = Range(request);
			await server.SendAsync(Data(request.Id, Bytes(50).AsSpan((int)offset, length)), Token);
		}

		Assert.Equal(50, await read);
		Assert.Equal(Bytes(50), buffer);
	}

	// The second part ends early: what a later part brought does not count, since it does not follow on.
	[Fact]
	[Trait("Case", "TC-SFTP3-036")]
	public async Task ReadOfAFileThatGrows_CountsOnlyWhatFollowsOn()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream();
		server.Override = request =>
		{
			if (request.Type != READ)
			{
				return null;
			}

			(ulong offset, int length) = Range(request);

			return offset == 10 ? [Status(request.Id, EOF)] : [Data(request.Id, new byte[length])];
		};
		await using ISshSftpClient client = await server.OpenClientAsync(Token, new SshSftpClientOptions { Enabled = true, RequestLength = 10 });
		await using ISshSftpFile file = await client.OpenFileAsync("/a", ForReading, Token);

		Assert.Equal(10, await file.ReadAsync(0, new byte[30], Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-037")]
	public async Task LongWrite_IsSplitInOrder_AndAGapStays()
	{
		byte[] content = Bytes(2500);
		await using FakeSftpServer server = new();
		await using ISshSftpClient client = await server.OpenClientAsync(
			Token, new SshSftpClientOptions { Enabled = true, RequestLength = 1000, MaximumOutstandingRequests = 2 });

		await using (ISshSftpFile file = await client.OpenFileAsync("/a", ForWriting, Token))
		{
			await file.WriteAsync(100, content, Token);
			await file.WriteAsync(0, ReadOnlyMemory<byte>.Empty, Token);
		}

		Assert.Equal([(100UL, 1000), (1100UL, 1000), (2100UL, 500)], server.Received(WRITE).Select(Range));
		Assert.Equal([.. new byte[100], .. content], server.Files["/a"].ToArray());
	}

	[Theory]
	[InlineData(SshSftpOpenDisposition.CreateNew, SshSftpOpenOptions.None, 0x2Au)]
	[InlineData(SshSftpOpenDisposition.OpenOrCreate, SshSftpOpenOptions.Append, 0x0Eu)]
	[Trait("Case", "TC-SFTP3-039")]
	public async Task OpenFlags_SayWhatWasAsked(SshSftpOpenDisposition disposition, SshSftpOpenOptions options, uint flags)
	{
		await using FakeSftpServer server = new();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		SshSftpOpenRequest request = new() { Access = SshSftpAccessModes.Write, Disposition = disposition, Options = options };

		await using ISshSftpFile file = await client.OpenFileAsync("/a", request, Token);

		PeerDataReader body = Assert.Single(server.Received(OPEN)).Read();
		Assert.Equal("/a", body.ReadText());
		Assert.Equal(flags, body.ReadUInt32());
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-048")]
	public async Task AttributesOfAnOpenFile_AreReadAndSetThroughItsHandle()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream(new byte[9]);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		await using ISshSftpFile file = await client.OpenFileAsync("/a", ForReading, Token);

		Assert.Equal(9UL, (await file.GetAttributesAsync(Token)).Size);
		await file.SetAttributesAsync(new SshSftpAttributes { Size = 0 }, Token);

		Assert.Equal("h1", Assert.Single(server.Received(FSETSTAT)).Read().ReadText());
		SshSftpException locked = await Assert.ThrowsAsync<SshSftpException>(async () => await file.LockAsync(0, 1, SshSftpLockModes.Write, Token));
		Assert.Equal(SshSftpStatusCode.OperationUnsupported, locked.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-012")]
	public async Task RequestsOnOneFile_GoInTheOrderOfTheCalls()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == WRITE ? [] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(
			Token, new SshSftpClientOptions { Enabled = true, RequestLength = 10, MaximumOutstandingRequests = 2 });
		ISshSftpFile file = await client.OpenFileAsync("/a", ForWriting, Token);

		Task first = file.WriteAsync(0, new byte[50], Token).AsTask();
		Task second = file.WriteAsync(500, new byte[10], Token).AsTask();
		Task third = file.WriteAsync(900, new byte[10], Token).AsTask();
		List<ulong> offsets = [];

		while (offsets.Count < 7)
		{
			FakeRequest request = await server.NextAsync(WRITE, Token);
			offsets.Add(Range(request).Offset);
			await server.SendAsync(Status(request.Id, OK), Token);
		}

		await Task.WhenAll(first, second, third);
		Assert.Equal([0, 10, 20, 30, 40, 500, 900], offsets);
		await file.DisposeAsync();
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-016")]
	public async Task ClosedFile_SendsNothingMore_AndIsClosedOnce()
	{
		await using FakeSftpServer server = new();
		server.Files["/a"] = new MemoryStream(new byte[9]);
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		ISshSftpFile file = await client.OpenFileAsync("/a", ForReading, Token);

		await file.DisposeAsync();
		await file.DisposeAsync();

		await Assert.ThrowsAsync<ObjectDisposedException>(async () => await file.ReadAsync(0, new byte[1], Token));
		await Assert.ThrowsAsync<ObjectDisposedException>(async () => await file.WriteAsync(0, new byte[1], Token));
		await Assert.ThrowsAsync<ObjectDisposedException>(async () => await file.GetAttributesAsync(Token));
		Assert.Equal(CLOSE, server.Requests.Last().Type);
		Assert.Single(server.Received(CLOSE));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-SFTP3-016")]
	public async Task FailedClose_IsReportedWhereDataCanBeLost(bool written)
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == CLOSE ? [Status(request.Id, FAILURE)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		ISshSftpFile file = await client.OpenFileAsync("/a", ForWriting, Token);

		if (written)
		{
			await file.WriteAsync(0, new byte[3], Token);
		}

		Exception? failure = await Record.ExceptionAsync(async () => await file.DisposeAsync());

		Assert.Equal(written, failure is SshSftpException);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-044")]
	public async Task Listing_GoesOnUntilTheEnd_AndClosesItsHandle()
	{
		await using FakeSftpServer server = new();
		server.Folders["/data"] = [];
		int reads = 0;
		server.Override = request => request.Type == READDIR && ++reads < 4
			? [Names(request.Id, 3, [($"n{reads}", REGULAR, 0), ($"m{reads}", DIRECTORY, 0)])]
			: request.Type == READDIR ? [Status(request.Id, EOF)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		List<SshSftpEntry> entries = await client.ReadDirectoryAsync("/data", Token).ToListAsync(Token);

		Assert.Equal(["n1", "m1", "n2", "m2", "n3", "m3"], entries.Select(static entry => entry.Name));
		Assert.Equal(CLOSE, server.Requests.Last().Type);
	}
}

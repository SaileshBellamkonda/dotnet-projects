// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

// Specification: draft-ietf-secsh-filexfer-02 sections 6.5 to 6.11. Folders from a server that is not trusted, into a
// local folder that can hold links.
public sealed partial class TransferTests
{
	private const string PART = ".sftp-part";

	private string Target => _local.CreateSubdirectory("target").FullName;

	// A folder beside the target, which nothing may reach.
	private string Outside => _local.CreateSubdirectory("outside").FullName;

	private static SshSftpTransferOptions Following { get; } = new() { FollowLinks = true };

	private static void Link(string path, string target, bool folder)
	{
		try
		{
			_ = folder ? Directory.CreateSymbolicLink(path, target) : File.CreateSymbolicLink(path, target);
		}
		catch (IOException failure) when (OperatingSystem.IsWindows())
		{
			Assert.Skip($"This system makes no links: {failure.Message}");
		}
	}

	private static List<string> Below(string folder) =>
	[
		.. Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories)
			.Select(path => Path.GetRelativePath(folder, path).Replace('\\', '/'))
			.Order(StringComparer.Ordinal),
	];

	private static FakeSftpServer Tree(params (string Path, string Content)[] files)
	{
		FakeSftpServer server = new();
		server.Folders["/data"] = [];

		foreach ((string path, string content) in files)
		{
			string[] parts = path.Split('/');
			string folder = "/data";

			foreach (string part in parts[..^1])
			{
				if (!server.Folders[folder].Contains(part))
				{
					server.Folders[folder].Add(part);
				}

				folder = $"{folder}/{part}";
				server.Folders.TryAdd(folder, []);
			}

			server.Folders[folder].Add(parts[^1]);
			server.Files[$"/data/{path}"] = new MemoryStream(Encoding.UTF8.GetBytes(content));
		}

		return server;
	}

	private async Task<SshSftpTransferException> RefusedDownloadAsync(FakeSftpServer server, string target, SshSftpTransferOptions? options = null)
	{
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		return await Assert.ThrowsAsync<SshSftpTransferException>(
			async () => await client.DownloadDirectoryAsync("/data", target, options, cancellationToken: Token));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SFTPSRV-038")]
	public async Task LinkToAFolderInTheTarget_IsNotWrittenThrough(bool follow)
	{
		await using FakeSftpServer server = Tree(("sub/b.txt", "b"));
		string target = Target;
		string outside = Outside;
		Link(Path.Combine(target, "sub"), outside, folder: true);

		_ = await RefusedDownloadAsync(server, target, new SshSftpTransferOptions { FollowLinks = follow });

		Assert.Empty(Directory.EnumerateFileSystemEntries(outside));
		Assert.Empty(server.Received(OPEN));
	}

	[Theory]
	[InlineData("a.txt", false, false)]
	[InlineData("a.txt" + PART, false, false)]
	[InlineData("a.txt" + PART, false, true)]
	[InlineData("a.txt" + PART, true, false)]
	[InlineData("a.txt" + PART, true, true)]
	[Trait("Case", "TC-SFTPSRV-038")]
	public async Task LinkWhereAFileWouldGo_IsNotWrittenThrough(string name, bool dangling, bool resume)
	{
		await using FakeSftpServer server = Tree(("a.txt", "from the server"));
		string target = Target;
		string outside = Path.Combine(Outside, "kept");

		if (!dangling)
		{
			await File.WriteAllTextAsync(outside, "kept", Token);
		}

		Link(Path.Combine(target, name), outside, folder: false);

		_ = await RefusedDownloadAsync(server, target, new SshSftpTransferOptions { Resume = resume });

		Assert.Equal(!dangling, File.Exists(outside));

		if (!dangling)
		{
			Assert.Equal("kept", await File.ReadAllTextAsync(outside, Token));
		}
	}

	[Theory]
	[InlineData(new byte[] { 0x61, 0xFF })]
	[InlineData(new byte[] { 0x61, 0x00 })]
	[InlineData(new byte[0])]
	[Trait("Case", "TC-SFTPSRV-038")]
	public async Task NameThatNamesNoFile_RefusesTheFolder(byte[] name)
	{
		await using FakeSftpServer server = Tree(("ok.txt", "x"));
		bool listed = false;
		server.Override = request =>
		{
			if (request.Type != READDIR)
			{
				return null;
			}

			if (listed)
			{
				return [Status(request.Id, EOF)];
			}

			listed = true;

			return
			[
				new PeerDataWriter().WriteByte(NAME).WriteUInt32(request.Id).WriteUInt32(2)
					.WriteString("ok.txt").WriteString("x").WriteUInt32(0x4).WriteUInt32(0x81A4)
					.WriteString(name).WriteString("x").WriteUInt32(0x4).WriteUInt32(0x81A4).ToArray(),
			];
		};
		string target = Target;

		_ = await RefusedDownloadAsync(server, target);

		Assert.Empty(Directory.EnumerateFileSystemEntries(target));
		Assert.Empty(server.Received(OPEN));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-038")]
	public async Task SameNameTwice_RefusesTheFolder()
	{
		await using FakeSftpServer server = new();
		server.Folders["/data"] = ["a", "a"];
		server.Files["/data/a"] = new MemoryStream("x"u8.ToArray());
		string target = Target;

		_ = await RefusedDownloadAsync(server, target);

		Assert.Empty(server.Received(OPEN));
	}

	// A server that lists these without end lists nothing that counts against a limit.
	[Theory]
	[InlineData(".")]
	[InlineData("..")]
	[Trait("Case", "TC-SFTPSRV-038")]
	public async Task DotEntryListedTwice_RefusesTheFolder(string name)
	{
		await using FakeSftpServer server = new();
		server.Folders["/data"] = [name, name];
		string target = Target;

		_ = await RefusedDownloadAsync(server, target);
	}

	// The longest names leave no room for the end of a partial file.
	[Theory]
	[InlineData('a', 255)]
	[InlineData('\u00e9', 125)]
	[Trait("Case", "TC-SFTPSRV-037")]
	public async Task LongName_IsDownloadedAndUploaded(char letter, int count)
	{
		string name = new(letter, count);
		await using FakeSftpServer server = Tree((name, "whole"));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		string target = Target;

		await client.DownloadDirectoryAsync("/data", target, cancellationToken: Token);
		await client.UploadDirectoryAsync(target, "/copy", cancellationToken: Token);

		Assert.Equal([name], Below(target));
		Assert.Equal("whole", Text(server, $"/copy/{name}"));
		Assert.All(server.Received(RENAME), request => Assert.True(Encoding.UTF8.GetByteCount(RenamedFrom(request)) <= "/copy/".Length + 255));
	}

	private static string RenamedFrom(FakeRequest request) => request.Read().ReadText();

	// Both names would be one file where case does not tell files apart.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-037")]
	public async Task NamesThatDifferInCaseOnly_AreTwoFilesOrNone()
	{
		await using FakeSftpServer server = Tree(("a", "lower"), ("A", "upper"));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		string target = Target;

		Exception? failure = await Record.ExceptionAsync(async () => await client.DownloadDirectoryAsync("/data", target, cancellationToken: Token));

		if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
		{
			Assert.IsType<SshSftpTransferException>(failure);
		}
		else
		{
			Assert.Null(failure);
			Assert.Equal(["A", "a"], Below(target));
		}
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-037")]
	public async Task PartialFilesOfTheServer_AreNotTakenForFiles()
	{
		await using FakeSftpServer server = Tree(("a", "whole"), ("a" + PART, "half"), ("b.SFTP-PART", "half"));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		string target = Target;

		await client.DownloadDirectoryAsync("/data", target, cancellationToken: Token);

		Assert.Equal(["a"], Below(target));
		Assert.Equal("whole", await File.ReadAllTextAsync(Path.Combine(target, "a"), Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-034")]
	public async Task FileThatFails_IsLeftAsAPartOnly()
	{
		await using FakeSftpServer server = Tree(("a.txt", new string('x', 2 * CHUNK)));
		server.Override = request => request.Type == READ && OffsetOf(request) == CHUNK ? [Status(request.Id, FAILURE)] : null;
		string target = Target;
		string file = Path.Combine(target, "a.txt");
		await File.WriteAllTextAsync(file, "old", Token);

		SshSftpTransferException failure = await RefusedDownloadAsync(server, target);

		Assert.Equal("/data/a.txt", failure.RemotePath);
		Assert.Equal(CHUNK, failure.ConfirmedLength);
		Assert.Equal("old", await File.ReadAllTextAsync(file, Token));
		Assert.Equal(CHUNK, new FileInfo(file + PART).Length);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-039")]
	public async Task FollowedLinks_AreCopiedUnlessTheyLeadBack()
	{
		await using FakeSftpServer server = Tree(("sub/b.txt", "b"), ("other/c.txt", "c"));

		// To the folder above, to each other, to a file, to a folder beside it and to nothing.
		foreach ((string link, string leads) in ((string, string)[])[
			("/data/sub/up", "/data"), ("/data/sub/over", "/data/other"), ("/data/other/back", "/data/sub"),
			("/data/sub/file", "/data/other/c.txt"), ("/data/sub/gone", "/data/none")])
		{
			server.Links.Add(link);
			server.Targets[link] = leads;
			int slash = link.LastIndexOf('/');
			server.Folders[link[..slash]].Add(link[(slash + 1)..]);
		}

		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		string target = Target;

		await client.DownloadDirectoryAsync("/data", target, Following, cancellationToken: Token);

		List<string> copied = Below(target);
		Assert.Contains("sub/over/c.txt", copied);
		Assert.Contains("sub/file", copied);
		Assert.Contains("other/back/b.txt", copied);
		Assert.DoesNotContain("sub/up", copied);
		Assert.DoesNotContain("sub/over/back", copied);
		Assert.DoesNotContain("sub/gone", copied);
	}

	[Theory]
	[InlineData(3, false)]
	[InlineData(2, true)]
	[Trait("Case", "TC-SFTPSRV-039")]
	public async Task TreeDeeperThanTheLimit_Fails(int depth, bool refused)
	{
		await using FakeSftpServer server = Tree(("d/d/d/a", "x"));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		SshSftpTransferOptions options = new() { MaximumDepth = depth };

		Exception? failure = await Record.ExceptionAsync(async () => await client.DownloadDirectoryAsync("/data", Target, options, cancellationToken: Token));

		Assert.Equal(refused, failure is SshSftpTransferException);
		Assert.Equal(!refused, File.Exists(Path.Combine(Target, "d", "d", "d", "a")));
	}

	[Theory]
	[InlineData(4, false)]
	[InlineData(3, true)]
	[Trait("Case", "TC-SFTPSRV-039")]
	public async Task TreeWithMoreEntriesThanTheLimit_Fails(int entries, bool refused)
	{
		await using FakeSftpServer server = Tree(("d/a", "x"), ("d/b", "x"), ("d/c", "x"));
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		SshSftpTransferOptions options = new() { MaximumEntries = entries };

		Exception? failure = await Record.ExceptionAsync(async () => await client.DownloadDirectoryAsync("/data", Target, options, cancellationToken: Token));

		Assert.Equal(refused, failure is SshSftpTransferException);
		Assert.Equal(!refused, server.Received(OPEN).Any());
	}

	[Theory]
	[InlineData(1)]
	[InlineData(3)]
	[Trait("Case", "TC-SFTPSRV-033")]
	public async Task FolderTransfer_HoldsNoMoreFilesOpenThanAsked(int parallel)
	{
		await using FakeSftpServer server = Tree([.. Enumerable.Range(0, 12).Select(index => ($"f{index}", "x"))]);
		int open = 0;
		int most = 0;
		List<FakeRequest> held = [];

		// Replies to opens are held back until as many are there as can be at once.
		server.Override = request =>
		{
			if (request.Type == OPEN)
			{
				most = Math.Max(most, ++open);
			}
			else if (request.Type == CLOSE && request.Read().ReadText() != "h1")
			{
				open--;
			}

			return null;
		};
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		await client.DownloadDirectoryAsync("/data", Target, new SshSftpTransferOptions { MaximumParallelFiles = parallel }, cancellationToken: Token);

		Assert.InRange(most, 1, parallel);
		Assert.Equal(12, Below(Target).Count);
	}

	// The listing that waits is what the failure stops: what is thrown is still the failure.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-034")]
	public async Task FileThatFailsBesideAListing_IsWhatTheTransferThrows()
	{
		await using FakeSftpServer server = Tree(("a", "x"), ("d/x", "x"));
		server.Override = request => request.Type switch
		{
			OPENDIR when request.Read().ReadText() == "/data/d" => [],
			READ => [Status(request.Id, FAILURE)],
			_ => null,
		};
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		SshSftpTransferException failure = await Assert.ThrowsAsync<SshSftpTransferException>(
			async () => await client.DownloadDirectoryAsync("/data", Target, cancellationToken: Token));

		Assert.Equal("/data/a", failure.RemotePath);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-033")]
	public async Task FilesMovingAtOnce_ShareTheRequestLimitOfTheClient()
	{
		await using FakeSftpServer server = Tree([.. Enumerable.Range(0, 4).Select(index => ($"f{index}", new string('x', 20 * CHUNK)))]);
		server.Override = request => request.Type == READ ? [] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token, new SshSftpClientOptions { Enabled = true, MaximumOutstandingRequests = 8 });
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);

		Task download = client.DownloadDirectoryAsync("/data", Target, cancellationToken: cancel.Token).AsTask();
		_ = await server.NextAsync(READ, Token);

		while (await server.NextWithinAsync(READ, Pause, Token) is not null)
		{
		}

		Assert.InRange(server.Received(READ).Count(), 1, 8);
		await cancel.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => download);
	}

	[Theory]
	[InlineData(0, 64, 100)]
	[InlineData(4, 0, 100)]
	[InlineData(4, 64, 0)]
	[Trait("Case", "TC-SFTPSRV-033")]
	public async Task LimitBelowOne_IsAWrongArgument(int parallel, int depth, int entries)
	{
		await using FakeSftpServer server = new();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		SshSftpTransferOptions options = new() { MaximumParallelFiles = parallel, MaximumDepth = depth, MaximumEntries = entries };

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await client.DownloadDirectoryAsync("/data", Target, options, cancellationToken: Token));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await client.UploadDirectoryAsync(Target, "/data", options, cancellationToken: Token));

		Assert.Empty(server.Received(OPENDIR));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-040")]
	public async Task CancelledFolderTransfer_ClosesWhatItOpened()
	{
		await using FakeSftpServer server = Tree([.. Enumerable.Range(0, 8).Select(index => ($"f{index}", "x"))]);
		server.Override = request => request.Type == READ ? [] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);

		Task download = client.DownloadDirectoryAsync("/data", Target, cancellationToken: cancel.Token).AsTask();
		_ = await server.NextAsync(READ, Token);

		while (await server.NextWithinAsync(READ, Pause, Token) is not null)
		{
		}

		await cancel.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => download);

		while (await server.NextWithinAsync(CLOSE, Pause, Token) is not null)
		{
		}

		// The listing and every file that was opened.
		Assert.Equal(server.Received(OPEN).Count() + server.Received(OPENDIR).Count(), server.Received(CLOSE).Count());
	}
}

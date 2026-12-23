// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Text;

using GoldBull.Ssh.Sftp.Client.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Client.Tests.Doubles.SftpPackets;

namespace GoldBull.Ssh.Sftp.Client.Tests;

// Specification: draft-ietf-secsh-filexfer-02 sections 6.3 to 6.6. Local folders to a server.
public sealed partial class TransferTests
{
	private string Source()
	{
		string source = _local.CreateSubdirectory("source").FullName;
		_ = Directory.CreateDirectory(Path.Combine(source, "sub"));
		File.WriteAllText(Path.Combine(source, "a.txt"), "a");
		File.WriteAllText(Path.Combine(source, "sub", "b.txt"), "b");
		File.WriteAllText(Path.Combine(source, "c" + PART), "half");

		return source;
	}

	private static string Text(FakeSftpServer server, string path) => Encoding.UTF8.GetString(server.Files[path].ToArray());

	[Theory]
	[InlineData(3)]
	[InlineData(6)]
	[Trait("Case", "TC-SFTPSRV-037")]
	public async Task FolderUpload_CopiesTheTreeAndReplacesWhatIsThere(int version)
	{
		await using FakeSftpServer server = new() { Version = version };
		server.Folders["/data"] = [];
		server.Files["/data/a.txt"] = new MemoryStream("old"u8.ToArray());
		await using ISshSftpClient client = await server.OpenClientAsync(Token);

		await client.UploadDirectoryAsync(Source(), "/data", cancellationToken: Token);

		Assert.Equal(["/data/a.txt", "/data/sub/b.txt"], server.Files.Keys.Order(StringComparer.Ordinal));
		Assert.Equal("a", Text(server, "/data/a.txt"));
		Assert.Equal("b", Text(server, "/data/sub/b.txt"));
		Assert.True(server.Folders.ContainsKey("/data/sub"));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-034")]
	public async Task FolderUploadThatFails_LeavesPartsOnly()
	{
		await using FakeSftpServer server = new();
		server.Override = request => request.Type == WRITE ? [Status(request.Id, FAILURE)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		string source = Source();

		SshSftpTransferException failure = await Assert.ThrowsAsync<SshSftpTransferException>(
			async () => await client.UploadDirectoryAsync(source, "/data", cancellationToken: Token));

		Assert.StartsWith("/data/", failure.RemotePath, StringComparison.Ordinal);
		Assert.All(server.Files.Keys, path => Assert.EndsWith(PART, path, StringComparison.Ordinal));
		Assert.Empty(server.Received(RENAME));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-037")]
	public async Task FolderUploadOntoAFile_Fails()
	{
		await using FakeSftpServer server = new();
		server.Files["/data"] = new MemoryStream();
		server.Override = request => request.Type == MKDIR ? [Status(request.Id, FAILURE)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		string source = Source();

		SshSftpTransferException failure = await Assert.ThrowsAsync<SshSftpTransferException>(
			async () => await client.UploadDirectoryAsync(source, "/data", cancellationToken: Token));

		Assert.Equal("/data", failure.RemotePath);
		Assert.Empty(server.Received(OPEN));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SFTPSRV-039")]
	public async Task FolderUpload_SkipsLocalLinksOrFollowsThemWithoutALoop(bool follow)
	{
		await using FakeSftpServer server = new();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		string source = Source();
		string outside = Outside;
		await File.WriteAllTextAsync(Path.Combine(outside, "o.txt"), "o", Token);
		Link(Path.Combine(source, "sub", "up"), source, folder: true);
		Link(Path.Combine(source, "sub", "here"), Path.Combine(source, "sub"), folder: true);
		Link(Path.Combine(source, "beside"), outside, folder: true);
		Link(Path.Combine(source, "one.txt"), Path.Combine(outside, "o.txt"), folder: false);
		Link(Path.Combine(source, "gone"), Path.Combine(outside, "none"), folder: false);
		Link(Path.Combine(source, "self"), "self", folder: false);

		await client.UploadDirectoryAsync(source, "/data", new SshSftpTransferOptions { FollowLinks = follow }, cancellationToken: Token);

		string[] expected = follow
			? ["/data/a.txt", "/data/beside/o.txt", "/data/one.txt", "/data/sub/b.txt"]
			: ["/data/a.txt", "/data/sub/b.txt"];
		Assert.Equal(expected, server.Files.Keys.Order(StringComparer.Ordinal));
	}

	// A name that is not text cannot be opened by the name it is listed under. It is not to be left out silently.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-037")]
	public async Task LocalNameThatIsNotText_FailsTheUpload()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux keeps names that are not text.");
		await using FakeSftpServer server = new();
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		string source = _local.CreateSubdirectory("source").FullName;
		await ShellAsync("printf x > \"$(printf 'a\\377')\"", source);

		try
		{
			await Assert.ThrowsAnyAsync<IOException>(async () => await client.UploadDirectoryAsync(source, "/data", cancellationToken: Token));
		}
		finally
		{
			// .NET cannot delete it either, so the shell does.
			await ShellAsync("rm \"$(printf 'a\\377')\"", source);
		}
	}

	private async Task ShellAsync(string command, string folder)
	{
		ProcessStartInfo shell = new("/bin/sh", ["-c", command]) { WorkingDirectory = folder };
		using Process made = Process.Start(shell)!;
		await made.WaitForExitAsync(Token);
		Assert.Equal(0, made.ExitCode);
	}

	[Theory]
	[InlineData(3, 2U, true)]
	[InlineData(6, 21U, true)]
	[InlineData(3, 3U, false)]
	[Trait("Case", "TC-SFTPSRV-039")]
	public async Task FollowedLinkThatCannotBeDescribed_IsSkippedOnlyWhenItLeadsNowhere(int version, uint status, bool skipped)
	{
		await using FakeSftpServer server = Tree(("a", "x"));
		server.Version = version;
		server.Folders["/data"].Add("link");
		server.Links.Add("/data/link");
		server.Override = request => request.Type == STAT && request.Read().ReadText() == "/data/link" ? [Status(request.Id, status)] : null;
		await using ISshSftpClient client = await server.OpenClientAsync(Token);
		string target = Target;

		Exception? failure = await Record.ExceptionAsync(async () => await client.DownloadDirectoryAsync("/data", target, Following, cancellationToken: Token));

		Assert.Equal(!skipped, failure is SshSftpTransferException);
		Assert.False(File.Exists(Path.Combine(target, "link")));
	}
}

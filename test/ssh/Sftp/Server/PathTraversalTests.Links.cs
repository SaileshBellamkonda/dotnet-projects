// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// Specification: draft-ietf-secsh-filexfer-02 sections 6.2, 6.3, 6.5, 6.9 and 6.10. What links, names and special
// files of the disk cannot be used for.
public sealed partial class PathTraversalTests
{
	private const string UNIX = "The case is about links and modes of Unix.";

	private static void AssertOnlyTheSecretIsOutside(SftpHost host, string secret)
	{
		Assert.Equal([secret], Directory.EnumerateFileSystemEntries(host.Outside));
		Assert.Equal("secret", File.ReadAllText(secret));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-004")]
	public async Task RequestsThroughALinkThatLeaves_ChangeNothingOutside()
	{
		(SftpHost host, SftpClient client, string secret) = await StartAsync(6);
		await using SftpHost owned = host;
		Directory.CreateSymbolicLink(host.Local("out"), host.Outside);
		await File.WriteAllTextAsync(host.Local("own"), "own", Token);

		SftpReply[] replies =
		[
			await client.PathAsync(REMOVE, "out/secret", Token),
			await client.PathAsync(RMDIR, "out/secret", Token),
			await client.PathAsync(OPENDIR, "out", Token),
			await client.RequestAsync(RENAME, Token, fields => fields.WriteString("out/secret").WriteString("taken").WriteUInt32(0)),
			await client.RequestAsync(RENAME, Token, fields => fields.WriteString("own").WriteString("out/secret").WriteUInt32(0x1)),
			await client.RequestAsync(MKDIR, Token, fields => fields.WriteString("out/d").WriteUInt32(0).WriteByte(2)),
			await client.OpenFileAsync("out/new", ACE_WRITE_DATA, CREATE_NEW, Token),
			await client.OpenFileAsync("out/secret", ACE_WRITE_DATA, CREATE_TRUNCATE, Token),
			await client.RequestAsync(SETSTAT, Token, fields => fields.WriteString("out/secret").WriteUInt32(0x1).WriteByte(1).WriteUInt64(0)),
			// Version 6 makes symbolic links with LINK.
			await client.RequestAsync(LINK, Token, fields => fields.WriteString("out/l").WriteString("x").WriteByte(1)),
			await client.RequestAsync(LINK, Token, fields => fields.WriteString("copy").WriteString("out/secret").WriteByte(0)),
			await client.RequestAsync(LINK, Token, fields => fields.WriteString("out/copy").WriteString("own").WriteByte(0)),
		];

		Assert.All(replies, static reply => Assert.Equal(PERMISSION_DENIED, reply.Status));
		AssertOnlyTheSecretIsOutside(host, secret);
		Assert.Equal("own", await File.ReadAllTextAsync(host.Local("own"), Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-006")]
	public async Task FolderSwappedForALink_NeverChangesAnOutsideFile()
	{
		(SftpHost host, SftpClient client, string secret) = await StartAsync();
		await using SftpHost owned = host;
		string folder = host.Local("d");
		string aside = host.Local("aside");
		Directory.CreateDirectory(folder);
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(Token);

		Task swapping = Task.Run(() =>
		{
			while (!stop.IsCancellationRequested)
			{
				Directory.Move(folder, aside);
				Directory.CreateSymbolicLink(folder, host.Outside);
				Directory.Delete(folder);
				Directory.Move(aside, folder);
			}
		}, Token);

		for (int attempt = 0; attempt < 300; attempt++)
		{
			SftpReply opened = await client.OpenFileAsync("d/secret", FXF_WRITE | FXF_CREAT | FXF_TRUNC, Token);

			if (opened.Type == HANDLE)
			{
				_ = await client.WriteAsync(opened.Handle, 0, "written"u8.ToArray(), Token);
				_ = await client.HandleAsync(CLOSE, opened.Handle, Token);
			}

			_ = await client.RequestAsync(MKDIR, Token, fields => fields.WriteString("d/made").WriteUInt32(0));
			_ = await client.PathAsync(RMDIR, "d/made", Token);
			_ = await client.SetAttributesAsync("d/secret", Token, permissions: 0x1FF);
			_ = await client.PathAsync(REMOVE, "d/secret", Token);
		}

		await stop.CancelAsync();
		await swapping;

		AssertOnlyTheSecretIsOutside(host, secret);

		if (!OperatingSystem.IsWindows())
		{
			Assert.False(File.GetUnixFileMode(secret).HasFlag(UnixFileMode.OtherWrite));
		}
	}

	// The name itself changes between a file and a link, so it can be a link at the very moment it is opened.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-006")]
	public async Task FileSwappedForALink_NeverOpensAnOutsideFile()
	{
		(SftpHost host, SftpClient client, string secret) = await StartAsync();
		await using SftpHost owned = host;
		string file = host.Local("f");
		string spare = host.Local("spare");
		await File.WriteAllTextAsync(file, "inside", Token);
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(Token);

		Task swapping = Task.Run(() =>
		{
			while (!stop.IsCancellationRequested)
			{
				File.CreateSymbolicLink(spare, secret);
				File.Move(spare, file, overwrite: true);
				File.WriteAllText(spare, "inside");
				File.Move(spare, file, overwrite: true);
			}
		}, Token);

		for (int attempt = 0; attempt < 2000; attempt++)
		{
			SftpReply reply = await client.OpenFileAsync("f", FXF_READ, Token);

			if (reply.Type == HANDLE)
			{
				SftpReply data = await client.ReadAsync(reply.Handle, 0, 16, Token);
				Assert.Equal("inside"u8.ToArray(), data.Data);
				_ = await client.HandleAsync(CLOSE, reply.Handle, Token);
			}
		}

		await stop.CancelAsync();
		await swapping;
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-005")]
	public async Task AbsoluteLinkTheClientMakes_LeadsInsideTheRoot()
	{
		(SftpHost host, SftpClient client, _) = await StartAsync();
		await using SftpHost owned = host;
		Assert.SkipWhen(OperatingSystem.IsWindows(), UNIX);
		await File.WriteAllTextAsync(host.Local("a"), "inside", Token);

		Assert.Equal(OK, (await client.RequestAsync(SYMLINK, Token, fields => fields.WriteString("link").WriteString("/a"))).Status);

		Assert.Equal("/a", (await client.PathAsync(READLINK, "link", Token)).Name);
		byte[] handle = (await client.OpenFileAsync("link", FXF_READ, Token)).Handle;
		Assert.Equal("inside"u8.ToArray(), (await client.ReadAsync(handle, 0, 16, Token)).Data);
		Assert.Equal(host.Local("a"), new FileInfo(host.Local("link")).LinkTarget);
	}

	// The two paths as filexfer-02 section 6.10 prints them, and the other way round for a client that sends them so.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SFTP3-053")]
	public async Task SymbolicLink_TakesThePathsInTheOrderOfTheSetting(bool swapped)
	{
		SftpHostSettings settings = new() { Options = options => options.SwapSymbolicLinkPaths = swapped };
		await using SftpHost host = await SftpHost.StartAsync(Token, settings);
		SftpClient client = await host.OpenAsync(Token);
		Assert.SkipWhen(OperatingSystem.IsWindows(), UNIX);
		(string first, string second) = swapped ? ("a", "link") : ("link", "a");

		Assert.Equal(OK, (await client.RequestAsync(SYMLINK, Token, fields => fields.WriteString(first).WriteString(second))).Status);

		Assert.Equal("a", new FileInfo(host.Local("link")).LinkTarget);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-054")]
	public async Task LinkOfVersion6_WithTheSwapOn_KeepsItsOrder()
	{
		SftpHostSettings settings = new() { Options = static options => options.SwapSymbolicLinkPaths = true };
		await using SftpHost host = await SftpHost.StartAsync(Token, settings);
		SftpClient client = await host.OpenAsync(Token, 6);
		Assert.SkipWhen(OperatingSystem.IsWindows(), UNIX);

		Assert.Equal(OK, (await client.RequestAsync(LINK, Token, fields => fields.WriteString("link").WriteString("a").WriteByte(1))).Status);

		Assert.Equal("a", new FileInfo(host.Local("link")).LinkTarget);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-046")]
	public async Task ReadlinkOfAnAbsoluteLinkOfTheDisk_GivesNoHostPath()
	{
		(SftpHost host, SftpClient client, _) = await StartAsync();
		await using SftpHost owned = host;
		Directory.CreateDirectory(host.Local("d"));
		File.CreateSymbolicLink(host.Local("link"), host.Local("d/a"));

		Assert.Equal("/d/a", (await client.PathAsync(READLINK, "link", Token)).Name);
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-004")]
	[InlineData("absolute")]
	[InlineData("relative")]
	[InlineData("sibling")]
	public async Task ReadlinkOfALinkThatLeaves_IsDenied(string kind)
	{
		(SftpHost host, SftpClient client, string secret) = await StartAsync();
		await using SftpHost owned = host;
		string target = kind switch
		{
			"absolute" => secret,
			"relative" => "../outside/secret",
			// A folder beside the root whose name starts with that of the root is not below it.
			_ => host.Root + "-other/file",
		};
		File.CreateSymbolicLink(host.Local("link"), target);

		Assert.Equal(PERMISSION_DENIED, (await client.PathAsync(READLINK, "link", Token)).Status);
		Assert.Equal(PERMISSION_DENIED, (await client.OpenFileAsync("link", FXF_READ, Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-004")]
	public async Task LinksInACircle_AreRefused()
	{
		(SftpHost host, SftpClient client, _) = await StartAsync(6);
		await using SftpHost owned = host;
		File.CreateSymbolicLink(host.Local("a"), "b");
		File.CreateSymbolicLink(host.Local("b"), "a");

		Assert.Equal(LINK_LOOP, (await client.OpenFileAsync("a", ACE_READ_DATA, OPEN_EXISTING, Token)).Status);
	}

	// Opening one for reading waits for a writer, which would hold the request for ever.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-003")]
	public async Task NamedPipeInTheRoot_IsRefusedAtOnce()
	{
		(SftpHost host, SftpClient client, _) = await StartAsync();
		await using SftpHost owned = host;
		Assert.SkipUnless(OperatingSystem.IsLinux(), UNIX);
		using (Process made = Process.Start("mkfifo", [host.Local("pipe")]))
		{
			await made.WaitForExitAsync(Token);
		}

		Assert.Equal(FAILURE, (await client.OpenFileAsync("pipe", FXF_READ, Token)).Status);
		Assert.Equal(FAILURE, (await client.OpenFileAsync("pipe", FXF_WRITE, Token)).Status);
		Assert.Equal(ATTRS, (await client.PathAsync(STAT, "pipe", Token)).Type);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-004")]
	public async Task RootThatIsItselfALink_Serves()
	{
		DirectoryInfo folder = Directory.CreateTempSubdirectory("sftp-linked-");

		try
		{
			DirectoryInfo real = folder.CreateSubdirectory("real");
			await File.WriteAllTextAsync(Path.Combine(real.FullName, "a"), "x", Token);
			string linked = Path.Combine(folder.FullName, "linked");
			Directory.CreateSymbolicLink(linked, real.FullName);
			SshSftpLocalFileSystemProvider provider = new(linked);
			await using ISshSftpFileSystem files = await provider.OpenAsync(null!, Token);

			Assert.Equal("/a", await files.ResolvePathAsync("/a", followFinalLink: true, Token));
			Assert.Equal(1UL, (await files.GetAttributesAsync("/a", Token)).Size);
		}
		finally
		{
			folder.Delete(recursive: true);
		}
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-004")]
	[InlineData("relative/folder")]
	[InlineData("missing")]
	[InlineData("file")]
	public async Task Provider_WithoutAFullPathToAFolder_IsRefused(string kind)
	{
		DirectoryInfo folder = Directory.CreateTempSubdirectory("sftp-root-");

		try
		{
			await File.WriteAllTextAsync(Path.Combine(folder.FullName, "file"), "x", Token);
			string root = kind == "relative/folder" ? kind : Path.Combine(folder.FullName, kind);

			Assert.Throws<ArgumentException>(() => new SshSftpLocalFileSystemProvider(root));
		}
		finally
		{
			folder.Delete(recursive: true);
		}
	}

	// The server answers with fixed texts; what the file system throws reaches logs and other callers.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-003")]
	public async Task Failures_OfTheFileSystem_NameNoHostPath()
	{
		(SftpHost host, _, _) = await StartAsync();
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);
		Directory.CreateSymbolicLink(host.Local("out"), host.Outside);
		SshSftpLocalFileSystemProvider provider = new(host.Root);
		await using ISshSftpFileSystem files = await provider.OpenAsync(null!, Token);
		Func<Task>[] failing =
		[
			async () => await files.ResolvePathAsync("/out/secret", followFinalLink: true, Token),
			async () => await files.ResolvePathAsync("/missing/a", followFinalLink: true, Token),
			async () => await files.GetAttributesAsync("/missing", Token),
			async () => await files.GetAttributesAsync("/out/secret", Token),
			async () => await files.OpenDirectoryAsync("/a", Token),
			async () => await files.RemoveDirectoryAsync("/a", Token),
			async () => await files.CreateDirectoryAsync("/a", new SshSftpAttributes(), Token),
			async () => await files.ReadLinkAsync("/a", Token),
			async () => await files.RenameAsync("/missing", "/b", SshSftpRenameOptions.None, Token),
		];

		foreach (Func<Task> call in failing)
		{
			SshSftpException failure = await Assert.ThrowsAsync<SshSftpException>(call);

			Assert.DoesNotContain(Path.GetDirectoryName(host.Root)!, failure.ToString(), StringComparison.Ordinal);
			Assert.Null(failure.InnerException);
		}
	}

	// A member is only given resolved paths; one that is not is refused, whoever calls.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-004")]
	[InlineData("/..")]
	[InlineData("/a/../../outside/secret")]
	[InlineData("relative")]
	public async Task MemberGivenAnUnresolvedPath_RefusesIt(string path)
	{
		(SftpHost host, _, _) = await StartAsync();
		await using SftpHost owned = host;
		SshSftpLocalFileSystemProvider provider = new(host.Root);
		await using ISshSftpFileSystem files = await provider.OpenAsync(null!, Token);

		SshSftpException refused = await Assert.ThrowsAsync<SshSftpException>(async () => await files.GetAttributesAsync(path, Token));

		Assert.Equal(SshSftpStatusCode.PermissionDenied, refused.Status);
	}
}

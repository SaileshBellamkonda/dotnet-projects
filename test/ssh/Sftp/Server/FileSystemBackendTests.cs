// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

/// <summary>
/// What each request does to the files, through the built-in file system and through a consumer's.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class FileSystemBackendTests : IDisposable
{
	private const string LINUX = "The case is about Unix modes and names.";
	private const string WINDOWS = "The case is about Windows names and attributes.";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public FileSystemBackendTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	private static byte[] Content(int length) => [.. Enumerable.Range(0, length).Select(index => (byte)(index % 251))];

	/// <summary>Starts a server with a version agreed on.</summary>
	private async Task<(SftpHost Host, SftpClient Client)> StartAsync(uint version = 3, ISshSftpFileSystemProvider? files = null)
	{
		SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Files = files });

		return (host, await host.OpenAsync(Token, version));
	}

	private Task<SftpReply> RenameAsync(SftpClient client, string from, string to, uint? flags = null) =>
		client.RequestAsync(RENAME, Token, fields =>
		{
			fields.WriteString(from).WriteString(to);

			if (flags is not null)
			{
				fields.WriteUInt32(flags.Value);
			}
		});

	private Task<SftpReply> LockAsync(SftpClient client, byte[] handle, ulong offset, ulong length) =>
		client.RequestAsync(BLOCK, Token, fields => fields.WriteString(handle).WriteUInt64(offset).WriteUInt64(length).WriteUInt32(BLOCK_WRITE));

	[Fact]
	[Trait("Case", "TC-SFTPSRV-001")]
	public async Task EveryRequest_GoesThroughTheBackend()
	{
		MemoryFiles files = new();
		(SftpHost host, SftpClient client) = await StartAsync(files: files);
		await using SftpHost owned = host;

		byte[] handle = await client.CreateAsync("a", Token);
		_ = await client.WriteAsync(handle, 0, Content(10), Token);
		_ = await client.ReadAsync(handle, 0, 10, Token);
		_ = await client.HandleAsync(FSTAT, handle, Token);
		_ = await client.RequestAsync(FSETSTAT, Token, fields => fields.WriteString(handle).WriteUInt32(0x1).WriteUInt64(5));
		_ = await client.HandleAsync(CLOSE, handle, Token);
		_ = await client.PathAsync(STAT, "a", Token);
		_ = await client.PathAsync(LSTAT, "a", Token);
		_ = await client.SetAttributesAsync("a", Token, permissions: 0x180);
		byte[] folder = (await client.PathAsync(OPENDIR, "/", Token)).Handle;
		_ = await client.HandleAsync(READDIR, folder, Token);
		_ = await client.HandleAsync(CLOSE, folder, Token);
		_ = await client.RequestAsync(MKDIR, Token, fields => fields.WriteString("d").WriteUInt32(0));
		_ = await client.PathAsync(RMDIR, "d", Token);
		_ = await client.PathAsync(REALPATH, "a", Token);
		_ = await RenameAsync(client, "a", "b");
		_ = await client.PathAsync(READLINK, "b", Token);
		_ = await client.RequestAsync(SYMLINK, Token, fields => fields.WriteString("link").WriteString("b"));
		_ = await client.PathAsync(REMOVE, "b", Token);

		string[] called = [.. files.Calls.Select(call => call.Split(' ')[0]).Distinct()];
		string[] expected =
		[
			nameof(MemoryFiles.OpenFileAsync), "WriteAsync", "ReadAsync", nameof(MemoryFiles.GetAttributesAsync), "SetSize",
			"SetPermissions", nameof(MemoryFiles.OpenDirectoryAsync), nameof(MemoryFiles.CreateDirectoryAsync),
			nameof(MemoryFiles.RemoveDirectoryAsync), nameof(MemoryFiles.ResolvePathAsync), nameof(MemoryFiles.RenameAsync),
			nameof(MemoryFiles.ReadLinkAsync), nameof(MemoryFiles.CreateSymbolicLinkAsync), nameof(MemoryFiles.RemoveFileAsync),
		];
		Assert.Empty(expected.Except(called));
		Assert.Empty(Directory.EnumerateFileSystemEntries(host.Root));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-002")]
	public async Task ConsumersFileSystem_ServesUploadListAndDownload()
	{
		MemoryFiles files = new();
		(SftpHost host, SftpClient client) = await StartAsync(files: files);
		await using SftpHost owned = host;

		Assert.Equal(OK, await client.UploadAsync("a", Content(100), Token));
		byte[] folder = (await client.PathAsync(OPENDIR, "/", Token)).Handle;
		Assert.Equal("a", (await client.HandleAsync(READDIR, folder, Token)).Name);
		byte[] handle = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;

		Assert.Equal(Content(100), (await client.ReadAsync(handle, 0, 100, Token)).Data);
		Assert.Empty(Directory.EnumerateFileSystemEntries(host.Root));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-003")]
	public async Task ThrowingBackend_AnswersFailureWithoutTheText()
	{
		MemoryFiles files = new() { Fail = call => call == "ReadAsync" ? new InvalidOperationException("secret-detail") : null };
		files.Files["/a"] = Content(10);
		(SftpHost host, SftpClient client) = await StartAsync(files: files);
		await using SftpHost owned = host;
		byte[] handle = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;

		SftpReply reply = await client.ReadAsync(handle, 0, 10, Token);

		Assert.Equal(FAILURE, reply.Status);
		PeerDataReader status = reply.Read();
		_ = status.ReadUInt32();
		Assert.DoesNotContain("secret-detail", status.ReadText(), StringComparison.Ordinal);
		Assert.Equal(ATTRS, (await client.PathAsync(STAT, "a", Token)).Type);
	}

	[Theory]
	[Trait("Case", "TC-SFTP3-020")]
	[InlineData(SshSftpStatusCode.ConnectionLost)]
	[InlineData(SshSftpStatusCode.NoConnection)]
	public async Task StatusOfAClient_IsSentAsFailure(SshSftpStatusCode code)
	{
		MemoryFiles files = new()
		{
			Fail = call => call == "ReadAsync" ? new SshSftpException("The backend lost its connection.") { Status = code } : null,
		};
		files.Files["/a"] = Content(10);
		(SftpHost host, SftpClient client) = await StartAsync(files: files);
		await using SftpHost owned = host;
		byte[] handle = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;

		Assert.Equal(FAILURE, (await client.ReadAsync(handle, 0, 10, Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-032")]
	public async Task RenameOntoAFile_FailsAndKeepsBoth()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("a"), "1", Token);
		await File.WriteAllTextAsync(host.Local("b"), "2", Token);

		Assert.Equal(FAILURE, (await RenameAsync(client, "a", "b")).Status);

		Assert.Equal("1", await File.ReadAllTextAsync(host.Local("a"), Token));
		Assert.Equal("2", await File.ReadAllTextAsync(host.Local("b"), Token));
	}

	[Theory]
	[Trait("Case", "TC-SFTP3-034")]
	[Trait("Case", "TC-SFTP3-036")]
	[InlineData(10UL, 20U, 20)]
	[InlineData(90UL, 50U, 10)]
	public async Task ReadWithinAFile_ReturnsWhatIsThere(ulong offset, uint length, int expected)
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		await File.WriteAllBytesAsync(host.Local("a"), Content(100), Token);
		byte[] handle = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;

		SftpReply reply = await client.ReadAsync(handle, offset, length, Token);

		Assert.Equal(Content(100).AsSpan((int)offset, expected).ToArray(), reply.Data);
	}

	[Theory]
	[Trait("Case", "TC-SFTP3-035")]
	[InlineData(100UL)]
	[InlineData(200UL)]
	public async Task ReadAtOrPastTheEnd_IsEndOfFile(ulong offset)
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		await File.WriteAllBytesAsync(host.Local("a"), Content(100), Token);
		byte[] handle = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;

		Assert.Equal(EOF, (await client.ReadAsync(handle, offset, 10, Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-037")]
	public async Task WritePastTheEnd_FillsTheGapWithZeros()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		byte[] handle = await client.CreateAsync("a", Token);

		Assert.Equal(OK, await client.WriteAsync(handle, 100, "data"u8.ToArray(), Token));
		_ = await client.HandleAsync(CLOSE, handle, Token);

		byte[] content = await File.ReadAllBytesAsync(host.Local("a"), Token);
		Assert.Equal(104, content.Length);
		Assert.Equal(new byte[100], content[..100]);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-038")]
	public async Task Append_WritesAtTheEndWhateverTheOffset()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		await File.WriteAllBytesAsync(host.Local("a"), Content(10), Token);
		byte[] handle = (await client.OpenFileAsync("a", FXF_WRITE | FXF_APPEND, Token)).Handle;

		Assert.Equal(OK, await client.WriteAsync(handle, 0, "x"u8.ToArray(), Token));
		_ = await client.HandleAsync(CLOSE, handle, Token);

		byte[] expected = [.. Content(10), (byte)'x'];
		Assert.Equal(expected, await File.ReadAllBytesAsync(host.Local("a"), Token));
	}

	[Theory]
	[Trait("Case", "TC-SFTP3-039")]
	[Trait("Case", "TC-SFTP6-041")]
	[InlineData(3U, FAILURE)]
	[InlineData(4U, FILE_ALREADY_EXISTS)]
	public async Task ExclusiveCreateOfAFile_Fails(uint version, uint expected)
	{
		(SftpHost host, SftpClient client) = await StartAsync(version);
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);

		Assert.Equal(expected, (await client.OpenFileAsync("a", FXF_WRITE | FXF_CREAT | FXF_EXCL, Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-040")]
	public async Task FoldersThatCannotBeMadeOrRemoved_Fail()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		Task<SftpReply> MakeAsync(string path) => client.RequestAsync(MKDIR, Token, fields => fields.WriteString(path).WriteUInt32(0));

		Assert.Equal(OK, (await MakeAsync("d")).Status);
		Assert.Equal(FAILURE, (await MakeAsync("d")).Status);
		await File.WriteAllTextAsync(host.Local("d/file"), "x", Token);
		Assert.Equal(FAILURE, (await client.PathAsync(RMDIR, "d", Token)).Status);
		Assert.Equal(FAILURE, (await client.PathAsync(REMOVE, "d", Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-041")]
	public async Task RemoveOfAMissingName_IsNoSuchFile()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;

		Assert.Equal(NO_SUCH_FILE, (await client.PathAsync(REMOVE, "missing", Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-042")]
	public async Task OpenOfAFileAsAFolder_Fails()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);

		Assert.Equal(FAILURE, (await client.PathAsync(OPENDIR, "a", Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-044")]
	public async Task Listing_GivesEachEntryOnceAndThenEndOfFile()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		string[] names = ["a", "b", "c"];

		foreach (string name in names)
		{
			await File.WriteAllTextAsync(host.Local(name), name, Token);
		}

		byte[] handle = (await client.PathAsync(OPENDIR, "/", Token)).Handle;
		List<string> listed = [];
		SftpReply reply = await client.HandleAsync(READDIR, handle, Token);

		while (reply.Type == NAME)
		{
			PeerDataReader body = reply.Read();

			for (uint count = body.ReadUInt32(); count > 0; count--)
			{
				listed.Add(body.ReadText());
				_ = body.ReadText();
				_ = SftpFileAttributes.Read(body, 3);
			}

			reply = await client.HandleAsync(READDIR, handle, Token);
		}

		Assert.Equal(EOF, reply.Status);
		Assert.Equal(names, listed.Where(name => name is not ("." or "..")).Order(StringComparer.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-045")]
	public async Task Stat_ReportsTheFileAndLstatTheLink()
	{
		(SftpHost host, SftpClient client) = await StartAsync(4);
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);
		File.CreateSymbolicLink(host.Local("link"), "a");

		Assert.Equal(1, (await client.StatAsync("link", Token)).Type);
		Assert.Equal(3, (await client.StatAsync("link", Token, LSTAT)).Type);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-046")]
	public async Task ReadlinkAndRealpath_GiveOneName()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);
		File.CreateSymbolicLink(host.Local("link"), "a");

		Assert.EndsWith("a", (await client.PathAsync(READLINK, "link", Token)).Name, StringComparison.Ordinal);
		Assert.Equal("/a", (await client.PathAsync(REALPATH, "link", Token)).Name);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-047")]
	public async Task Symlink_TakesTheLinkPathFirst()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("target"), "x", Token);

		SftpReply reply = await client.RequestAsync(SYMLINK, Token, fields => fields.WriteString("link").WriteString("target"));

		Assert.Equal(OK, reply.Status);
		Assert.EndsWith("target", new FileInfo(host.Local("link")).LinkTarget, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-048")]
	public async Task PermissionBits_ReadBack()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		Assert.SkipWhen(OperatingSystem.IsWindows(), LINUX);
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);

		Assert.Equal(OK, await client.SetAttributesAsync("a", Token, permissions: 0x1A0));

		Assert.Equal(0x1A0U, (await client.StatAsync("a", Token)).Permissions & 0xFFF);
	}

	[Theory]
	[Trait("Case", "TC-SFTP3-049")]
	[Trait("Case", "TC-SFTP6-046")]
	[InlineData(3U)]
	[InlineData(6U)]
	public async Task RefusedPermissions_DoNotUndoTheSize(uint version)
	{
		MemoryFiles files = new()
		{
			Fail = call => call == "SetPermissions" ? new SshSftpException("Refused.") { Status = SshSftpStatusCode.PermissionDenied } : null,
		};
		files.Files["/a"] = Content(10);
		(SftpHost host, SftpClient client) = await StartAsync(version, files);
		await using SftpHost owned = host;

		Assert.Equal(PERMISSION_DENIED, await client.SetAttributesAsync("a", Token, size: 4, permissions: 0x1A0));

		Assert.Equal(4, files.Files["/a"].Length);
	}

	[Fact]
	[Trait("Case", "TC-SFTP3-050")]
	public async Task FileTheAccountCannotRead_IsPermissionDenied()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		Assert.SkipWhen(OperatingSystem.IsWindows(), LINUX);
		Assert.SkipWhen(Environment.UserName == "root", "The account reads every file.");
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);

		if (!OperatingSystem.IsWindows())
		{
			File.SetUnixFileMode(host.Local("a"), UnixFileMode.None);
		}

		Assert.Equal(PERMISSION_DENIED, (await client.OpenFileAsync("a", FXF_READ, Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-011")]
	public async Task TextMode_IgnoresTheOffsets()
	{
		(SftpHost host, SftpClient client) = await StartAsync(4);
		await using SftpHost owned = host;
		byte[] handle = (await client.OpenFileAsync("a", FXF_WRITE | FXF_CREAT | FXF_TEXT, Token)).Handle;

		Assert.Equal(OK, await client.WriteAsync(handle, 1000, "one"u8.ToArray(), Token));
		Assert.Equal(OK, await client.WriteAsync(handle, 1000, "two"u8.ToArray(), Token));
		_ = await client.HandleAsync(CLOSE, handle, Token);

		Assert.Equal("onetwo", await File.ReadAllTextAsync(host.Local("a"), Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-016")]
	public async Task LockWithoutLocking_IsUnsupported()
	{
		MemoryFiles files = new();
		files.Files["/a"] = Content(10);
		(SftpHost host, SftpClient client) = await StartAsync(6, files);
		await using SftpHost owned = host;
		byte[] handle = (await client.OpenFileAsync("a", ACE_WRITE_DATA, OPEN_EXISTING, Token)).Handle;

		Assert.Equal(OP_UNSUPPORTED, (await LockAsync(client, handle, 0, 5)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-017")]
	public async Task CreateOrTruncate_EmptiesTheFile()
	{
		(SftpHost host, SftpClient client) = await StartAsync(5);
		await using SftpHost owned = host;
		await File.WriteAllBytesAsync(host.Local("a"), Content(10), Token);

		byte[] handle = (await client.OpenFileAsync("a", ACE_WRITE_DATA, CREATE_TRUNCATE, Token)).Handle;

		SftpReply attributes = await client.RequestAsync(FSTAT, Token, fields => fields.WriteString(handle).WriteUInt32(0x1));
		Assert.Equal(0UL, SftpFileAttributes.Read(attributes.Read(), 5).Size);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-018")]
	public async Task CreateNewOfAFile_IsAlreadyExists()
	{
		(SftpHost host, SftpClient client) = await StartAsync(5);
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);

		Assert.Equal(FILE_ALREADY_EXISTS, (await client.OpenFileAsync("a", ACE_WRITE_DATA, CREATE_NEW, Token)).Status);
	}

	[Theory]
	[Trait("Case", "TC-SFTP6-019")]
	[InlineData(OPEN_EXISTING)]
	[InlineData(TRUNCATE_EXISTING)]
	public async Task OpenOfAMissingFile_IsNoSuchFile(uint disposition)
	{
		(SftpHost host, SftpClient client) = await StartAsync(6);
		await using SftpHost owned = host;

		Assert.Equal(NO_SUCH_FILE, (await client.OpenFileAsync("a", ACE_WRITE_DATA, disposition, Token)).Status);
		Assert.False(File.Exists(host.Local("a")));
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-020")]
	public async Task OpenOrCreate_MakesAnEmptyFile()
	{
		(SftpHost host, SftpClient client) = await StartAsync(6);
		await using SftpHost owned = host;

		SftpReply reply = await client.OpenFileAsync("a", ACE_WRITE_DATA, OPEN_OR_CREATE, Token);

		Assert.Equal(HANDLE, reply.Type);
		Assert.Equal(0, new FileInfo(host.Local("a")).Length);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-021")]
	public async Task AppendData_WritesAtTheEnd()
	{
		(SftpHost host, SftpClient client) = await StartAsync(6);
		await using SftpHost owned = host;
		await File.WriteAllBytesAsync(host.Local("a"), Content(10), Token);
		byte[] handle = (await client.OpenFileAsync("a", ACE_WRITE_DATA | ACE_APPEND_DATA, OPEN_EXISTING | APPEND_DATA, Token)).Handle;

		Assert.Equal(OK, await client.WriteAsync(handle, 0, "x"u8.ToArray(), Token));
		_ = await client.HandleAsync(CLOSE, handle, Token);

		byte[] expected = [.. Content(10), (byte)'x'];
		Assert.Equal(expected, await File.ReadAllBytesAsync(host.Local("a"), Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-022")]
	public async Task OpenWithALockNoBackendGives_IsUnsupported()
	{
		MemoryFiles files = new();
		files.Files["/a"] = Content(10);
		(SftpHost host, SftpClient client) = await StartAsync(5, files);
		await using SftpHost owned = host;

		SftpReply reply = await client.OpenFileAsync("a", ACE_WRITE_DATA, OPEN_EXISTING | BLOCK_WRITE, Token);

		Assert.Equal(OP_UNSUPPORTED, reply.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-023")]
	public async Task Rename_ReplacesOnlyWithOverwrite()
	{
		(SftpHost host, SftpClient client) = await StartAsync(5);
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("a"), "1", Token);
		await File.WriteAllTextAsync(host.Local("b"), "2", Token);

		Assert.Equal(FILE_ALREADY_EXISTS, (await RenameAsync(client, "a", "b", flags: 0)).Status);
		Assert.Equal(OK, (await RenameAsync(client, "a", "b", flags: 0x1)).Status);

		Assert.Equal("1", await File.ReadAllTextAsync(host.Local("b"), Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-024")]
	public async Task AtomicRenameAcrossFileSystems_IsUnsupported()
	{
		MemoryFiles files = new()
		{
			Fail = call => call == "RenameAsync" ? new SshSftpException("Not atomic.") { Status = SshSftpStatusCode.OperationUnsupported } : null,
		};
		files.Files["/a"] = Content(1);
		(SftpHost host, SftpClient client) = await StartAsync(5, files);
		await using SftpHost owned = host;

		Assert.Equal(OP_UNSUPPORTED, (await RenameAsync(client, "a", "b", flags: 0x2)).Status);

		Assert.Equal(["/a"], files.Files.Keys);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-025")]
	public async Task SetSize_CutsAndExtends()
	{
		(SftpHost host, SftpClient client) = await StartAsync(6);
		await using SftpHost owned = host;
		await File.WriteAllBytesAsync(host.Local("a"), Content(10), Token);

		Assert.Equal(OK, await client.SetAttributesAsync("a", Token, size: 5));
		Assert.Equal(5, new FileInfo(host.Local("a")).Length);
		Assert.Equal(OK, await client.SetAttributesAsync("a", Token, size: 20));
		Assert.Equal(20, new FileInfo(host.Local("a")).Length);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-026")]
	public async Task PermissionsFromVersion5_HoldNoTypeBits()
	{
		(SftpHost host, SftpClient client) = await StartAsync(5);
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);

		Assert.Equal(0U, (await client.StatAsync("a", Token)).Permissions & ~0xFFFU);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-033")]
	public async Task UnknownAttributeExtension_IsUnsupportedAndChangesNothing()
	{
		(SftpHost host, SftpClient client) = await StartAsync(6);
		await using SftpHost owned = host;
		await File.WriteAllBytesAsync(host.Local("a"), Content(10), Token);

		SftpReply reply = await client.RequestAsync(SETSTAT, Token, fields => fields.WriteString("a")
			.WriteUInt32(0x80000001).WriteByte(1).WriteUInt64(0)
			.WriteUInt32(1).WriteString("made-up@example.com").WriteString("x"));

		Assert.Equal(OP_UNSUPPORTED, reply.Status);
		Assert.Equal(10, new FileInfo(host.Local("a")).Length);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-034")]
	public async Task ReadOnlyFile_CannotBeOpenedForWriting()
	{
		(SftpHost host, SftpClient client) = await StartAsync(6);
		await using SftpHost owned = host;
		Assert.SkipWhen(Environment.UserName == "root", "The account writes every file.");
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);
		File.SetAttributes(host.Local("a"), FileAttributes.ReadOnly);

		SftpReply reply = await client.OpenFileAsync("a", ACE_READ_DATA | ACE_WRITE_DATA, OPEN_EXISTING, Token);

		Assert.Equal(PERMISSION_DENIED, reply.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-036")]
	public async Task RemoveOfALink_KeepsTheFile()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);
		File.CreateSymbolicLink(host.Local("link"), "a");

		Assert.Equal(OK, (await client.PathAsync(REMOVE, "link", Token)).Status);

		Assert.Equal([host.Local("a")], Directory.EnumerateFileSystemEntries(host.Root));
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-037")]
	public async Task RemoveOfAFolder_IsFileIsADirectory()
	{
		(SftpHost host, SftpClient client) = await StartAsync(6);
		await using SftpHost owned = host;
		Directory.CreateDirectory(host.Local("d"));

		Assert.Equal(FILE_IS_A_DIRECTORY, (await client.PathAsync(REMOVE, "d", Token)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-045")]
	public async Task OverlappingLock_IsRefused()
	{
		(SftpHost host, SftpClient client) = await StartAsync(6);
		await using SftpHost owned = host;
		await File.WriteAllBytesAsync(host.Local("a"), Content(100), Token);
		byte[] first = (await client.OpenFileAsync("a", ACE_WRITE_DATA, OPEN_EXISTING, Token)).Handle;
		byte[] second = (await client.OpenFileAsync("a", ACE_WRITE_DATA, OPEN_EXISTING, Token)).Handle;
		Assert.Equal(OK, (await LockAsync(client, first, 0, 50)).Status);

		Assert.Equal(BYTE_RANGE_LOCK_REFUSED, (await LockAsync(client, second, 25, 50)).Status);
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-009")]
	[InlineData("CON")]
	[InlineData("a:b")]
	public async Task NamesThatWindowsReserves_AreCreatedOnLinux(string name)
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		Assert.SkipWhen(OperatingSystem.IsWindows(), LINUX);

		Assert.Equal(OK, await client.UploadAsync(name, [1], Token));
		Assert.True(File.Exists(host.Local(name)));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-011")]
	public async Task UploadWithAMode_GivesTheFileThatMode()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		Assert.SkipWhen(OperatingSystem.IsWindows(), LINUX);

		SftpReply reply = await client.RequestAsync(OPEN, Token, fields => fields.WriteString("a")
			.WriteUInt32(FXF_WRITE | FXF_CREAT).WriteUInt32(0x4).WriteUInt32(0x180));
		_ = await client.HandleAsync(CLOSE, reply.Handle, Token);

		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(host.Local("a")));
		}
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-012")]
	public async Task OwnerWriteBit_SetsAndClearsReadOnly()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		Assert.SkipUnless(OperatingSystem.IsWindows(), WINDOWS);
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);

		Assert.Equal(OK, await client.SetAttributesAsync("a", Token, permissions: 0x100));
		Assert.True(File.GetAttributes(host.Local("a")).HasFlag(FileAttributes.ReadOnly));
		Assert.Equal(OK, await client.SetAttributesAsync("a", Token, permissions: 0x180));
		Assert.False(File.GetAttributes(host.Local("a")).HasFlag(FileAttributes.ReadOnly));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-013")]
	public async Task OtherPermissionBits_ChangeNothingOnWindows()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		Assert.SkipUnless(OperatingSystem.IsWindows(), WINDOWS);
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);
		FileAttributes before = File.GetAttributes(host.Local("a"));

		Assert.Equal(OK, await client.SetAttributesAsync("a", Token, permissions: 0x1F8));

		Assert.Equal(before, File.GetAttributes(host.Local("a")));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-014")]
	public async Task ChangeOfOwner_IsUnsupportedOnWindows()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		Assert.SkipUnless(OperatingSystem.IsWindows(), WINDOWS);
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);

		SftpReply reply = await client.RequestAsync(SETSTAT, Token, fields => fields.WriteString("a").WriteUInt32(0x2).WriteUInt32(1000).WriteUInt32(1000));

		Assert.Equal(OP_UNSUPPORTED, reply.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-015")]
	public async Task Files_BelongToTheAccountOfTheServer()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("own"), "x", Token);

		Assert.Equal(OK, await client.UploadAsync("a", [1], Token));
		byte[] handle = (await client.OpenFileAsync("a", FXF_READ, Token)).Handle;
		Assert.Equal([1], (await client.ReadAsync(handle, 0, 1, Token)).Data);
		_ = await client.HandleAsync(CLOSE, handle, Token);
		Assert.Equal(OK, (await RenameAsync(client, "a", "b")).Status);

		Assert.Equal((await client.StatAsync("own", Token)).UserId, (await client.StatAsync("b", Token)).UserId);
		Assert.Equal(OK, (await client.PathAsync(REMOVE, "b", Token)).Status);
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-016")]
	[InlineData(OPEN, "private/a")]
	[InlineData(OPENDIR, "private")]
	public async Task PathThePolicyDenies_IsPermissionDenied(byte type, string path)
	{
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings { Policy = new DenyPrivate() });
		Directory.CreateDirectory(host.Local("private"));
		await File.WriteAllTextAsync(host.Local("private/a"), "x", Token);
		SftpClient client = await host.OpenAsync(Token);

		SftpReply reply = type == OPEN
			? await client.OpenFileAsync(path, FXF_READ, Token)
			: await client.PathAsync(type, path, Token);

		Assert.Equal(PERMISSION_DENIED, reply.Status);
	}

	private sealed class DenyPrivate : ISshPathPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(request.Path == "/private" || request.Path.StartsWith("/private/", StringComparison.Ordinal)
				? SshAuthorizationDecision.Deny
				: SshAuthorizationDecision.Allow);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// Specification: draft-ietf-secsh-filexfer-02 sections 5 and 6.3; draft-ietf-secsh-filexfer-13 section 8.1.1.3. What
// new files may be used for, and terms of an open the disk carries out.
public sealed partial class FileSystemBackendTests
{
	private const uint DELETE_ON_CLOSE = 0x800;
	private const uint BLOCK_DELETE = 0x100;

	[Fact]
	[Trait("Case", "TC-SFTPSRV-011")]
	public async Task NewFilesAndFolders_WithoutAModeAreForTheServerAccountOnly()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		Assert.SkipWhen(OperatingSystem.IsWindows(), LINUX);

		Assert.Equal(OK, await client.UploadAsync("a", [1], Token));
		Assert.Equal(OK, (await client.RequestAsync(MKDIR, Token, fields => fields.WriteString("d").WriteUInt32(0))).Status);

		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(host.Local("a")));
			Assert.Equal(
				UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
				File.GetUnixFileMode(host.Local("d")));
		}
	}

	// A file that runs as the account of the server is not for a client to make.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-011")]
	[InlineData(0x800U)]
	[InlineData(0x400U)]
	public async Task SetIdBitOfAFile_IsRefused(uint bit)
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		Assert.SkipWhen(OperatingSystem.IsWindows(), LINUX);
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);

		uint changed = await client.SetAttributesAsync("a", Token, permissions: bit | 0x1C0);
		SftpReply made = await client.RequestAsync(OPEN, Token, fields => fields.WriteString("b")
			.WriteUInt32(FXF_WRITE | FXF_CREAT).WriteUInt32(0x4).WriteUInt32(bit | 0x1C0));

		Assert.Equal(PERMISSION_DENIED, changed);
		Assert.Equal(PERMISSION_DENIED, made.Status);
		Assert.False(File.Exists(host.Local("b")));

		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal((UnixFileMode)0, File.GetUnixFileMode(host.Local("a")) & (UnixFileMode.SetUser | UnixFileMode.SetGroup));
		}
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-011")]
	public async Task OpenOfAFileThatIsThere_KeepsItsMode()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		Assert.SkipWhen(OperatingSystem.IsWindows(), LINUX);
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);

		if (!OperatingSystem.IsWindows())
		{
			File.SetUnixFileMode(host.Local("a"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
		}

		SftpReply reply = await client.RequestAsync(OPEN, Token, fields => fields.WriteString("a")
			.WriteUInt32(FXF_WRITE | FXF_CREAT | FXF_TRUNC).WriteUInt32(0x4).WriteUInt32(0x1FF));
		_ = await client.HandleAsync(CLOSE, reply.Handle, Token);

		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(
				UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead,
				File.GetUnixFileMode(host.Local("a")));
		}

		Assert.Equal(0, new FileInfo(host.Local("a")).Length);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-001")]
	public async Task DeleteOnClose_RemovesTheFileWithItsHandle()
	{
		(SftpHost host, SftpClient client) = await StartAsync(6);
		await using SftpHost owned = host;
		byte[] handle = (await client.OpenFileAsync("a", ACE_WRITE_DATA, CREATE_NEW | DELETE_ON_CLOSE, Token)).Handle;
		Assert.True(File.Exists(host.Local("a")));

		Assert.Equal(OK, (await client.HandleAsync(CLOSE, handle, Token)).Status);

		Assert.False(File.Exists(host.Local("a")));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-011")]
	public async Task ModeOfAFolderAndAttributesOfAHandle_AreTaken()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		Assert.SkipWhen(OperatingSystem.IsWindows(), LINUX);
		await File.WriteAllTextAsync(host.Local("a"), "content", Token);

		// 0700, which no usual mask of a process cuts.
		Assert.Equal(OK, (await client.RequestAsync(MKDIR, Token, fields => fields.WriteString("d").WriteUInt32(0x4).WriteUInt32(0x1C0))).Status);
		byte[] handle = (await client.OpenFileAsync("a", FXF_WRITE, Token)).Handle;
		SftpReply changed = await client.RequestAsync(FSETSTAT, Token, fields => fields.WriteString(handle).WriteUInt32(0x5).WriteUInt64(3).WriteUInt32(0x1A0));

		Assert.Equal(OK, changed.Status);
		Assert.Equal("con", await File.ReadAllTextAsync(host.Local("a"), Token));

		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead, File.GetUnixFileMode(host.Local("a")));
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(host.Local("d")));
		}
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-001")]
	public async Task HardLinkAndFolderRename_WorkWithinTheRoot()
	{
		(SftpHost host, SftpClient client) = await StartAsync(6);
		await using SftpHost owned = host;
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);
		Directory.CreateDirectory(host.Local("d/inner"));
		Directory.CreateDirectory(host.Local("taken"));

		Assert.Equal(OK, (await client.RequestAsync(LINK, Token, fields => fields.WriteString("b").WriteString("a").WriteByte(0))).Status);
		Assert.Equal(FILE_ALREADY_EXISTS, (await RenameAsync(client, "d", "taken", flags: 0)).Status);
		Assert.Equal(OK, (await RenameAsync(client, "d", "moved", flags: 0)).Status);

		await File.WriteAllTextAsync(host.Local("a"), "changed", Token);
		Assert.Equal("changed", await File.ReadAllTextAsync(host.Local("b"), Token));
		Assert.True(Directory.Exists(host.Local("moved/inner")));
		Assert.False(Directory.Exists(host.Local("d")));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-001")]
	public async Task TimesAndIds_AreSetAsGiven()
	{
		(SftpHost host, SftpClient client) = await StartAsync();
		await using SftpHost owned = host;
		Assert.SkipWhen(OperatingSystem.IsWindows(), LINUX);
		await File.WriteAllTextAsync(host.Local("a"), "x", Token);
		uint user = (await client.StatAsync("a", Token)).UserId!.Value;
		const uint ACCESSED = 1_000_000;
		const uint MODIFIED = 2_000_000;

		SftpReply timed = await client.RequestAsync(SETSTAT, Token, fields => fields.WriteString("a").WriteUInt32(0x8).WriteUInt32(ACCESSED).WriteUInt32(MODIFIED));

		Assert.Equal(OK, timed.Status);
		Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(MODIFIED).UtcDateTime, File.GetLastWriteTimeUtc(host.Local("a")));
		Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(ACCESSED).UtcDateTime, File.GetLastAccessTimeUtc(host.Local("a")));

		// Another owner is not for an account without the right to give files away.
		Assert.SkipWhen(Environment.UserName == "root", "The account may give files away.");
		SftpReply given = await client.RequestAsync(SETSTAT, Token, fields => fields.WriteString("a").WriteUInt32(0x2).WriteUInt32(user + 1).WriteUInt32(0));
		Assert.Equal(PERMISSION_DENIED, given.Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-004")]
	public async Task Listing_ShowsALinkAsItselfAndSaysNothingAboutItsTarget()
	{
		(SftpHost host, _) = await StartAsync();
		await using SftpHost owned = host;
		await File.WriteAllBytesAsync(Path.Combine(host.Outside, "large"), Content(5000), Token);
		File.CreateSymbolicLink(host.Local("link"), Path.Combine(host.Outside, "large"));
		SshSftpLocalFileSystemProvider provider = new(host.Root);
		await using ISshSftpFileSystem files = await provider.OpenAsync(null!, Token);
		await using ISshSftpDirectory folder = await files.OpenDirectoryAsync("/", Token);
		List<SshSftpEntry> entries = [];

		await foreach (SshSftpEntry entry in folder.ReadEntriesAsync(Token))
		{
			entries.Add(entry);
		}

		SshSftpEntry link = Assert.Single(entries);
		Assert.Equal(("link", SshSftpFileType.SymbolicLink), (link.Name, link.Attributes.Type!.Value));
		Assert.NotEqual(5000UL, link.Attributes.Size);
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-015")]
	public async Task Space_IsThatOfTheDiskTheRootLiesOn()
	{
		(SftpHost host, _) = await StartAsync();
		await using SftpHost owned = host;
		SshSftpLocalFileSystemProvider provider = new(host.Root);
		await using ISshSftpFileSystem files = await provider.OpenAsync(null!, Token);

		SshSftpSpace space = await files.GetSpaceAsync("/", Token);

		Assert.Equal((ulong)new DriveInfo(host.Root).TotalSize, space.BytesOnDevice);
		Assert.InRange(space.UnusedBytesAvailableToUser!.Value, 1UL, space.BytesOnDevice!.Value);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-022")]
	public async Task OpenWithALockTheDiskDoesNotKeep_IsUnsupportedAndMakesNothing()
	{
		(SftpHost host, SftpClient client) = await StartAsync(6);
		await using SftpHost owned = host;

		SftpReply reply = await client.OpenFileAsync("a", ACE_WRITE_DATA, CREATE_NEW | BLOCK_DELETE, Token);

		Assert.Equal(OP_UNSUPPORTED, reply.Status);
		Assert.False(File.Exists(host.Local("a")));
	}
}

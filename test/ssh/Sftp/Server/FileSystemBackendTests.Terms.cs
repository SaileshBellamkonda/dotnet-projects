// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// The terms of an open, a rename and a change that versions 5 and 6 add, and what one system alone does.
public sealed partial class FileSystemBackendTests
{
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
	[Trait("Category", "Pending")]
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
}

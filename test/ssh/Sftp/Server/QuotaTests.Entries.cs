// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// Folders count as entries like files, and what a copy would not fit in is not begun.
public sealed partial class QuotaTests
{
	private const int MOST_TEMPORARY_FOLDERS = 128;

	private async Task<uint> MakeFolderAsync(SftpClient client, string path) =>
		(await client.RequestAsync(MKDIR, Token, fields => fields.WriteString(path).WriteUInt32(0).WriteByte(2))).Status;

	private async Task<SftpReply> MakeTemporaryAsync(SftpClient client) => await client.ExtendedAsync("make-temp-folder", Token);

	private static SftpHostSettings Entries(long limit) => new() { Options = options => options.MaximumFilesPerUser = limit };

	[Fact]
	[Trait("Case", "TC-SFTPSRV-022")]
	public async Task Folder_CountsAsAnEntryUntilItIsRemoved()
	{
		(SftpHost host, SftpClient client) = await StartAsync(Entries(2), 6);
		await using SftpHost owned = host;
		Assert.Equal(OK, await MakeFolderAsync(client, "one"));
		Assert.Equal(OK, await MakeFolderAsync(client, "two"));

		Assert.Equal(QUOTA_EXCEEDED, await MakeFolderAsync(client, "three"));
		Assert.False(Directory.Exists(host.Local("three")));

		Assert.Equal(OK, (await client.PathAsync(RMDIR, "one", Token)).Status);
		Assert.Equal(OK, await MakeFolderAsync(client, "three"));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-022")]
	public async Task FoldersThatWereThereBefore_Count()
	{
		SftpHost host = await SftpHost.StartAsync(Token, Entries(3));
		await using SftpHost owned = host;
		Directory.CreateDirectory(host.Local("one/two"));
		SftpClient client = await host.OpenAsync(Token, 6);

		Assert.Equal(OK, await MakeFolderAsync(client, "three"));
		Assert.Equal(QUOTA_EXCEEDED, await MakeFolderAsync(client, "four"));
	}

	// A folder the server may not list still counts as one; what is in it cannot be counted.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-022")]
	public async Task FolderThatCannotBeListed_Counts()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The case is about Unix modes.");
		Assert.SkipWhen(Environment.UserName == "root", "The account lists every folder.");
		SftpHost host = await SftpHost.StartAsync(Token, Entries(2));
		await using SftpHost owned = host;
		string closed = host.Local("closed");
		Directory.CreateDirectory(closed);

		try
		{
			if (!OperatingSystem.IsWindows())
			{
				File.SetUnixFileMode(closed, UnixFileMode.UserWrite | UnixFileMode.UserExecute);
			}

			SftpClient client = await host.OpenAsync(Token, 6);

			Assert.Equal(OK, await MakeFolderAsync(client, "one"));
			Assert.Equal(QUOTA_EXCEEDED, await MakeFolderAsync(client, "two"));
		}
		finally
		{
			if (!OperatingSystem.IsWindows())
			{
				File.SetUnixFileMode(closed, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
			}
		}
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-022")]
	public async Task RenameOntoAnEmptyFolder_FreesIt()
	{
		(SftpHost host, SftpClient client) = await StartAsync(Entries(2), 6);
		await using SftpHost owned = host;
		Assert.Equal(OK, await MakeFolderAsync(client, "one"));
		Assert.Equal(OK, await MakeFolderAsync(client, "two"));

		// Version 3 has no rename that replaces; this one asks for it.
		SftpReply renamed = await client.RequestAsync(RENAME, Token, fields => fields.WriteString("one").WriteString("two").WriteUInt32(RENAME_OVERWRITE));

		// Windows replaces no folder, so there both names stay and both are still counted.
		Assert.Equal(OperatingSystem.IsWindows() ? PERMISSION_DENIED : OK, renamed.Status);

		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(OK, await MakeFolderAsync(client, "three"));
		}

		Assert.Equal(QUOTA_EXCEEDED, await MakeFolderAsync(client, "four"));
	}

	[Fact]
	[Trait("Case", "TC-SFTPEXT-026")]
	public async Task TemporaryFolders_AreBoundedPerSession()
	{
		SftpHost host = await SftpHost.StartAsync(Token);
		await using SftpHost owned = host;
		SftpClient client = await host.OpenAsync(Token, 6);
		string first = (await MakeTemporaryAsync(client)).Name;

		for (int made = 1; made < MOST_TEMPORARY_FOLDERS; made++)
		{
			_ = (await MakeTemporaryAsync(client)).Name;
		}

		Assert.Equal(FAILURE, (await MakeTemporaryAsync(client)).Status);
		Assert.Equal(MOST_TEMPORARY_FOLDERS, Directory.GetDirectories(host.Root).Length);

		// One the client removed makes room again.
		Assert.Equal(OK, (await client.PathAsync(RMDIR, first, Token)).Status);
		_ = (await MakeTemporaryAsync(client)).Name;
	}

	// The copy would not fit, so the target keeps what it had.
	[Fact]
	[Trait("Case", "TC-SFTPEXT-020")]
	public async Task CopyThatWouldNotFit_LeavesTheTargetAsItWas()
	{
		const int LENGTH = 200 * 1024;
		SftpHost host = await SftpHost.StartAsync(Token, Bytes(LENGTH * 2));
		await using SftpHost owned = host;
		byte[] kept = new byte[LENGTH / 2];
		kept.AsSpan().Fill((byte)'k');
		await File.WriteAllBytesAsync(host.Local("from"), new byte[LENGTH + 1024], Token);
		await File.WriteAllBytesAsync(host.Local("to"), kept, Token);
		SftpClient client = await host.OpenAsync(Token, 6);

		SftpReply reply = await client.ExtendedAsync("copy-file", Token, fields => fields.WriteString("from").WriteString("to").WriteBoolean(true));

		Assert.Equal(QUOTA_EXCEEDED, reply.Status);
		Assert.Equal(kept, await File.ReadAllBytesAsync(host.Local("to"), Token));
	}
}

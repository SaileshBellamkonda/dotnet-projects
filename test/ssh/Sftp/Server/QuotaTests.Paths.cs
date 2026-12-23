// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// Every way of growing or shrinking what a user holds is counted.
public sealed partial class QuotaTests
{
	// The delete-on-close open flag, the access to delete and the rename flag that replaces (draft 13 sections 8.1 and 8.3).
	private const uint DELETE_ON_CLOSE = 0x800;
	private const uint ACE_DELETE = 0x10000;
	private const uint RENAME_OVERWRITE = 0x1;

	private static readonly byte[] _sixty = new byte[60];

	// A quota of 100 bytes, of which a file "a" that was there before holds 60.
	private async Task<(SftpHost Host, SftpClient Client)> StartHoldingAsync(uint version = 6, long limit = 100, long? files = null)
	{
		SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings
		{
			Options = options =>
			{
				options.MaximumBytesPerUser = limit;
				options.MaximumFilesPerUser = files;
			},
		});
		await File.WriteAllBytesAsync(host.Local("a"), _sixty, Token);

		return (host, await host.OpenAsync(Token, version));
	}

	// What a new file "n" of a length gets: whether the quota has room for it.
	private async Task<uint> AddAsync(SftpClient client, int length) => await client.UploadAsync("n", new byte[length], Token);

	[Theory]
	[Trait("Case", "TC-SFTPSRV-020")]
	[InlineData(40, OK)]
	[InlineData(41, QUOTA_EXCEEDED)]
	public async Task WhatWasThereBefore_Counts(int length, uint expected)
	{
		(SftpHost host, SftpClient client) = await StartHoldingAsync();
		await using SftpHost owned = host;

		Assert.Equal(expected, await AddAsync(client, length));
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-020")]
	[InlineData("remove")]
	[InlineData("truncate")]
	[InlineData("size")]
	[InlineData("rename-over")]
	public async Task WhatIsFreed_CanBeUsedAgain(string how)
	{
		(SftpHost host, SftpClient client) = await StartHoldingAsync();
		await using SftpHost owned = host;
		Assert.Equal(OK, await client.UploadAsync("e", [], Token));

		uint freed = how switch
		{
			"remove" => (await client.PathAsync(REMOVE, "a", Token)).Status,
			"truncate" => (await client.HandleAsync(CLOSE, await client.CreateAsync("a", Token), Token)).Status,
			"size" => await client.SetAttributesAsync("a", Token, size: 0),
			_ => (await client.RequestAsync(RENAME, Token, fields => fields.WriteString("e").WriteString("a").WriteUInt32(RENAME_OVERWRITE))).Status,
		};

		Assert.Equal(OK, freed);
		Assert.Equal(OK, await AddAsync(client, 100));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-021")]
	public async Task OverwritingAtAFullQuota_IsNoGrowth()
	{
		(SftpHost host, SftpClient client) = await StartHoldingAsync(limit: 60);
		await using SftpHost owned = host;
		byte[] handle = (await client.OpenFileAsync("a", ACE_READ_DATA | ACE_WRITE_DATA, OPEN_EXISTING, Token)).Handle;

		Assert.Equal(OK, await client.WriteAsync(handle, 0, _sixty, Token));
		Assert.Equal(QUOTA_EXCEEDED, await client.WriteAsync(handle, 59, new byte[2], Token));
		Assert.Equal(60, new FileInfo(host.Local("a")).Length);
	}

	// Each write of a handle that appends adds all of it, whatever offset it names.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-021")]
	public async Task AppendingWrite_CountsAllOfIt()
	{
		(SftpHost host, SftpClient client) = await StartHoldingAsync(5);
		await using SftpHost owned = host;
		byte[] handle = (await client.OpenFileAsync("a", ACE_APPEND_DATA | ACE_WRITE_DATA, OPEN_EXISTING | APPEND_DATA, Token)).Handle;

		Assert.Equal(OK, await client.WriteAsync(handle, 0, new byte[40], Token));
		Assert.Equal(QUOTA_EXCEEDED, await client.WriteAsync(handle, 0, new byte[1], Token));
		Assert.Equal(100, new FileInfo(host.Local("a")).Length);
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-022")]
	[InlineData("symlink")]
	[InlineData("open")]
	public async Task LinksAndNewFiles_CountAsFiles(string how)
	{
		(SftpHost host, SftpClient client) = await StartHoldingAsync(files: 1);
		await using SftpHost owned = host;

		uint status = how == "symlink"
			? (await client.RequestAsync(LINK, Token, fields => fields.WriteString("l").WriteString("a").WriteBoolean(true))).Status
			: (await client.OpenFileAsync("d", ACE_WRITE_DATA, OPEN_OR_CREATE, Token)).Status;

		Assert.Equal(QUOTA_EXCEEDED, status);
		Assert.Single(Directory.EnumerateFileSystemEntries(host.Root));
	}

	// A further name of a file holds its bytes a second time, and a write through either name grows both.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-020")]
	public async Task HardLink_CountsItsBytesAgain()
	{
		(SftpHost host, SftpClient client) = await StartHoldingAsync(limit: 140);
		await using SftpHost owned = host;
		Func<string, Task<uint>> link = async name =>
			(await client.RequestAsync(LINK, Token, fields => fields.WriteString(name).WriteString("a").WriteBoolean(false))).Status;

		Assert.Equal(OK, await link("b"));
		Assert.Equal(QUOTA_EXCEEDED, await link("c"));

		byte[] handle = (await client.OpenFileAsync("a", ACE_READ_DATA | ACE_WRITE_DATA, OPEN_EXISTING, Token)).Handle;
		Assert.Equal(QUOTA_EXCEEDED, await client.WriteAsync(handle, 60, new byte[11], Token));
		Assert.Equal(OK, await client.WriteAsync(handle, 60, new byte[10], Token));

		// One name goes and takes its 70 bytes; the other keeps its own.
		Assert.Equal(OK, (await client.PathAsync(REMOVE, "b", Token)).Status);
		Assert.Equal(QUOTA_EXCEEDED, await AddAsync(client, 71));
		Assert.Equal(OK, await AddAsync(client, 70));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-020")]
	public async Task FileRemovedOnClose_IsFreed()
	{
		(SftpHost host, SftpClient client) = await StartHoldingAsync();
		await using SftpHost owned = host;
		byte[] handle = (await client.OpenFileAsync("t", ACE_WRITE_DATA | ACE_DELETE, CREATE_NEW | DELETE_ON_CLOSE, Token)).Handle;
		Assert.Equal(OK, await client.WriteAsync(handle, 0, new byte[40], Token));

		Assert.Equal(OK, (await client.HandleAsync(CLOSE, handle, Token)).Status);

		Assert.Equal(OK, await AddAsync(client, 40));
	}

	[Theory]
	[Trait("Case", "TC-SFTPEXT-019")]
	[InlineData(120L, OK, 60)]
	[InlineData(119L, QUOTA_EXCEEDED, 0)]
	public async Task CopyFile_CountsTheCopy(long limit, uint expected, int copied)
	{
		(SftpHost host, SftpClient client) = await StartHoldingAsync(limit: limit);
		await using SftpHost owned = host;

		SftpReply reply = await client.ExtendedAsync("copy-file", Token, fields => fields.WriteString("a").WriteString("b").WriteBoolean(false));

		Assert.Equal(expected, reply.Status);
		Assert.Equal(copied, new FileInfo(host.Local("b")).Length);
	}

	[Theory]
	[Trait("Case", "TC-SFTPEXT-015")]
	[InlineData(100L, 40UL)]
	[InlineData(50L, 0UL)]
	public async Task SpaceAvailable_IsNoMoreThanTheQuotaLeaves(long limit, ulong unused)
	{
		(SftpHost host, SftpClient client) = await StartHoldingAsync(limit: limit);
		await using SftpHost owned = host;

		PeerDataReader reply = (await client.ExtendedAsync("space-available", Token, fields => fields.WriteString("/"))).Read();

		_ = reply.ReadUInt64();
		_ = reply.ReadUInt64();
		Assert.Equal((ulong)limit, reply.ReadUInt64());
		Assert.Equal(unused, reply.ReadUInt64());
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-021")]
	public async Task RefusedWrite_LeavesTheSessionUsable()
	{
		(SftpHost host, SftpClient client) = await StartHoldingAsync();
		await using SftpHost owned = host;
		byte[] handle = await client.CreateAsync("n", Token);

		Assert.Equal(QUOTA_EXCEEDED, await client.WriteAsync(handle, 0, new byte[41], Token));
		Assert.Equal(OK, await client.WriteAsync(handle, 0, new byte[40], Token));
		Assert.Equal(40, (await client.ReadAsync(handle, 0, 100, Token)).Data.Length);
	}
}

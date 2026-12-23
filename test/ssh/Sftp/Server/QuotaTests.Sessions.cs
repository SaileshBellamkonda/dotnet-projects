// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// Changes of two sessions of one user that meet, and where the size that is freed is taken from.
public sealed partial class QuotaTests
{
	// How long a change that must not happen is given to happen.
	private static readonly TimeSpan _pause = TimeSpan.FromMilliseconds(300);

	private async Task<(SftpHost Host, SftpClient First, SftpClient Second)> StartTwoAsync(MemoryFiles files)
	{
		SftpHost host = await SftpHost.StartAsync(Token, Held(files, 100));

		return (host, await host.OpenAsync(Token, 6), await host.OpenAsync(Token, 6));
	}

	// Holds the first call of a kind until the test lets it go.
	private static (Task Reached, TaskCompletionSource Release) HoldFirst(MemoryFiles files, string call)
	{
		TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int calls = 0;
		files.Stall = made =>
		{
			if (made != call || Interlocked.Increment(ref calls) > 1)
			{
				return Task.CompletedTask;
			}

			reached.SetResult();

			return release.Task;
		};

		return (reached.Task, release);
	}

	// What is left of the quota of 100 bytes, asked by writing a new file.
	private async Task AssertHeldAsync(SftpClient client, int held)
	{
		byte[] handle = await client.CreateAsync("probe", Token);
		Assert.Equal(QUOTA_EXCEEDED, await client.WriteAsync(handle, 0, new byte[101 - held], Token));
		Assert.Equal(OK, await client.WriteAsync(handle, 0, new byte[100 - held], Token));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-023")]
	public async Task WriteThatHangs_DoesNotHoldUpAnotherFile()
	{
		await using MemoryFiles files = new();
		(Task reached, TaskCompletionSource release) = HoldFirst(files, "WriteAsync /a");
		(SftpHost host, SftpClient first, SftpClient second) = await StartTwoAsync(files);
		await using SftpHost owned = host;
		byte[] handle = await first.CreateAsync("a", Token);
		Task<uint> hanging = first.WriteAsync(handle, 0, new byte[60], Token);
		await reached.WaitAsync(Token);

		byte[] other = await second.CreateAsync("b", Token);
		// What hangs holds its room already.
		Assert.Equal(QUOTA_EXCEEDED, await second.WriteAsync(other, 0, new byte[41], Token));
		Assert.Equal(OK, await second.WriteAsync(other, 0, new byte[40], Token));

		release.SetResult();
		Assert.Equal(OK, await hanging);
	}

	// Bytes are taken away only when no write is under way: the file that is cut can be the one that is written, under
	// another name of it, and what the write adds would be freed before it is there.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-023")]
	[InlineData("path")]
	[InlineData("handle")]
	[InlineData("open")]
	public async Task Truncation_WaitsForAWriteUnderWay(string how)
	{
		await using MemoryFiles files = new();
		files.Files["/b"] = new byte[30];
		(Task reached, TaskCompletionSource release) = HoldFirst(files, "WriteAsync /a");
		(SftpHost host, SftpClient first, SftpClient second) = await StartTwoAsync(files);
		await using SftpHost owned = host;
		byte[] handle = await first.CreateAsync("a", Token);
		byte[] other = (await second.OpenFileAsync("b", ACE_WRITE_DATA, OPEN_EXISTING, Token)).Handle;
		Task<uint> writing = first.WriteAsync(handle, 0, new byte[60], Token);
		await reached.WaitAsync(Token);

		Task<uint> truncating = how switch
		{
			"path" => second.SetAttributesAsync("b", Token, size: 0),
			"handle" => StatusOf(second.RequestAsync(FSETSTAT, Token, fields => fields.WriteString(other).WriteUInt32(0x1).WriteByte(1).WriteUInt64(0))),
			_ => StatusOf(second.OpenFileAsync("b", ACE_WRITE_DATA, CREATE_TRUNCATE, Token)),
		};
		await Task.Delay(_pause, Token);
		Assert.False(truncating.IsCompleted);

		release.SetResult();
		Assert.Equal(OK, await writing);
		Assert.Equal(OK, await truncating);
		Assert.Empty(files.Files["/b"]);
		await AssertHeldAsync(first, 60);
	}

	// The status of a reply, and OK for one that gives a handle.
	private static async Task<uint> StatusOf(Task<SftpReply> request)
	{
		SftpReply reply = await request;

		return reply.Type == HANDLE ? OK : reply.Status;
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-023")]
	public async Task TwoWritesOfTheSameBytesAtOnce_CountThemOnce()
	{
		await using MemoryFiles files = new();
		(Task reached, TaskCompletionSource release) = HoldFirst(files, "WriteAsync /a");
		(SftpHost host, SftpClient first, SftpClient second) = await StartTwoAsync(files);
		await using SftpHost owned = host;
		byte[] handle = await first.CreateAsync("a", Token);
		byte[] again = (await second.OpenFileAsync("a", ACE_WRITE_DATA, OPEN_EXISTING, Token)).Handle;
		Task<uint> one = first.WriteAsync(handle, 0, new byte[40], Token);
		await reached.WaitAsync(Token);

		Task<uint> two = second.WriteAsync(again, 0, new byte[40], Token);
		await Task.Delay(_pause, Token);
		release.SetResult();

		uint[] statuses = await Task.WhenAll(one, two);
		Assert.Equal([OK, OK], statuses);
		await AssertHeldAsync(first, 40);
	}

	// The session is over, so nothing waits for a change of another session that does not end.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-019")]
	public async Task SessionThatEnds_ClosesAFileToBeRemovedWhileAChangeHangs()
	{
		await using MemoryFiles files = new();
		(Task reached, TaskCompletionSource release) = HoldFirst(files, "WriteAsync /t");
		(SftpHost host, SftpClient first, SftpClient second) = await StartTwoAsync(files);
		await using SftpHost owned = host;
		Assert.Equal(HANDLE, (await first.OpenFileAsync("t", ACE_WRITE_DATA | ACE_DELETE, CREATE_NEW | DELETE_ON_CLOSE, Token)).Type);
		byte[] other = (await second.OpenFileAsync("t", ACE_WRITE_DATA, OPEN_EXISTING, Token)).Handle;
		Task<uint> hanging = second.WriteAsync(other, 0, new byte[10], Token);
		await reached.WaitAsync(Token);

		await first.DisposeAsync();

		using CancellationTokenSource soon = CancellationTokenSource.CreateLinkedTokenSource(Token);
		soon.CancelAfter(TimeSpan.FromSeconds(5));

		while (files.OpenHandles > 1)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(20), soon.Token);
		}

		release.SetResult();
		Assert.Equal(OK, await hanging);
	}

	// What the session that gave up could not free is found out when the user is counted anew, with no session left.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-019")]
	public async Task UserWhoseCloseGaveUp_IsCountedAnew()
	{
		await using MemoryFiles files = new();
		(Task reached, TaskCompletionSource release) = HoldFirst(files, "WriteAsync /t");
		(SftpHost host, SftpClient first, SftpClient second) = await StartTwoAsync(files);
		await using SftpHost owned = host;
		Assert.Equal(HANDLE, (await first.OpenFileAsync("t", ACE_WRITE_DATA | ACE_DELETE, CREATE_NEW | DELETE_ON_CLOSE, Token)).Type);
		byte[] other = (await second.OpenFileAsync("t", ACE_WRITE_DATA, OPEN_EXISTING, Token)).Handle;
		Task<uint> hanging = second.WriteAsync(other, 0, new byte[10], Token);
		await reached.WaitAsync(Token);
		await first.DisposeAsync();

		using CancellationTokenSource soon = CancellationTokenSource.CreateLinkedTokenSource(Token);
		soon.CancelAfter(TimeSpan.FromSeconds(10));

		while (files.OpenHandles > 1)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(20), soon.Token);
		}

		release.SetResult();
		Assert.Equal(OK, await hanging);
		await second.DisposeAsync();

		// The last session ends a moment after its client is gone, so a new one is asked until it says so.
		ulong unused = 0;

		while (unused != 100)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(50), soon.Token);
			await using SftpClient asking = await host.OpenAsync(Token, 6);
			PeerDataReader reply = (await asking.ExtendedAsync("space-available", Token, static fields => fields.WriteString("/"))).Read();
			_ = reply.ReadUInt64();
			_ = reply.ReadUInt64();
			_ = reply.ReadUInt64();
			unused = reply.ReadUInt64();
		}
	}

	// A rename that fails after it made the new name leaves the file with two, and both count.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-020")]
	[InlineData(SshSftpStatusCode.Failure, 60)]
	[InlineData(SshSftpStatusCode.FileAlreadyExists, 30)]
	public async Task RenameThatLeavesBothNames_CountsBoth(SshSftpStatusCode failure, int held)
	{
		await using MemoryFiles files = new() { HalfRename = new SshSftpException("Half done.") { Status = failure } };
		files.Files["/a"] = new byte[30];
		await using SftpHost host = await SftpHost.StartAsync(Token, Held(files, 100));
		SftpClient client = await host.OpenAsync(Token, 6);

		SftpReply reply = await client.RequestAsync(RENAME, Token, static fields => fields.WriteString("a").WriteString("b").WriteUInt32(0));

		Assert.NotEqual(OK, reply.Status);
		await AssertHeldAsync(client, held);
	}

	// The file that is removed or cut may no longer be what its name said a moment before.
	[Theory]
	[Trait("Case", "TC-SFTPSRV-020")]
	[InlineData("remove")]
	[InlineData("size")]
	public async Task WhatIsFreed_IsWhatTheOpenFileHolds(string how)
	{
		await using MemoryFiles files = new() { NamedSize = static path => path == "/a" ? 10UL : null };
		files.Files["/a"] = new byte[60];
		await using SftpHost host = await SftpHost.StartAsync(Token, Held(files, 100));
		SftpClient client = await host.OpenAsync(Token, 6);

		uint status = how == "remove"
			? (await client.PathAsync(REMOVE, "a", Token)).Status
			: await client.SetAttributesAsync("a", Token, size: 0);

		Assert.Equal(OK, status);
		await AssertHeldAsync(client, 0);
		Assert.Equal(1, files.OpenHandles);
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-020")]
	public async Task FileWhoseAttributesCannotBeRead_LeavesTheOthersCounted()
	{
		await using MemoryFiles files = new();
		files.Files["/a"] = new byte[5];
		files.Files["/b"] = new byte[60];
		files.Hidden["/a"] = true;
		await using SftpHost host = await SftpHost.StartAsync(Token, Held(files, 100));
		SftpClient client = await host.OpenAsync(Token, 6);

		await AssertHeldAsync(client, 60);
	}
}

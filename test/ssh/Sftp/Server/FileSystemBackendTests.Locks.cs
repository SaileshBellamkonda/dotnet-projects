// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// The byte range locks of version 6 that the built-in file system keeps (draft-ietf-secsh-filexfer-13 section 8.8).
public sealed partial class FileSystemBackendTests
{
	private const uint ADVISORY_WRITE = BLOCK_WRITE | BLOCK_ADVISORY;

	private Task<SftpReply> UnlockAsync(SftpClient client, byte[] handle, ulong offset, ulong length) =>
		client.RequestAsync(UNBLOCK, Token, fields => fields.WriteString(handle).WriteUInt64(offset).WriteUInt64(length));

	// A server at version 6 with a file of 100 bytes, opened to write by two handles.
	private async Task<(SftpHost Host, SftpClient Client, byte[] First, byte[] Second)> StartLockingAsync()
	{
		(SftpHost host, SftpClient client) = await StartAsync(6);
		await File.WriteAllBytesAsync(host.Local("a"), Content(100), Token);
		byte[] first = (await client.OpenFileAsync("a", ACE_READ_DATA | ACE_WRITE_DATA, OPEN_EXISTING, Token)).Handle;
		byte[] second = (await client.OpenFileAsync("a", ACE_READ_DATA | ACE_WRITE_DATA, OPEN_EXISTING, Token)).Handle;

		return (host, client, first, second);
	}

	// Neither the system nor the server could hold others to it, so it is not granted.
	[Theory]
	[Trait("Case", "TC-SFTP6-016")]
	[InlineData(BLOCK_WRITE)]
	[InlineData(BLOCK_READ)]
	[InlineData(BLOCK_ADVISORY)]
	public async Task LockOfAnotherKindThanAdvisory_IsUnsupported(uint modes)
	{
		(SftpHost host, SftpClient client, byte[] first, _) = await StartLockingAsync();
		await using SftpHost owned = host;

		Assert.Equal(OP_UNSUPPORTED, (await LockAsync(client, first, 0, 50, modes)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-045")]
	public async Task LocksSideBySide_AreBothGranted()
	{
		(SftpHost host, SftpClient client, byte[] first, byte[] second) = await StartLockingAsync();
		await using SftpHost owned = host;

		Assert.Equal(OK, (await LockAsync(client, first, 0, 50)).Status);
		Assert.Equal(OK, (await LockAsync(client, second, 50, 10)).Status);
		// Any overlap counts, with a lock of the same handle too.
		Assert.Equal(BYTE_RANGE_LOCK_REFUSED, (await LockAsync(client, first, 49, 1)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-045")]
	public async Task Unlock_NamesTheRangeOfTheLockOnItsHandle()
	{
		(SftpHost host, SftpClient client, byte[] first, byte[] second) = await StartLockingAsync();
		await using SftpHost owned = host;
		Assert.Equal(OK, (await LockAsync(client, first, 0, 50)).Status);

		Assert.Equal(NO_MATCHING_BYTE_RANGE_LOCK, (await UnlockAsync(client, first, 0, 49)).Status);
		Assert.Equal(NO_MATCHING_BYTE_RANGE_LOCK, (await UnlockAsync(client, second, 0, 50)).Status);
		Assert.Equal(OK, (await UnlockAsync(client, first, 0, 50)).Status);
		Assert.Equal(OK, (await LockAsync(client, second, 25, 50)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-045")]
	public async Task ClosedHandle_HoldsNoLock()
	{
		(SftpHost host, SftpClient client, byte[] first, byte[] second) = await StartLockingAsync();
		await using SftpHost owned = host;
		Assert.Equal(OK, (await LockAsync(client, first, 0, 50)).Status);

		_ = await client.HandleAsync(CLOSE, first, Token);

		Assert.Equal(OK, (await LockAsync(client, second, 0, 50)).Status);
	}

	// A length of 0 reaches to the end of the file as it is when the lock is asked for.
	[Fact]
	[Trait("Case", "TC-SFTP6-045")]
	public async Task LengthOfZero_ReachesToTheEndOfTheFile()
	{
		(SftpHost host, SftpClient client, byte[] first, byte[] second) = await StartLockingAsync();
		await using SftpHost owned = host;
		Assert.Equal(OK, (await LockAsync(client, first, 90, 0)).Status);

		Assert.Equal(BYTE_RANGE_LOCK_REFUSED, (await LockAsync(client, second, 99, 1)).Status);
		Assert.Equal(OK, (await LockAsync(client, second, 100, 5)).Status);
		Assert.Equal(OK, (await UnlockAsync(client, first, 90, 0)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-045")]
	public async Task LengthBeyondAnyFile_IsTaken()
	{
		(SftpHost host, SftpClient client, byte[] first, byte[] second) = await StartLockingAsync();
		await using SftpHost owned = host;

		Assert.Equal(OK, (await LockAsync(client, first, 10, ulong.MaxValue)).Status);
		Assert.Equal(BYTE_RANGE_LOCK_REFUSED, (await LockAsync(client, second, 1UL << 40, 1)).Status);
		Assert.Equal(OK, (await UnlockAsync(client, first, 10, ulong.MaxValue)).Status);
		Assert.Equal(INVALID_PARAMETER, (await LockAsync(client, first, ulong.MaxValue, 1)).Status);
	}

	// The sessions of one server share the locks, and a file with two names is one file.
	[Fact]
	[Trait("Case", "TC-SFTP6-045")]
	public async Task LockOfAnotherSessionOnAnotherName_IsRefused()
	{
		(SftpHost host, SftpClient client, byte[] first, _) = await StartLockingAsync();
		await using SftpHost owned = host;
		Assert.Equal(OK, (await client.RequestAsync(LINK, Token, fields => fields.WriteString("b").WriteString("a").WriteByte(0))).Status);
		Assert.Equal(OK, (await LockAsync(client, first, 0, 50)).Status);

		SftpClient other = await host.OpenAsync(Token, 6);
		byte[] handle = (await other.OpenFileAsync("b", ACE_WRITE_DATA, OPEN_EXISTING, Token)).Handle;

		Assert.Equal(BYTE_RANGE_LOCK_REFUSED, (await LockAsync(other, handle, 25, 1)).Status);
	}

	// As with the record locks of the system, a lock against writing is for a handle that writes.
	[Fact]
	[Trait("Case", "TC-SFTP6-034")]
	public async Task LockBeyondTheAccessOfTheHandle_IsDenied()
	{
		(SftpHost host, SftpClient client, _, _) = await StartLockingAsync();
		await using SftpHost owned = host;
		byte[] reader = (await client.OpenFileAsync("a", ACE_READ_DATA, OPEN_EXISTING, Token)).Handle;

		Assert.Equal(PERMISSION_DENIED, (await LockAsync(client, reader, 0, 1, ADVISORY_WRITE)).Status);
		Assert.Equal(OK, (await LockAsync(client, reader, 0, 1, BLOCK_READ | BLOCK_ADVISORY)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-045")]
	public async Task LocksOfOneHandle_AreBounded()
	{
		(SftpHost host, SftpClient client, byte[] first, _) = await StartLockingAsync();
		await using SftpHost owned = host;
		uint status = OK;
		int granted = 0;

		while (status == OK && granted <= 2000)
		{
			status = (await LockAsync(client, first, (ulong)granted * 2, 1)).Status;
			granted += status == OK ? 1 : 0;
		}

		Assert.Equal((1024, BYTE_RANGE_LOCK_REFUSED), (granted, status));
	}

	// The ranges are shared by everyone, so what one user can take leaves room for the others.
	[Fact]
	[Trait("Case", "TC-SFTP6-045")]
	public async Task LocksOfOneUser_LeaveRoomForAnother()
	{
		(SftpHost host, SftpClient client, byte[] first, byte[] second) = await StartLockingAsync();
		await using SftpHost owned = host;
		byte[] third = (await client.OpenFileAsync("a", ACE_READ_DATA | ACE_WRITE_DATA, OPEN_EXISTING, Token)).Handle;
		uint status = OK;
		int granted = 0;

		foreach (byte[] handle in new[] { first, second, third })
		{
			for (int range = 0; range < 1024 && status == OK; range++)
			{
				status = (await LockAsync(client, handle, (ulong)granted * 2, 1)).Status;
				granted += status == OK ? 1 : 0;
			}
		}

		Assert.Equal((2048, BYTE_RANGE_LOCK_REFUSED), (granted, status));

		SftpClient other = await host.LogInAsync(Token, "other");
		Assert.True(await other.RequestSubsystemAsync(Token));
		await other.InitializeAsync(6, Token);
		byte[] theirs = (await other.OpenFileAsync("a", ACE_READ_DATA | ACE_WRITE_DATA, OPEN_EXISTING, Token)).Handle;
		Assert.Equal(OK, (await LockAsync(other, theirs, 1_000_000, 1)).Status);
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-016")]
	public async Task LockOfAFolder_IsUnsupported()
	{
		(SftpHost host, SftpClient client) = await StartAsync(6);
		await using SftpHost owned = host;
		byte[] folder = (await client.PathAsync(OPENDIR, "/", Token)).Handle;

		Assert.Equal(OP_UNSUPPORTED, (await LockAsync(client, folder, 0, 1)).Status);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;

using GoldBull.Ssh.Sftp.Server.Tests.Doubles;

using Microsoft.Win32.SafeHandles;

using static GoldBull.Ssh.Sftp.Server.Tests.Doubles.Sftp;

namespace GoldBull.Ssh.Sftp.Server.Tests;

// The folders of users, and what of the built-in file system a client cannot reach by asking.
public sealed partial class FileSystemBackendTests
{
	// Ranges that never meet, a thousand to a holder and two thousand to a user, until one is refused; gives how many
	// were granted.
	private static int GrantUntilRefused(SshSftpLockTable locks, Func<int, ulong> fileOf)
	{
		object holder = new();

		for (int granted = 0; granted <= 2 * SshSftpLockTable.MOST_AT_ALL; granted++)
		{
			if (granted % 1000 == 0)
			{
				holder = new object();
			}

			try
			{
				locks.Add((1, fileOf(granted)), $"user{granted / 2000}", holder, granted * 2L, 1, 0);
			}
			catch (SshSftpException refused)
			{
				Assert.Equal(SshSftpStatusCode.ByteRangeLockRefused, refused.Status);

				return granted;
			}
		}

		return int.MaxValue;
	}

	[Fact]
	[Trait("Case", "TC-SFTP6-045")]
	public void LocksOfOneFile_AreBounded() => Assert.Equal(4096, GrantUntilRefused(new SshSftpLockTable(), static _ => 1));

	[Fact]
	[Trait("Case", "TC-SFTP6-045")]
	public void LocksOfAllFiles_AreBounded()
	{
		SshSftpLockTable locks = new();
		object holder = new();
		locks.Add((1, 1000), "one", holder, 0, 1, 0);
		locks.Add((1, 1000), "one", holder, 2, 1, 0);

		Assert.Equal(65534, GrantUntilRefused(locks, static granted => (ulong)(granted / 4000)));

		// Released ranges make room again, one by one and by holder.
		locks.Remove((1, 1000), holder, 0, 1);
		locks.Add((2, 1), "one", holder, 0, 1, 0);
		locks.Release((1, 1000), holder);
		locks.Add((2, 2), "one", holder, 0, 1, 0);
		Assert.Throws<SshSftpException>(() => locks.Add((2, 3), "one", holder, 0, 1, 0));
	}

	// However many handles and files the ranges are spread over.
	[Fact]
	[Trait("Case", "TC-SFTP6-045")]
	public void LocksOfOneUser_AreBoundedAndGivenBack()
	{
		SshSftpLockTable locks = new();
		object[] holders = [new(), new(), new()];

		for (int range = 0; range < 2048; range++)
		{
			locks.Add((1, (ulong)(range % 3)), "one", holders[range % 3], range * 2L, 1, 0);
		}

		Assert.Throws<SshSftpException>(() => locks.Add((1, 9), "one", holders[0], 0, 1, 0));
		locks.Release((1, 0), holders[0]);
		locks.Remove((1, 1), holders[1], 2, 1);

		object further = new();

		// Those of a file and the one given back by itself.
		for (int range = 0; range < 684; range++)
		{
			locks.Add((2, 1), "one", further, range * 2L, 1, 0);
		}

		Assert.Throws<SshSftpException>(() => locks.Add((1, 9), "one", holders[0], 0, 1, 0));
	}

	[Fact]
	[Trait("Case", "TC-SFTPSRV-004")]
	public async Task EachUser_IsServedTheirOwnFolder()
	{
		DirectoryInfo homes = Directory.CreateTempSubdirectory("sftp-homes-");

		try
		{
			string Home(string user) => homes.CreateSubdirectory(user).FullName;
			await File.WriteAllBytesAsync(Path.Combine(Home("other"), "theirs"), new byte[60], Token);
			await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings
			{
				Files = new SshSftpLocalFileSystemProvider(Home),
				// What another user holds is not counted against this one.
				Options = static options => options.MaximumBytesPerUser = 40,
			});
			SftpClient client = await host.OpenAsync(Token);

			Assert.Equal(OK, await client.UploadAsync("mine", new byte[40], Token));

			Assert.Equal(NO_SUCH_FILE, (await client.PathAsync(STAT, "/theirs", Token)).Status);
			Assert.True(File.Exists(Path.Combine(homes.FullName, SftpHost.USER, "mine")));
			Assert.False(File.Exists(Path.Combine(homes.FullName, "other", "mine")));
		}
		finally
		{
			homes.Delete(recursive: true);
		}
	}

	[Theory]
	[Trait("Case", "TC-SFTPSRV-004")]
	[InlineData("")]
	[InlineData("relative")]
	[InlineData("missing")]
	public async Task UserWithoutAFolder_IsNotServed(string folder)
	{
		await using SftpHost host = await SftpHost.StartAsync(Token, new SftpHostSettings
		{
			Files = new SshSftpLocalFileSystemProvider(_ => folder == "missing" ? Path.GetFullPath("no-such-folder") : folder),
		});
		SftpClient client = await host.LogInAsync(Token);

		Assert.False(await client.RequestSubsystemAsync(Token));
	}

	// A rename without the call that refuses a target that exists gives the new name first and then takes the old one.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-006")]
	public async Task OldName_IsRemovedOnlyWhileItStandsForTheMovedFile()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), LINUX);

		if (OperatingSystem.IsLinux())
		{
			await RemoveOldNamesAsync();
		}
	}

	[SupportedOSPlatform("linux")]
	private async Task RemoveOldNamesAsync()
	{
		DirectoryInfo folder = Directory.CreateTempSubdirectory("sftp-move-");

		try
		{
			await File.WriteAllTextAsync(Path.Combine(folder.FullName, "from"), "another", Token);
			await File.WriteAllTextAsync(Path.Combine(folder.FullName, "to"), "moved", Token);
			using SshSftpLinuxDisk disk = new(folder.FullName);
			using SafeFileHandle held = disk.OpenFolder([]);

			Assert.Throws<SshSftpException>(() => SshSftpLinuxDisk.RemoveMovedName(held, "from", held, "to"));
			Assert.Equal("another", await File.ReadAllTextAsync(Path.Combine(folder.FullName, "from"), Token));

			// Two names of one file, as after the first step: the old one goes.
			disk.MakeHardLink(["second"], ["to"]);
			SshSftpLinuxDisk.RemoveMovedName(held, "second", held, "to");
			Assert.False(File.Exists(Path.Combine(folder.FullName, "second")));
			Assert.True(File.Exists(Path.Combine(folder.FullName, "to")));
		}
		finally
		{
			folder.Delete(recursive: true);
		}
	}

	// Windows reads the names of a folder by its path. A folder above it cannot be renamed here while the listed one is
	// open, so a path that leads elsewhere stands for one that was changed.
	[Fact]
	[Trait("Case", "TC-SFTPSRV-006")]
	public void FolderThatItsPathNoLongerLeadsTo_IsNotListed()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), WINDOWS);

		if (OperatingSystem.IsWindows())
		{
			ListElsewhere();
		}
	}

	[SupportedOSPlatform("windows")]
	private static void ListElsewhere()
	{
		DirectoryInfo folder = Directory.CreateTempSubdirectory("sftp-list-");

		try
		{
			folder.CreateSubdirectory("opened");
			folder.CreateSubdirectory("elsewhere");
			using SshSftpWindowsDisk disk = new(SshSftpWindowsDisk.Canonical(folder.FullName));
			using SafeFileHandle held = disk.OpenFolder(["opened"]);

			Assert.Empty(disk.List(held, ["opened"]));
			Assert.Throws<SshSftpException>(() => disk.List(held, ["elsewhere"]).Count());
		}
		finally
		{
			folder.Delete(recursive: true);
		}
	}
}

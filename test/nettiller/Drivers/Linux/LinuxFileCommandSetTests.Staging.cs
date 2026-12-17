// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Drivers.Linux;

public sealed partial class LinuxFileCommandSetTests
{
	/// <summary>
	/// Verifies that the staged file of an upload is a file in a hidden staging directory that is a sibling of the destination (the same directory, so the move stays on one file system),
	/// and that the directory name carries the token.
	/// </summary>
	[Theory]
	[InlineData("/var/tmp/backup.tgz", "/var/tmp/.nettiller-t0k.part/upload")]
	[InlineData("backup.tgz", ".nettiller-t0k.part/upload")]
	[InlineData("sub/dir/backup.tgz", "sub/dir/.nettiller-t0k.part/upload")]
	[InlineData("/backup.tgz", "/.nettiller-t0k.part/upload")]
	public void GetStagingPath_WithAPath_ReturnsAFileInAHiddenSiblingDirectoryThatCarriesTheToken(string path, string expected)
	{
		// Act
		string staged = _platform.GetStagingPath(path, "t0k");

		// Assert
		Assert.Equal(expected, staged);
		Assert.True(_platform.StagesUploads);
	}

	/// <summary>
	/// Verifies that a token that is not made of ASCII letters and digits is refused (it becomes part of a directory name, so a slash or a dot would change where the file goes).
	/// </summary>
	[Theory]
	[InlineData("a/b")]
	[InlineData("..")]
	[InlineData("t0k;")]
	[InlineData("t 0k")]
	[InlineData("t\u00e9k")]
	public void GetStagingPath_WithATokenThatIsNotLettersAndDigits_Throws(string token)
	{
		// Act & Assert
		Assert.Throws<ArgumentException>(() => _platform.GetStagingPath("/var/tmp/backup.tgz", token));
	}

	/// <summary>
	/// Verifies the command that creates the staging directory: one fixed script under sh -c with the directory as a separate quoted word (never part of the script), and that the directory then
	/// exists with mode 700, on the device.
	/// </summary>
	[Fact]
	public async Task PrepareStagingAsync_CreatesThePrivateDirectoryOfTheStagedFileWithAFixedScript()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		await using DeviceSession session = await OpenAsync(device);

		// Act
		await _platform.PrepareStagingAsync(session, "/var/tmp/it's/.nettiller-t0k.part/upload", Ct);

		// Assert
		Assert.Equal(
			["""sh -c 'umask 077 && mkdir -m 700 -- "$1" && echo NETTILLER_""STAGED' nettiller '/var/tmp/it'\''s/.nettiller-t0k.part'"""],
			device.Commands);
		Assert.Equal(["/var/tmp/it's/.nettiller-t0k.part"], device.Directories);
		Assert.Equal("700", device.DirectoryModes["/var/tmp/it's/.nettiller-t0k.part"]);
		Assert.All(device.Commands, static command => Assert.DoesNotContain("NETTILLER_STAGED", command, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a device that does not create the directory (no marker: mkdir failed, or the shell did not run the script) is an error with a fixed message and never a directory that is
	/// assumed to exist, and that a name that is taken is refused (mkdir has no <c>-p</c>).
	/// </summary>
	[Theory]
	[InlineData("fails")]
	[InlineData("scripts")]
	[InlineData("taken")]
	public async Task PrepareStagingAsync_WhenTheDeviceDoesNotCreateTheDirectory_ThrowsWithAFixedMessage(string problem)
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { StageFails = problem == "fails", ScriptsFail = problem == "scripts" };
		if (problem == "taken")
		{
			_ = device.Directories.Add("/var/tmp/.nettiller-t0k.part");
		}

		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.PrepareStagingAsync(session, "/var/tmp/.nettiller-t0k.part/upload", Ct));

		// Assert
		Assert.Equal("The device could not create the private staging directory for the upload.", exception.Message);
		Assert.DoesNotContain("/var/tmp", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Permission denied", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that only a file inside a <c>.nettiller-*.part</c> directory is treated as a staged file: the staging directory is derived from it, and nothing else can be given to the commands that
	/// create, move, or remove a staging directory.
	/// </summary>
	[Theory]
	[InlineData("/var/tmp/backup.tgz")]
	[InlineData("/var/tmp/.nettiller-t0k.part")]
	[InlineData("/var/tmp/.nettiller-t0k.part/")]
	[InlineData("/.nettiller-t0k.part")]
	[InlineData("/var/tmp/sub/upload")]
	[InlineData("/var/tmp/.nettiller-.part/upload")]
	[InlineData("/var/tmp/x.nettiller-t0k.part/upload")]
	[InlineData("upload")]
	public void StagingDirectory_WithAPathThatIsNotAStagedFile_Throws(string path)
	{
		// Act & Assert
		Assert.Throws<ArgumentException>(() => LinuxFileTransferCommandSet.StagingDirectory(path));
	}

	/// <summary>
	/// Verifies that the staging directory of a staged file is the directory it is in.
	/// </summary>
	[Fact]
	public void StagingDirectory_WithAStagedFile_ReturnsItsDirectory()
	{
		// Act & Assert
		Assert.Equal("/var/tmp/sub dir/.nettiller-t0k.part", LinuxFileTransferCommandSet.StagingDirectory("/var/tmp/sub dir/.nettiller-t0k.part/upload"));
		Assert.Equal("/.nettiller-t0k.part", LinuxFileTransferCommandSet.StagingDirectory("/.nettiller-t0k.part/upload"));
	}

	/// <summary>
	/// Verifies that a path with a backslash is refused for SCP (the provider quotes it with the backslash inside single quotes, which fish reads as an escape), that every other kind of path is
	/// accepted, and that the refusal names no path. The commands the platform runs itself accept a backslash, because they quote it outside the quotes.
	/// </summary>
	[Theory]
	[InlineData("/var/tmp/back\\slash", false)]
	[InlineData("/var/tmp/two\\\\slashes", false)]
	[InlineData("/var/tmp/trailing\\", false)]
	[InlineData("/var/tmp/\\'q", false)]
	[InlineData("/var/tmp/it's a file", true)]
	[InlineData("/var/tmp/'quoted'", true)]
	[InlineData("/var/tmp/!history", true)]
	[InlineData("/var/tmp/$(reboot)`id`;&|", true)]
	[InlineData("/var/tmp/\"double\"", true)]
	[InlineData("/var/tmp/my file.bin", true)]
	public void ValidateChannelPath_WithAPath_RefusesOnlyABackslash(string path, bool accepted)
	{
		// Act
		Exception? exception = Record.Exception(() => _platform.ValidateChannelPath(path));
		Exception? ownCommands = Record.Exception(() => _platform.ValidateRemotePath(path));

		// Assert
		Assert.Null(ownCommands);
		if (accepted)
		{
			Assert.Null(exception);
		}
		else
		{
			DeviceFileTransferException refusal = Assert.IsType<DeviceFileTransferException>(exception);
			Assert.Contains("backslash", refusal.Message, StringComparison.Ordinal);
			Assert.DoesNotContain("/var/tmp", refusal.Message, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that the path check of the file channel refuses a missing path with an argument exception, not with a failure of the check itself.
	/// </summary>
	[Fact]
	public void ValidateChannelPath_WithNoPath_ThrowsAnArgumentNullException()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => _platform.ValidateChannelPath(null!));
	}
}

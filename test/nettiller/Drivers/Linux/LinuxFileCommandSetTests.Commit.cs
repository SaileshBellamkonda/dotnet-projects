// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Drivers.Linux;

public sealed partial class LinuxFileCommandSetTests
{
	/// <summary>
	/// Verifies the two commands of a commit, in order (the permission step, then the move), each a fixed script with the paths as separate quoted words, that the destination
	/// then holds the staged file, and that no marker is spelled in the command lines.
	/// </summary>
	[Fact]
	public async Task CommitStagedFileAsync_CopiesThePermissionsThenMovesTheStagedFileOverTheDestination()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		device.Files["/var/tmp/it's.bin"] = Encoding.ASCII.GetBytes("old");
		device.Files["/var/tmp/.nettiller-t0k.part/upload"] = _archive;
		_ = device.Directories.Add("/var/tmp/.nettiller-t0k.part");
		await using DeviceSession session = await OpenAsync(device);

		// Act
		StagedFilePermissions permissions = await _platform.CommitStagedFileAsync(session, "/var/tmp/.nettiller-t0k.part/upload", "/var/tmp/it's.bin", Ct);

		// Assert
		Assert.Equal(StagedFilePermissions.Copied, permissions);
		Assert.Equal(2, device.Commands.Count);
		Assert.Equal("sh -c '" + LinuxFileTransferCommandSet.MODE_SCRIPT + """' nettiller '/var/tmp/.nettiller-t0k.part/upload' '/var/tmp/it'\''s.bin'""", device.Commands[0]);
		Assert.Equal("""sh -c 'test ! -d "$2" && mv -f -- "$1" "$2" && { rmdir -- "$3" 2>/dev/null; echo NETTILLER_""MOVED; }' nettiller '/var/tmp/.nettiller-t0k.part/upload' '/var/tmp/it'\''s.bin' '/var/tmp/.nettiller-t0k.part'""", device.Commands[1]);
		Assert.All(device.Commands, static command => Assert.DoesNotContain("NETTILLER_MOVED", command, StringComparison.Ordinal));
		Assert.All(device.Commands, static command => Assert.DoesNotContain("NETTILLER_MODE_COPIED", command, StringComparison.Ordinal));
		Assert.Equal(_archive, device.Files["/var/tmp/it's.bin"]);
		Assert.False(device.Files.ContainsKey("/var/tmp/.nettiller-t0k.part/upload"));
		Assert.Equal([("/var/tmp/.nettiller-t0k.part/upload", "/var/tmp/it's.bin")], device.Moves);
		Assert.Empty(device.Directories);
	}

	/// <summary>
	/// Verifies that the permission bits of the replaced file reach the file that replaces it, whatever mode SCP created the staged file with: a private file stays private,
	/// an executable stays executable, and the special bits (setuid, setgid, sticky) are never carried over.
	/// </summary>
	[Theory]
	[InlineData("600", "600")]
	[InlineData("755", "755")]
	[InlineData("640", "640")]
	[InlineData("4755", "755")]
	[InlineData("2770", "770")]
	[InlineData("1777", "777")]
	[InlineData("0", "0")]
	public async Task CommitStagedFileAsync_OverAnExistingFile_GivesTheNewFileTheModeOfTheOldOne(string oldMode, string expectedMode)
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		device.Files["/var/tmp/backup.tgz"] = Encoding.ASCII.GetBytes("old");
		device.Modes["/var/tmp/backup.tgz"] = oldMode;
		device.Files["/var/tmp/.nettiller-t0k.part/upload"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		StagedFilePermissions permissions = await _platform.CommitStagedFileAsync(session, "/var/tmp/.nettiller-t0k.part/upload", "/var/tmp/backup.tgz", Ct);

		// Assert
		Assert.Equal(StagedFilePermissions.Copied, permissions);
		Assert.Equal(expectedMode, device.Modes["/var/tmp/backup.tgz"]);
		Assert.Equal(_archive, device.Files["/var/tmp/backup.tgz"]);
	}

	/// <summary>
	/// Verifies that a destination that does not exist has nothing to preserve: the new file keeps the default mode SCP gave it.
	/// </summary>
	[Fact]
	public async Task CommitStagedFileAsync_WithoutAnExistingDestination_KeepsTheDefaultMode()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		device.Files["/var/tmp/.nettiller-t0k.part/upload"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		StagedFilePermissions permissions = await _platform.CommitStagedFileAsync(session, "/var/tmp/.nettiller-t0k.part/upload", "/var/tmp/backup.tgz", Ct);

		// Assert
		Assert.Equal(StagedFilePermissions.Default, permissions);
		Assert.DoesNotContain("/var/tmp/backup.tgz", device.Modes.Keys);
		Assert.Equal(_archive, device.Files["/var/tmp/backup.tgz"]);
	}

	/// <summary>
	/// Verifies that a mode that cannot be read never leaves the new file wider than the old one could have been: it is restricted to its owner.
	/// </summary>
	[Fact]
	public async Task CommitStagedFileAsync_WhenTheModeCannotBeRead_RestrictsTheNewFileToItsOwner()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { StatUnavailable = true };
		device.Files["/var/tmp/backup.tgz"] = Encoding.ASCII.GetBytes("old");
		device.Modes["/var/tmp/backup.tgz"] = "600";
		device.Files["/var/tmp/.nettiller-t0k.part/upload"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		StagedFilePermissions permissions = await _platform.CommitStagedFileAsync(session, "/var/tmp/.nettiller-t0k.part/upload", "/var/tmp/backup.tgz", Ct);

		// Assert
		Assert.Equal(StagedFilePermissions.Restricted, permissions);
		Assert.Equal("600", device.Modes["/var/tmp/backup.tgz"]);
	}

	/// <summary>
	/// Verifies that a chmod that fails does not fail the commit: the file is moved into place and the outcome is reported for the caller to log.
	/// </summary>
	[Fact]
	public async Task CommitStagedFileAsync_WhenChmodFails_StillMovesTheFileAndReportsIt()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { ChmodFails = true };
		device.Files["/var/tmp/backup.tgz"] = Encoding.ASCII.GetBytes("old");
		device.Files["/var/tmp/.nettiller-t0k.part/upload"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		StagedFilePermissions permissions = await _platform.CommitStagedFileAsync(session, "/var/tmp/.nettiller-t0k.part/upload", "/var/tmp/backup.tgz", Ct);

		// Assert
		Assert.Equal(StagedFilePermissions.Failed, permissions);
		Assert.Equal(_archive, device.Files["/var/tmp/backup.tgz"]);
		Assert.Equal([("/var/tmp/.nettiller-t0k.part/upload", "/var/tmp/backup.tgz")], device.Moves);
	}

	/// <summary>
	/// Verifies that a permission step that prints no marker is reported as unknown, and that the move still happens.
	/// </summary>
	[Fact]
	public async Task CommitStagedFileAsync_WhenThePermissionStepPrintsNothing_ReportsUnknown()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { ModeStepSilent = true };
		device.Files["/var/tmp/.nettiller-t0k.part/upload"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		StagedFilePermissions permissions = await _platform.CommitStagedFileAsync(session, "/var/tmp/.nettiller-t0k.part/upload", "/var/tmp/backup.tgz", Ct);

		// Assert
		Assert.Equal(StagedFilePermissions.Unknown, permissions);
		Assert.Equal(_archive, device.Files["/var/tmp/backup.tgz"]);
	}

	/// <summary>
	/// Verifies that a shell that does not run the scripts fails the commit (there is no marker for the move) with a fixed message, instead of reporting a file in place.
	/// </summary>
	[Fact]
	public async Task CommitStagedFileAsync_WhenTheShellDoesNotRunTheScripts_Throws()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { ScriptsFail = true };
		device.Files["/var/tmp/.nettiller-t0k.part/upload"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => _platform.CommitStagedFileAsync(session, "/var/tmp/.nettiller-t0k.part/upload", "/var/tmp/backup.tgz", Ct));

		// Assert
		Assert.Equal("The device could not move the uploaded file into place.", exception.Message);
		Assert.True(device.Files.ContainsKey("/var/tmp/.nettiller-t0k.part/upload"));
	}

	/// <summary>
	/// Verifies that a directory at the destination is refused (mv would move the file into it) and that a failing mv is reported with a fixed message.
	/// </summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task CommitStagedFileAsync_WhenTheDeviceDoesNotMoveTheFile_ThrowsWithoutDeviceOutput(bool destinationIsDirectory)
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { MoveFails = !destinationIsDirectory };
		device.Files["/var/tmp/.nettiller-t0k.part/upload"] = _archive;
		if (destinationIsDirectory)
		{
			device.Directories.Add("/var/tmp/backup.tgz");
		}

		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => _platform.CommitStagedFileAsync(session, "/var/tmp/.nettiller-t0k.part/upload", "/var/tmp/backup.tgz", Ct));

		// Assert
		Assert.DoesNotContain("Permission denied", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("/var/tmp", exception.Message, StringComparison.Ordinal);
		Assert.True(device.Files.ContainsKey("/var/tmp/.nettiller-t0k.part/upload"));
	}

	/// <summary>
	/// Verifies that a delete removes the file with a quoted, alias-proof command and is silent when the file is already gone.
	/// </summary>
	[Fact]
	public async Task DeleteFileAsync_RemovesTheFileAndIgnoresAMissingOne()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		device.Files["/var/tmp/partial.bin"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		await _platform.DeleteFileAsync(session, "/var/tmp/partial.bin", Ct);
		await _platform.DeleteFileAsync(session, "/var/tmp/partial.bin", Ct);

		// Assert
		Assert.Empty(device.Files);
		Assert.Equal(Enumerable.Repeat("""sh -c 'rm -f -- "$1" 2>/dev/null' nettiller '/var/tmp/partial.bin'""", 2), device.Commands);
	}

	/// <summary>
	/// Verifies that the cleanup of a staged file removes the file and then its staging directory with one alias-proof command, is silent when both are already gone, and leaves a staging
	/// directory that is not empty alone.
	/// </summary>
	[Fact]
	public async Task DeleteStagedFileAsync_RemovesTheFileAndItsDirectoryAndIgnoresWhatIsGone()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		device.Files["/var/tmp/.nettiller-t0k.part/upload"] = _archive;
		_ = device.Directories.Add("/var/tmp/.nettiller-t0k.part");
		await using DeviceSession session = await OpenAsync(device);

		// Act
		await _platform.DeleteStagedFileAsync(session, "/var/tmp/.nettiller-t0k.part/upload", Ct);
		await _platform.DeleteStagedFileAsync(session, "/var/tmp/.nettiller-t0k.part/upload", Ct);

		// Assert
		Assert.Empty(device.Files);
		Assert.Empty(device.Directories);
		Assert.Equal(
			Enumerable.Repeat("""sh -c 'rm -f -- "$1" 2>/dev/null; rmdir -- "$2" 2>/dev/null' nettiller '/var/tmp/.nettiller-t0k.part/upload' '/var/tmp/.nettiller-t0k.part'""", 2),
			device.Commands);
	}

	/// <summary>
	/// Verifies that the staging commands (the directory, the move and the delete) are refused for a path that is not a staged file, before anything is sent, so that no
	/// other directory can be handed to the command that removes one.
	/// </summary>
	[Fact]
	public async Task DeleteStagedFileAsync_ForAPathThatIsNotAStagedFile_ThrowsAndSendsNothing()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		await using DeviceSession session = await OpenAsync(device);

		// Act & Assert
		await Assert.ThrowsAsync<ArgumentException>(() => _platform.DeleteStagedFileAsync(session, "/var/tmp/backup.tgz", Ct));
		await Assert.ThrowsAsync<ArgumentException>(() => _platform.PrepareStagingAsync(session, "/var/tmp/backup.tgz", Ct));
		await Assert.ThrowsAsync<ArgumentException>(() => _platform.CommitStagedFileAsync(session, "/var/tmp/backup.tgz", "/var/tmp/target.tgz", Ct));
		Assert.Empty(device.Commands);
	}

	/// <summary>
	/// Verifies that the four queries that take a path (existence, size, free space and digest) refuse an empty or blank path with an argument exception, before a command is sent: a blank path never becomes a command on the device.
	/// </summary>
	/// <param name="path">The refused path.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public async Task Queries_WithABlankPath_ThrowAnArgumentExceptionAndSendNothing(string path)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(path);
		ScriptedLinuxFileDevice device = new();
		await using DeviceSession session = await OpenAsync(device);

		// Act & Assert
		await Assert.ThrowsAsync<ArgumentException>(() => _platform.FileExistsAsync(session, path, Ct));
		await Assert.ThrowsAsync<ArgumentException>(() => _platform.GetFileSizeAsync(session, path, Ct));
		await Assert.ThrowsAsync<ArgumentException>(() => _platform.GetFreeSpaceAsync(session, "/var/tmp", path, Ct));
		await Assert.ThrowsAsync<ArgumentException>(() => _platform.GetRemoteHashAsync(session, path, Ct));
		Assert.Empty(device.Commands);
	}
}

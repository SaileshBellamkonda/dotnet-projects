// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// Tests of <see cref="LinuxFileTransferCommandSet"/> against shell transcripts.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LinuxFileCommandSetTests
{
	private static readonly byte[] _archive = Encoding.ASCII.GetBytes("archive bytes");

	private readonly ManualTimeProvider _time = new();

	private readonly LinuxFileTransferCommandSet _platform = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<DeviceSession> OpenAsync(ScriptedLinuxFileDevice device)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		return await TestSessions.OpenAsync("linux", transport, _time);
	}

	/// <summary>
	/// Verifies that the default file system is used without asking the device.
	/// </summary>
	[Fact]
	public async Task DetectFileSystemAsync_ReturnsTheDefaultWithoutCommands()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		await using DeviceSession session = await OpenAsync(device);

		// Act
		string fileSystem = await _platform.DetectFileSystemAsync(session, Ct);

		// Assert
		Assert.Equal("/var/tmp", fileSystem);
		Assert.Empty(device.Commands);
	}

	/// <summary>
	/// Verifies existence checks, including names that GNU <c>ls</c> prints quoted on a terminal (a space, a quote, a backslash, a dollar sign): the answer
	/// never depends on how a shell would display the name.
	/// </summary>
	[Theory]
	[InlineData("/var/tmp/backup.tgz", true)]
	[InlineData("/var/tmp/absent.tgz", false)]
	[InlineData("/var/tmp/it's a file.tgz", true)]
	[InlineData("/var/tmp/my file.bin", true)]
	[InlineData("/var/tmp/back\\slash.bin", true)]
	[InlineData("/var/tmp/$(reboot);x", true)]
	[InlineData("/var/tmp/-rf", true)]
	[InlineData("/var/tmp/trailing\\", true)]
	[InlineData("/var/tmp/two\\\\slashes", true)]
	[InlineData("/var/tmp/NETTILLER_EXISTS", false)]
	[InlineData("/var/tmp/NETTILLER_ABSENT", false)]
	public async Task FileExistsAsync_WithAPath_ReportsWhetherItExists(string path, bool expected)
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		device.Files["/var/tmp/backup.tgz"] = _archive;
		device.Files["/var/tmp/it's a file.tgz"] = _archive;
		device.Files["/var/tmp/my file.bin"] = _archive;
		device.Files["/var/tmp/back\\slash.bin"] = _archive;
		device.Files["/var/tmp/$(reboot);x"] = _archive;
		device.Files["/var/tmp/-rf"] = _archive;
		device.Files["/var/tmp/trailing\\"] = _archive;
		device.Files["/var/tmp/two\\\\slashes"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		bool exists = await _platform.FileExistsAsync(session, path, Ct);

		// Assert
		Assert.Equal(expected, exists);
	}

	/// <summary>
	/// Verifies that hostile paths reach the device only inside a single-quoted word.
	/// </summary>
	[Fact]
	public async Task FileExistsAsync_WithShellMetacharacters_SendsAQuotedWord()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		await using DeviceSession session = await OpenAsync(device);

		// Act
		bool exists = await _platform.FileExistsAsync(session, "/var/tmp/$(reboot);x", Ct);

		// Assert: the script is a fixed word, the path is a separate quoted word that the shell never interprets, and no path is part of the script.
		Assert.False(exists);
		Assert.Equal(["""sh -c 'if test -e "$1" || test -h "$1"; then echo NETTILLER_""EXISTS; else echo NETTILLER_""ABSENT; fi' nettiller '/var/tmp/$(reboot);x'"""], device.Commands);
	}

	/// <summary>
	/// Verifies that a device that prints neither marker (a login shell that did not run the script) makes the check fail, with a fixed message, instead of answering "the file is missing":
	/// otherwise an upload without overwriting would replace an existing file.
	/// </summary>
	[Fact]
	public async Task FileExistsAsync_WhenNeitherMarkerIsPrinted_ThrowsInsteadOfReportingTheFileMissing()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { ScriptsFail = true };
		device.Files["/var/tmp/backup.tgz"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.FileExistsAsync(session, "/var/tmp/backup.tgz", Ct));

		// Assert
		Assert.Equal("The device did not report whether the file exists.", exception.Message);
		Assert.DoesNotContain("syntax error", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the marker is not spelled in the command, so that an echo of the command line (repainted, or not stripped) can never be mistaken for the answer.
	/// </summary>
	[Fact]
	public async Task FileExistsAsync_SendsACommandThatDoesNotSpellItsMarker()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		await using DeviceSession session = await OpenAsync(device);

		// Act
		bool exists = await _platform.FileExistsAsync(session, "/var/tmp/absent.tgz", Ct);

		// Assert
		Assert.False(exists);
		string command = Assert.Single(device.Commands);
		Assert.DoesNotContain("NETTILLER_EXISTS", command, StringComparison.Ordinal);
		Assert.DoesNotContain("NETTILLER_ABSENT", command, StringComparison.Ordinal);
	}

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

	/// <summary>
	/// Verifies the file size and its failure when the file is missing.
	/// </summary>
	[Fact]
	public async Task GetFileSizeAsync_ReadsWcAndFailsForMissingFiles()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		device.Files["/var/tmp/backup.tgz"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		long size = await _platform.GetFileSizeAsync(session, "/var/tmp/backup.tgz", Ct);
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetFileSizeAsync(session, "/var/tmp/absent.tgz", Ct));

		// Assert
		Assert.Equal(_archive.Length, size);
		Assert.Equal("The file was not found on the device.", exception.Message);
		Assert.DoesNotContain("absent", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the size is the number on its own line, whatever else the shell prints around it.
	/// </summary>
	[Fact]
	public async Task GetFileSizeAsync_WithANoiseLineAroundTheCount_ReadsTheCount()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { Noise = "bash: warning: setlocale: LC_ALL: cannot change locale (de_DE.UTF-8)" };
		device.Files["/var/tmp/backup.tgz"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		long size = await _platform.GetFileSizeAsync(session, "/var/tmp/backup.tgz", Ct);

		// Assert
		Assert.Equal(_archive.Length, size);
	}

	/// <summary>
	/// Verifies that free space comes from the Available column of <c>df -Pk</c>, in kibibytes.
	/// </summary>
	[Fact]
	public async Task GetFreeSpaceAsync_ReadsTheAvailableColumnInKibibytes()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { FreeKilobytes = 12_345 };
		await using DeviceSession session = await OpenAsync(device);

		// Act
		long free = await _platform.GetFreeSpaceAsync(session, "/var/tmp", "/var/tmp/backup.tgz", Ct);

		// Assert
		Assert.Equal(12_345L * 1024, free);
		Assert.Equal(["df -Pk -- '/var/tmp'"], device.Commands);
	}

	/// <summary>
	/// Verifies that a file system name with spaces (a network share) does not shift the columns: the Available column is found from the capacity.
	/// </summary>
	[Fact]
	public async Task GetFreeSpaceAsync_WithASpaceInTheFileSystemName_ReadsTheAvailableColumn()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { FreeKilobytes = 777, FileSystemName = "//nas01/my share", Noise = "warning: locale" };
		await using DeviceSession session = await OpenAsync(device);

		// Act
		long free = await _platform.GetFreeSpaceAsync(session, "/var/tmp", "/var/tmp/backup.tgz", Ct);

		// Assert
		Assert.Equal(777L * 1024, free);
	}

	/// <summary>
	/// Verifies that an absolute path with no file system measures its parent directory.
	/// </summary>
	[Fact]
	public async Task GetFreeSpaceAsync_WithNoFileSystem_MeasuresTheParentDirectory()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		await using DeviceSession session = await OpenAsync(device);

		// Act
		_ = await _platform.GetFreeSpaceAsync(session, string.Empty, "/srv/data/backup.tgz", Ct);

		// Assert
		Assert.Equal(["df -Pk -- '/srv/data'"], device.Commands);
	}

	/// <summary>
	/// Verifies that the SHA-256 digest is read, and a missing file yields an error.
	/// </summary>
	[Fact]
	public async Task GetRemoteHashAsync_ReadsSha256sumOutput()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new();
		device.Files["/var/tmp/backup.tgz"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		string hash = await _platform.GetRemoteHashAsync(session, "/var/tmp/backup.tgz", Ct);

		// Assert
		Assert.Equal(Convert.ToHexString(SHA256.HashData(_archive)), hash, ignoreCase: true);
		await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetRemoteHashAsync(session, "/var/tmp/absent.tgz", Ct));
		Assert.Equal("sha256sum < '/var/tmp/backup.tgz'", device.Commands[0]);
	}

	/// <summary>
	/// Verifies, for printed texts of fixed shapes, which one the digest reader takes: a line that starts, after blanks or a tab, with exactly sixty-four hexadecimal digits in either letter case is the digest and is returned as printed (a blank before it is dropped,
	/// the letter case is kept), and a non-hexadecimal character glued onto it is not looked at.
	/// </summary>
	/// <param name="printed">What the device prints in front of the two blanks and the dash.</param>
	/// <param name="expected">The digest that the reader returns.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
	[InlineData("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF", "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF")]
	[InlineData("0123456789aBcDeF0123456789aBcDeF0123456789aBcDeF0123456789aBcDeF", "0123456789aBcDeF0123456789aBcDeF0123456789aBcDeF0123456789aBcDeF")]
	[InlineData(" 0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
	[InlineData("\t0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
	[InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdefg", "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
	public async Task GetRemoteHashAsync_WithAPrintedDigestOfAFixedShape_ReturnsTheDigestAsPrinted(string printed, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(printed);
		ArgumentNullException.ThrowIfNull(expected);
		const string path = "/var/tmp/backup.tgz";
		ScriptedLinuxFileDevice device = new();
		device.Files[path] = _archive;
		device.HashOverrides[path] = printed;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		string hash = await _platform.GetRemoteHashAsync(session, path, Ct);

		// Assert
		Assert.Equal(expected, hash);
	}

	/// <summary>
	/// Verifies, for printed texts of fixed shapes, which ones the digest reader refuses with the fixed message: sixty-three digits, sixty-five digits (the extra digit in lower or upper case, so that the lookahead covers both cases), a text in front of the digest on
	/// its line, and a line that holds no hexadecimal run at all.
	/// </summary>
	/// <param name="printed">What the device prints in front of the two blanks and the dash.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcde")]
	[InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdefa")]
	[InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdefF")]
	[InlineData("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEFf")]
	[InlineData("x0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
	[InlineData("not a digest")]
	public async Task GetRemoteHashAsync_WithAPrintedTextThatIsNoDigest_ThrowsWithTheFixedMessage(string printed)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(printed);
		const string path = "/var/tmp/backup.tgz";
		ScriptedLinuxFileDevice device = new();
		device.Files[path] = _archive;
		device.HashOverrides[path] = printed;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetRemoteHashAsync(session, path, Ct));

		// Assert
		Assert.Equal("The device did not return a SHA-256 digest for the file.", failure.Message);
	}

	/// <summary>
	/// Verifies that a name with a backslash does not hide the digest: GNU <c>sha256sum</c> starts such a line with a backslash, so the file is read from
	/// standard input and no name is printed.
	/// </summary>
	[Fact]
	public async Task GetRemoteHashAsync_WithABackslashInTheName_ReadsTheDigest()
	{
		// Arrange
		const string path = "/var/tmp/back\\slash.bin";
		ScriptedLinuxFileDevice device = new() { Noise = "warning: locale" };
		device.Files[path] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		string hash = await _platform.GetRemoteHashAsync(session, path, Ct);

		// Assert
		Assert.Equal(Convert.ToHexString(SHA256.HashData(_archive)), hash, ignoreCase: true);
	}

	/// <summary>
	/// Verifies that the size, space, and hash queries fail (with a fixed message that holds no device text) when the device prints no number, table, or digest,
	/// like a login shell that cannot run the command line: none of them turns silence into a value.
	/// </summary>
	[Fact]
	public async Task Queries_WhenTheDevicePrintsNoAnswer_Throw()
	{
		// Arrange
		ScriptedLinuxFileDevice device = new() { QueriesFail = true };
		device.Files["/var/tmp/backup.tgz"] = _archive;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceFileTransferException size = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetFileSizeAsync(session, "/var/tmp/backup.tgz", Ct));
		DeviceFileTransferException space = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetFreeSpaceAsync(session, "/var/tmp", "/var/tmp/backup.tgz", Ct));
		DeviceFileTransferException hash = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetRemoteHashAsync(session, "/var/tmp/backup.tgz", Ct));

		// Assert
		Assert.Equal("The size of the file could not be read.", size.Message);
		Assert.Equal("The free space of the device file system could not be read.", space.Message);
		Assert.Equal("The device did not return a SHA-256 digest for the file.", hash.Message);
		Assert.All([size, space, hash], static exception => Assert.DoesNotContain("syntax error", exception.Message, StringComparison.Ordinal));
	}
}

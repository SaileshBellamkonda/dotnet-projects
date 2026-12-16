// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

using static GoldBull.NetTiller.Core.Files.FileTransferRig;

namespace GoldBull.NetTiller.Core.Files;

public sealed partial class FileTransferServiceStagingTests
{
	#region Linux: staged upload

	/// <summary>
	/// Verifies that an overwriting upload leaves the previous file in place while the new one is copied (the copy has written its file when the destination is looked at),
	/// and that with verification on the destination is replaced only after the staged file's hash was compared, leaving no staged file behind.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutOverAnExistingFile_KeepsTheOldFileUntilTheStagedOneIsVerifiedAndMoved()
	{
		// Arrange
		LinuxFileDevice device = new();
		device.Files[FINAL] = _old;
		ScriptedFileTransferProvider provider = new();
		byte[]? finalAfterTheCopyWrote = null;
		byte[]? stagedAfterTheCopyWrote = null;
		int commandsWhenTheCopyEnded = -1;
		provider.OnUploaded = (remotePath, content) =>
		{
			// The copy has written its file first; only then is the destination read. A copy that went straight to the destination would show the new bytes here.
			device.Receive(remotePath, content);
			finalAfterTheCopyWrote = device.Files[FINAL];
			stagedAfterTheCopyWrote = device.Files.GetValueOrDefault(STAGED);
			commandsWhenTheCopyEnded = device.Commands.Count;
		};
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		FileTransferResult result = await TransferAsync(session, provider, Put(FINAL, overwrite: true), NewEnvironment(), Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(_old, finalAfterTheCopyWrote);
		Assert.Equal(_new, stagedAfterTheCopyWrote);
		Assert.Equal(STAGED, Assert.Single(provider.Uploads).RemotePath);
		Assert.Equal(_new, device.Files[FINAL]);
		Assert.Equal([FINAL], device.Files.Keys);
		Assert.Equal([(STAGED, FINAL)], device.Moves);
		Assert.Empty(device.Directories);
		Assert.DoesNotContain(RM_STAGED, device.Commands);

		// The hash of the staged file was asked for after the copy and before the move, and nothing moved before the copy ended.
		string[] afterTheCopy = [.. device.Commands.Skip(commandsWhenTheCopyEnded)];
		Assert.Equal($"sha256sum < '{STAGED}'", afterTheCopy[0]);
		Assert.Contains("mv -f", afterTheCopy[^1], StringComparison.Ordinal);
		Assert.DoesNotContain(device.Commands.Take(commandsWhenTheCopyEnded), static command => command.Contains("mv -f", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the staging directory is created before the copy and is private when the copy writes into it (mode 700, so no other account can read the new content of an
	/// overwritten file while it is copied, hashed, and given its mode), that the copy goes into that directory, and that nothing of it is left behind after the move.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPut_CopiesIntoAPrivateStagingDirectoryCreatedBeforeTheCopyAndRemovesItAfterTheMove()
	{
		// Arrange
		LinuxFileDevice device = new();
		device.Files[FINAL] = _old;
		ScriptedFileTransferProvider provider = new();
		int commandsWhenTheCopyEnded = -1;
		provider.OnUploaded = (remotePath, content) =>
		{
			device.Receive(remotePath, content);
			commandsWhenTheCopyEnded = device.Commands.Count;
		};
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		_ = await TransferAsync(session, provider, Put(FINAL, overwrite: true), NewEnvironment(), Ct);

		// Assert
		(string Path, string? DirectoryMode) received = Assert.Single(device.Received);
		Assert.Equal(STAGED, received.Path);
		Assert.Equal("700", received.DirectoryMode);
		Assert.Equal(1, device.Commands.Count(static command => command == MKDIR_STAGING));
		Assert.True(device.Commands.IndexOf(MKDIR_STAGING) < commandsWhenTheCopyEnded, "The staging directory was not created before the copy ended.");
		Assert.Empty(device.Directories);
		Assert.Empty(device.DirectoryModes);
		Assert.Equal([FINAL], device.Files.Keys);
	}

	/// <summary>
	/// Verifies that an upload whose staging directory cannot be created fails before a byte is copied, leaves the destination as it was, and does not leave a directory behind.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutWhenTheStagingDirectoryCannotBeCreated_FailsBeforeCopyingAndLeavesTheDestination()
	{
		// Arrange
		LinuxFileDevice device = new() { StageFails = true };
		device.Files[FINAL] = _old;
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = device.Receive
		};
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => TransferAsync(session, provider, Put(FINAL, overwrite: true), NewEnvironment(), Ct));

		// Assert
		Assert.Equal("The device could not create the private staging directory for the upload.", exception.Message);
		Assert.DoesNotContain("Permission denied", exception.Message, StringComparison.Ordinal);
		Assert.Empty(provider.Uploads);
		Assert.Empty(device.Received);
		Assert.Equal(_old, device.Files[FINAL]);
		Assert.Equal([FINAL], device.Files.Keys);
		Assert.Empty(device.Directories);
		Assert.DoesNotContain(RM_STAGED, device.Commands);
	}

	/// <summary>
	/// Verifies that a staging directory whose name is taken is never adopted: the device refuses it, the upload fails, and the directory that was there is untouched (the copy never wrote
	/// into it, and no cleanup runs for a directory the transfer did not create).
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutWhenTheStagingNameIsTaken_FailsWithoutCopyingIntoIt()
	{
		// Arrange
		LinuxFileDevice device = new();
		_ = device.Directories.Add(STAGING_DIRECTORY);
		device.Files[STAGING_DIRECTORY + "/other"] = _old;
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = device.Receive
		};
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		await Assert.ThrowsAsync<DeviceFileTransferException>(() => TransferAsync(session, provider, Put(FINAL), NewEnvironment(), Ct));

		// Assert
		Assert.Empty(provider.Uploads);
		Assert.Contains(STAGING_DIRECTORY, device.Directories);
		Assert.Equal(_old, device.Files[STAGING_DIRECTORY + "/other"]);
		Assert.DoesNotContain(RM_STAGED, device.Commands);
	}

	/// <summary>
	/// Verifies that turning verification off still stages the file and moves it into place as soon as the copy ended without an error, without asking the device for a hash,
	/// and reports the upload as not verified: nothing but the copy's own success stands between the staged file and the destination.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutWithoutVerification_StillMovesTheStagedFileIntoPlace()
	{
		// Arrange
		LinuxFileDevice device = new();
		device.Files[FINAL] = _old;
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = device.Receive
		};
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		FileTransferResult result = await TransferAsync(session, provider, Put(FINAL, overwrite: true, verify: false), NewEnvironment(), Ct);

		// Assert
		Assert.False(result.Verified);
		Assert.Equal(_new, device.Files[FINAL]);
		Assert.Equal([FINAL], device.Files.Keys);
		Assert.DoesNotContain(device.Commands, static command => command.StartsWith("sha256sum", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that overwriting a private file leaves a private file: the mode of the replaced file reaches the file that replaces it, whatever mode SCP created the staged file
	/// with, and nothing is logged for a step that worked.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutOverAPrivateFile_KeepsItPrivate()
	{
		// Arrange
		LinuxFileDevice device = new();
		device.Files[FINAL] = _old;
		device.Modes[FINAL] = "600";
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = device.Receive
		};
		CapturingLogger logger = new();
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		FileTransferResult result = await TransferAsync(session, provider, Put(FINAL, overwrite: true), NewEnvironment(logger: logger), Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(_new, device.Files[FINAL]);
		Assert.Equal("600", device.Modes[FINAL]);
		Assert.Empty(logger.Entries);
	}

	/// <summary>
	/// Verifies that a new file (no destination to replace) keeps the mode SCP created it with and logs nothing.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutOfANewFile_KeepsTheDefaultModeAndLogsNothing()
	{
		// Arrange
		LinuxFileDevice device = new();
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = device.Receive
		};
		CapturingLogger logger = new();
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		_ = await TransferAsync(session, provider, Put(FINAL), NewEnvironment(logger: logger), Ct);

		// Assert
		Assert.Equal(_new, device.Files[FINAL]);
		Assert.DoesNotContain(FINAL, device.Modes.Keys);
		Assert.Empty(logger.Entries);
	}

	/// <summary>
	/// Verifies that a mode that cannot be carried over never fails the upload: the verified file is moved into place and one warning names the outcome, without any path,
	/// command, or device text. With no logger nothing is logged and the upload still completes.
	/// </summary>
	[Theory]
	[InlineData("chmod", "Failed", true)]
	[InlineData("stat", "Restricted", true)]
	[InlineData("silent", "Unknown", true)]
	[InlineData("chmod", "Failed", false)]
	public async Task TransferAsync_LinuxPutWhenThePermissionsCannotBeCopied_CompletesAndLogsAWarning(string problem, string outcome, bool withLogger)
	{
		// Arrange
		LinuxFileDevice device = new() { ChmodFails = problem == "chmod", StatUnavailable = problem == "stat", ModeStepSilent = problem == "silent" };
		device.Files[FINAL] = _old;
		device.Modes[FINAL] = "600";
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = device.Receive
		};
		CapturingLogger logger = new();
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		FileTransferResult result = await TransferAsync(session, provider, Put(FINAL, overwrite: true), NewEnvironment(logger: withLogger ? logger : null), Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(_new, device.Files[FINAL]);
		Assert.Equal([FINAL], device.Files.Keys);
		if (withLogger)
		{
			CapturedLog entry = Assert.Single(logger.Entries);
			Assert.Equal(LogLevel.Warning, entry.Level);
			Assert.Contains($"Outcome={outcome}", entry.Message, StringComparison.Ordinal);
			Assert.Contains("DeviceType=linux", entry.Message, StringComparison.Ordinal);
			Assert.DoesNotContain("/var/tmp", entry.Message, StringComparison.Ordinal);
			Assert.DoesNotContain("backup", entry.Message, StringComparison.Ordinal);
			Assert.Null(entry.Exception);
		}
		else
		{
			Assert.Empty(logger.Entries);
		}
	}

	/// <summary>
	/// Verifies that a login shell that does not run the existence script (no marker at all) is an error and never "the file is missing": the upload without overwriting does not
	/// replace the existing file, and no SCP connection is opened.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutWhenTheExistenceCheckPrintsNothing_FailsBeforeUploadingAnything()
	{
		// Arrange
		LinuxFileDevice device = new() { ScriptsFail = true };
		device.Files[FINAL] = _old;
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => TransferAsync(session, provider, Put(FINAL), NewEnvironment(), Ct));

		// Assert
		Assert.Equal("The device did not report whether the file exists.", exception.Message);
		Assert.Empty(provider.Calls);
		Assert.Empty(provider.Uploads);
		Assert.Equal(_old, device.Files[FINAL]);
		Assert.Equal([FINAL], device.Files.Keys);
	}

	/// <summary>
	/// Verifies that a file that does not match after the copy is never moved into place: the previous file survives and the staged file is deleted.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutWithMismatchingStagedHash_KeepsTheOldFileAndRemovesTheStagedFile()
	{
		// Arrange
		LinuxFileDevice device = new();
		device.Files[FINAL] = _old;
		device.HashOverrides[STAGED] = _wrongSha256;
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = device.Receive
		};
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => TransferAsync(session, provider, Put(FINAL, overwrite: true), NewEnvironment(), Ct));

		// Assert
		Assert.Contains("does not match", exception.Message, StringComparison.Ordinal);
		Assert.Equal(_old, device.Files[FINAL]);
		Assert.Equal([FINAL], device.Files.Keys);
		Assert.Empty(device.Directories);
		Assert.Equal(RM_STAGED, device.Commands[^1]);
		Assert.DoesNotContain(device.Commands, static command => command.Contains("mv -f", StringComparison.Ordinal));
	}

	#endregion
}

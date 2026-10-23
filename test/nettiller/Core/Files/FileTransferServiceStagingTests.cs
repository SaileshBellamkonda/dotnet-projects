// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

using static GoldBull.NetTiller.Core.Files.FileTransferRig;

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Tests of what an upload leaves on the device when it does not succeed: on Linux the file is staged under a temporary name and moved over the destination only
/// once the copy is complete (and its hash matched, when verification is on), so the previous file survives a failed, cancelled, or timed-out copy and a copy that
/// does not match; on Cisco IOS (no staging) a partial or unverified file at a destination that did not exist is deleted, and an existing file is left alone.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileTransferServiceStagingTests
{
	private const string STAGING_DIRECTORY = "/var/tmp/.nettiller-t0k.part";

	private const string STAGED = "/var/tmp/.nettiller-t0k.part/upload";

	private const string FINAL = "/var/tmp/backup.tgz";

	private const string RM_STAGED = """sh -c 'rm -f -- "$1" 2>/dev/null; rmdir -- "$2" 2>/dev/null' nettiller '/var/tmp/.nettiller-t0k.part/upload' '/var/tmp/.nettiller-t0k.part'""";

	private const string MKDIR_STAGING = """sh -c 'umask 077 && mkdir -m 700 -- "$1" && echo NETTILLER_""STAGED' nettiller '/var/tmp/.nettiller-t0k.part'""";

	private static readonly string _wrongSha256 = new('0', 64);

	private static readonly string _wrongMd5 = new('0', 32);

	private static readonly byte[] _old = Encoding.ASCII.GetBytes("previous archive");

	private static readonly byte[] _new = Encoding.ASCII.GetBytes("new archive bytes");

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static FileTransferRequest Put(string remotePath, bool overwrite = false, bool verify = true) =>
		new()
		{
			Direction = FileTransferDirection.Put,
			RemotePath = remotePath,
			Content = _new,
			Overwrite = overwrite,
			VerifyHash = verify,
		};

	private static Task<FileTransferResult> TransferAsync(DeviceSession session, ScriptedFileTransferProvider provider, FileTransferRequest request, FileTransferEnvironment environment, CancellationToken cancellationToken) =>
		RunAsync(session, provider, request, null, environment, cancellationToken);

	private static void PartialToLinux(LinuxFileDevice device, ScriptedFileTransferProvider provider, Func<CancellationToken, Task> afterPartial)
	{
		provider.OnPartialUpload = device.Receive;
		provider.AfterPartialUpload = afterPartial;
	}

	private static void PartialToIos(IosFileDevice device, ScriptedFileTransferProvider provider, Func<CancellationToken, Task> afterPartial)
	{
		provider.OnPartialUpload = (remotePath, partial) => device.Files[remotePath["flash:/".Length..]] = partial;
		provider.AfterPartialUpload = afterPartial;
	}

	private static Task Drop(CancellationToken token) => throw new DeviceFileTransferException("The SCP upload failed.");

	private async Task<DeviceSession> OpenLinuxAsync(LinuxFileDevice device) =>
		await TestSessions.OpenAsync("linux", device.Attach(_time), _time);

	private async Task<DeviceSession> OpenIosAsync(IosFileDevice device) =>
		await TestSessions.OpenAsync("cisco_ios", device.Attach(_time), _time);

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

	/// <summary>
	/// Verifies that a copy that breaks off midway (a dropped connection) leaves the previous file untouched, or no file at all when there was none, and no staged file.
	/// </summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task TransferAsync_LinuxPutWhenTheCopyFailsMidway_LeavesTheDestinationAsItWasAndRemovesTheStagedFile(bool destinationExisted)
	{
		// Arrange
		LinuxFileDevice device = new();
		if (destinationExisted)
		{
			device.Files[FINAL] = _old;
		}

		ScriptedFileTransferProvider provider = new();
		PartialToLinux(device, provider, Drop);
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => TransferAsync(session, provider, Put(FINAL, overwrite: destinationExisted), NewEnvironment(), Ct));

		// Assert
		Assert.Equal("The SCP upload failed.", exception.Message);
		string[] expectedFiles = destinationExisted ? [FINAL] : [];
		Assert.Equal(expectedFiles, device.Files.Keys);
		Assert.Empty(device.Directories);
		Assert.Equal(RM_STAGED, device.Commands[^1]);
		Assert.DoesNotContain(device.Commands, static command => command.StartsWith("sha256sum", StringComparison.Ordinal) && command.Contains(".part", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that cancelling midway leaves the previous file untouched and deletes the staged file, although the token of the transfer is already cancelled
	/// (the cleanup has a limit of its own), and that the caller still sees the cancellation.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutWhenCancelledMidway_LeavesTheOldFileAndRemovesTheStagedFile()
	{
		// Arrange
		LinuxFileDevice device = new();
		device.Files[FINAL] = _old;
		ScriptedFileTransferProvider provider = new();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		PartialToLinux(device, provider, async token =>
		{
			await cancellation.CancelAsync();
			token.ThrowIfCancellationRequested();
		});
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act & Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TransferAsync(session, provider, Put(FINAL, overwrite: true), NewEnvironment(), cancellation.Token));
		Assert.Equal(_old, device.Files[FINAL]);
		Assert.Equal([FINAL], device.Files.Keys);
		Assert.Empty(device.Directories);
		Assert.Equal(RM_STAGED, device.Commands[^1]);
	}

	/// <summary>
	/// Verifies that exceeding the transfer time limit midway is a <see cref="DeviceFileTransferException"/> that leaves the previous file untouched and deletes the staged file.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutWhenTheTimeLimitPassesMidway_LeavesTheOldFileAndRemovesTheStagedFile()
	{
		// Arrange
		ManualTimeProvider clock = new();
		LinuxFileDevice device = new();
		device.Files[FINAL] = _old;
		ScriptedFileTransferProvider provider = new();
		PartialToLinux(device, provider, token =>
		{
			clock.Advance(TimeSpan.FromMinutes(11));
			return Task.Delay(Timeout.Infinite, token);
		});
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => TransferAsync(session, provider, Put(FINAL, overwrite: true), NewEnvironment(clock, TimeSpan.FromMinutes(10)), Ct));

		// Assert
		Assert.Contains("time limit", exception.Message, StringComparison.Ordinal);
		Assert.Equal(_old, device.Files[FINAL]);
		Assert.Equal([FINAL], device.Files.Keys);
		Assert.Empty(device.Directories);
		Assert.Equal(RM_STAGED, device.Commands[^1]);
	}

	/// <summary>
	/// Verifies the worst case of a cancellation while the device hashes the staged file: the transfer stops waiting (the caller sees the cancellation), the destination is untouched, and the
	/// cleanup still removes the staged file and its directory under its own limit, although the token of the transfer is cancelled.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutWhenCancelledWhileTheDeviceHashes_LeavesTheOldFileAndRemovesTheStagedFileAndItsDirectory()
	{
		// Arrange
		LinuxFileDevice device = new();
		device.Files[FINAL] = _old;
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = device.Receive
		};
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		device.ReplyDelay = command =>
		{
			if (command != $"sha256sum < '{STAGED}'")
			{
				return TimeSpan.Zero;
			}

			// The hash is on its way: the caller cancels now, and the device answers an hour later (on the fake clock, which is never advanced).
			cancellation.Cancel();
			return TimeSpan.FromHours(1);
		};
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act & Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TransferAsync(session, provider, Put(FINAL, overwrite: true), NewEnvironment(), cancellation.Token));
		Assert.Equal(_old, device.Files[FINAL]);
		Assert.Equal([FINAL], device.Files.Keys);
		Assert.Empty(device.Directories);
		Assert.Empty(device.Moves);
		Assert.Equal(RM_STAGED, device.Commands[^1]);
	}

	/// <summary>
	/// Documents the worst case of the time limit passing while the device moves the staged file: the device completes the move although the caller is told that the transfer exceeded its time
	/// limit, so the destination holds the new content (compared before the move, because verification is on); the cleanup then finds nothing of the transfer left, and no directory stays.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutWhenTheTimeLimitPassesWhileTheDeviceMoves_ReportsTheTimeLimitAlthoughTheDestinationWasReplaced()
	{
		// Arrange
		ManualTimeProvider clock = new();
		LinuxFileDevice device = new();
		device.Files[FINAL] = _old;
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = device.Receive
		};
		device.ReplyDelay = command =>
		{
			if (!command.Contains("mv -f", StringComparison.Ordinal))
			{
				return TimeSpan.Zero;
			}

			// The move is on its way and the time limit passes; the device carries the move out (the fake applies it at once) and answers an hour later.
			clock.Advance(TimeSpan.FromMinutes(11));
			return TimeSpan.FromHours(1);
		};
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => TransferAsync(session, provider, Put(FINAL, overwrite: true), NewEnvironment(clock, TimeSpan.FromMinutes(10)), Ct));

		// Assert
		Assert.Contains("time limit", exception.Message, StringComparison.Ordinal);
		Assert.Equal([(STAGED, FINAL)], device.Moves);
		Assert.Equal(_new, device.Files[FINAL]);
		Assert.Equal([FINAL], device.Files.Keys);
		Assert.Empty(device.Directories);
		Assert.Equal(RM_STAGED, device.Commands[^1]);
	}

	/// <summary>
	/// Verifies that a move that fails is reported, leaves the previous file untouched, and does not leave the verified staged file behind.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutWhenTheMoveFails_LeavesTheOldFileAndRemovesTheStagedFile()
	{
		// Arrange
		LinuxFileDevice device = new() { MoveFails = true };
		device.Files[FINAL] = _old;
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = device.Receive
		};
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => TransferAsync(session, provider, Put(FINAL, overwrite: true), NewEnvironment(), Ct));

		// Assert
		Assert.Contains("move the uploaded file", exception.Message, StringComparison.Ordinal);
		Assert.Equal(_old, device.Files[FINAL]);
		Assert.Equal([FINAL], device.Files.Keys);
		Assert.Empty(device.Directories);
		Assert.Equal(RM_STAGED, device.Commands[^1]);
	}

	/// <summary>
	/// Verifies that a directory at the destination is neither replaced nor filled with the staged file, and that the staged file is deleted.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutOverADirectory_IsRefusedAndTheStagedFileRemoved()
	{
		// Arrange
		LinuxFileDevice device = new();
		device.Directories.Add(FINAL);
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = device.Receive
		};
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		await Assert.ThrowsAsync<DeviceFileTransferException>(() => TransferAsync(session, provider, Put(FINAL, overwrite: true, verify: false), NewEnvironment(), Ct));

		// Assert
		Assert.Empty(device.Files);
		Assert.Equal([FINAL], device.Directories);
		Assert.Equal(RM_STAGED, device.Commands[^1]);
	}

	/// <summary>
	/// Verifies that a file channel that cannot be opened leaves the destination as it was and removes the staging directory that the transfer created before it asked for the channel.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutWhenTheFileChannelFails_RemovesTheStagingDirectoryAndLeavesTheDestination()
	{
		// Arrange
		LinuxFileDevice device = new();
		device.Files[FINAL] = _old;
		ScriptedFileTransferProvider provider = new() { Failure = new DeviceConnectionException("The file channel failed.") };
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		await Assert.ThrowsAsync<DeviceConnectionException>(() => TransferAsync(session, provider, Put(FINAL, overwrite: true), NewEnvironment(), Ct));

		// Assert
		Assert.Contains(MKDIR_STAGING, device.Commands);
		Assert.Equal(RM_STAGED, device.Commands[^1]);
		Assert.Equal(_old, device.Files[FINAL]);
		Assert.Equal([FINAL], device.Files.Keys);
		Assert.Empty(device.Directories);
	}

	/// <summary>
	/// Verifies that a cleanup that fails never replaces the failure that caused it: the caller sees the failure of the copy, or the cancellation.
	/// </summary>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TransferAsync_LinuxPutWhenTheCleanupFails_ReportsTheOriginalFailure(bool cancel)
	{
		// Arrange
		LinuxFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		PartialToLinux(device, provider, async token =>
		{
			if (cancel)
			{
				await cancellation.CancelAsync();
				token.ThrowIfCancellationRequested();
			}

			throw new DeviceFileTransferException("The SCP upload failed.");
		});
		CleanupProbeCommandSet platform = new(LinuxShell.CommandSet(), static _ => throw new InvalidOperationException("The delete failed."));
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		Exception? exception = await Record.ExceptionAsync(() => RunWithCommandSetAsync(session, provider, platform, Put(FINAL), NewEnvironment(), cancellation.Token));

		// Assert
		if (cancel)
		{
			Assert.IsAssignableFrom<OperationCanceledException>(exception);
		}
		else
		{
			Assert.Equal("The SCP upload failed.", Assert.IsType<DeviceFileTransferException>(exception).Message);
		}
	}

	/// <summary>
	/// Verifies that a cleanup that never returns is given up after its own time limit, and the original failure is reported.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutWhenTheCleanupHangs_GivesUpAfterTheCleanupTimeout()
	{
		// Arrange
		ManualTimeProvider clock = new();
		LinuxFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		PartialToLinux(device, provider, Drop);
		CleanupProbeCommandSet platform = new(LinuxShell.CommandSet(), static token => Task.Delay(Timeout.Infinite, token));
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		Task<FileTransferResult> transfer = RunWithCommandSetAsync(session, provider, platform, Put(FINAL), NewEnvironment(clock), Ct);
		await clock.AdvanceUntilCompletedAsync(transfer, TimeSpan.FromSeconds(30), maxSteps: 1_000);
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => transfer);

		// Assert
		Assert.Equal("The SCP upload failed.", exception.Message);
	}

	/// <summary>
	/// Verifies that a path with a backslash is refused before anything is sent to the device, for an upload and for a download: the path reaches the <c>scp</c> command line with the
	/// backslash inside single quotes, which fish reads as an escape, so the copy could name another file than the one that was checked.
	/// </summary>
	[Theory]
	[InlineData(FileTransferDirection.Put)]
	[InlineData(FileTransferDirection.Get)]
	public async Task TransferAsync_LinuxWithABackslashInThePath_IsRefusedBeforeAnythingIsSent(FileTransferDirection direction)
	{
		// Arrange
		// A real root: without one a download is refused for that reason, which would hide the check under test.
		using TempDirectory root = new();
		LinuxFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		FileTransferRequest request = direction == FileTransferDirection.Put
			? Put("/var/tmp/back\\slash.bin")
			: new FileTransferRequest { Direction = FileTransferDirection.Get, RemotePath = "/var/tmp/back\\slash.bin", LocalPath = "back.bin" };
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, request, root.Path, NewEnvironment(), Ct));

		// Assert
		Assert.Contains("backslash", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("slash.bin", exception.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commands);
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that a staged path with a backslash is refused before the staging directory is created or anything is copied, even when the destination has none: the staged path reaches the
	/// <c>scp</c> command line the same way the destination does, so it is checked on its own.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutWhenTheStagedPathHasABackslash_IsRefusedBeforeAnythingIsStaged()
	{
		// Arrange
		LinuxFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		CleanupProbeCommandSet platform = new(LinuxShell.CommandSet(), static _ => Task.CompletedTask, static (_, _) => "/var/tmp/.nettiller-t0k.part/back\\slash");
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunWithCommandSetAsync(session, provider, platform, Put(FINAL), NewEnvironment(), Ct));

		// Assert
		Assert.Contains("backslash", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(FINAL, exception.Message, StringComparison.Ordinal);
		Assert.Empty(provider.Calls);
		Assert.Empty(device.Directories);
		Assert.Empty(device.Files);
		Assert.DoesNotContain(device.Commands, static command => command.Contains("mkdir", StringComparison.Ordinal) || command.Contains("slash", StringComparison.Ordinal));
	}

	#endregion

	#region What a failure says once the device was changed

	/// <summary>
	/// Verifies that a move of the staged file that times out is not retriable: the move may have replaced the destination.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public Task Upload_WhenTheMoveOfTheStagedFileTimesOut_IsNotRetriable() => AssertSilentLinuxCommandAsync("mv -f", retriable: false);

	/// <summary>
	/// Verifies that the creation of the staging directory that times out is not retriable: the directory may exist.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public Task Upload_WhenCreatingTheStagingDirectoryTimesOut_IsNotRetriable() => AssertSilentLinuxCommandAsync("mkdir -m 700", retriable: false);

	/// <summary>
	/// Verifies that a check of the upload that only reads, and times out, stays retriable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public Task Upload_WhenAReadOnlyCheckTimesOut_StaysRetriable() => AssertSilentLinuxCommandAsync("sha256sum < ", retriable: true);

	/// <summary>
	/// Verifies that the delete of the cleanup counts as sent to the device, and that its failure still does not replace the failure of the transfer.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Upload_WhenTheCleanupDeletesTheFile_ItsCommandCountsAsAChange()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		PartialToIos(device, provider, Drop);
		await using DeviceSession session = await OpenIosAsync(device);
		Assert.False(session.HasSentChanges);

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => TransferAsync(session, provider, Put("flash:/image.bin"), NewEnvironment(), Ct));

		// Assert
		Assert.Equal("The SCP upload failed.", failure.Message);
		Assert.Equal("delete /force flash:/image.bin", device.Commands[^1]);
		Assert.True(session.HasSentChanges);
	}

	/// <summary>
	/// Verifies that an upload that is refused after checks that only read has sent nothing that counts.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Upload_WhenItEndsAfterChecksThatOnlyRead_CountsNothingAsSent()
	{
		// Arrange
		IosFileDevice device = new();
		device.Files["image.bin"] = _old;
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		await Assert.ThrowsAsync<DeviceFileTransferException>(() => TransferAsync(session, provider, Put("flash:/image.bin"), NewEnvironment(), Ct));

		// Assert
		Assert.NotEmpty(device.Commands);
		Assert.False(session.HasSentChanges);
	}

	// A command that holds the fragment is echoed and never answered.
	private async Task AssertSilentLinuxCommandAsync(string fragment, bool retriable)
	{
		// Arrange
		LinuxFileDevice device = new();
		device.Files[FINAL] = _old;
		ScriptedFileTransferProvider provider = new() { OnUploaded = device.Receive };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		transport.Responder = data => data.Contains(fragment, StringComparison.Ordinal) ? [new ScriptChunk(data.TrimEnd('\n') + "\r\n")] : inner(data);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => TransferAsync(session, provider, Put(FINAL, overwrite: true), NewEnvironment(), Ct));

		// Assert
		DeviceReadTimeoutException timedOut = Assert.IsType<DeviceReadTimeoutException>(failure);
		Assert.Equal(retriable, timedOut.IsRetriable);
	}

	#endregion

	#region Cisco IOS: direct upload

	/// <summary>
	/// Verifies that a successful IOS upload is not followed by a delete.
	/// </summary>
	[Fact]
	public async Task TransferAsync_IosPutNewFile_SendsNoDelete()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = (remotePath, content) => device.Files[remotePath["flash:/".Length..]] = content
		};
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		FileTransferResult result = await TransferAsync(session, provider, Put("flash:/image.bin"), NewEnvironment(), Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(_new, device.Files["image.bin"]);
		Assert.DoesNotContain(device.Commands, static command => command.StartsWith("delete", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the partial file a failed IOS upload leaves at a destination that did not exist is deleted, so that a retry is not refused as "already exists".
	/// </summary>
	[Fact]
	public async Task TransferAsync_IosPutNewFileWhenTheCopyFailsMidway_DeletesThePartialFile()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		PartialToIos(device, provider, Drop);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		await Assert.ThrowsAsync<DeviceFileTransferException>(() => TransferAsync(session, provider, Put("flash:/image.bin"), NewEnvironment(), Ct));

		// Assert
		Assert.Empty(device.Files);
		Assert.Equal("delete /force flash:/image.bin", device.Commands[^1]);
	}

	/// <summary>
	/// Verifies that a cancelled IOS upload deletes the partial file it created, although the token of the transfer is already cancelled.
	/// </summary>
	[Fact]
	public async Task TransferAsync_IosPutNewFileWhenCancelled_DeletesThePartialFile()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		PartialToIos(device, provider, async token =>
		{
			await cancellation.CancelAsync();
			token.ThrowIfCancellationRequested();
		});
		await using DeviceSession session = await OpenIosAsync(device);

		// Act & Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TransferAsync(session, provider, Put("flash:/image.bin"), NewEnvironment(), cancellation.Token));
		Assert.Empty(device.Files);
		Assert.Equal("delete /force flash:/image.bin", device.Commands[^1]);
	}

	/// <summary>
	/// Verifies that an IOS file that does not match the source is deleted when the destination did not exist.
	/// </summary>
	[Fact]
	public async Task TransferAsync_IosPutNewFileWithMismatchingHash_DeletesTheUnverifiedFile()
	{
		// Arrange
		IosFileDevice device = new();
		device.HashOverrides["image.bin"] = _wrongMd5;
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = (remotePath, content) => device.Files[remotePath["flash:/".Length..]] = content
		};
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => TransferAsync(session, provider, Put("flash:/image.bin"), NewEnvironment(), Ct));

		// Assert
		Assert.Contains("does not match", exception.Message, StringComparison.Ordinal);
		Assert.Empty(device.Files);
		Assert.Equal("delete /force flash:/image.bin", device.Commands[^1]);
	}

	/// <summary>
	/// Verifies that an IOS upload over an existing file is never followed by a delete: SCP replaces the file in place, and the transfer cannot tell whether the
	/// device wrote it, so it does not remove a file that may still be the previous one.
	/// </summary>
	[Fact]
	public async Task TransferAsync_IosPutOverAnExistingFileWhenTheCopyFailsMidway_DoesNotDeleteIt()
	{
		// Arrange
		IosFileDevice device = new();
		device.Files["image.bin"] = _old;
		ScriptedFileTransferProvider provider = new();
		PartialToIos(device, provider, Drop);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		await Assert.ThrowsAsync<DeviceFileTransferException>(() => TransferAsync(session, provider, Put("flash:/image.bin", overwrite: true), NewEnvironment(), Ct));

		// Assert
		Assert.True(device.Files.ContainsKey("image.bin"));
		Assert.DoesNotContain(device.Commands, static command => command.StartsWith("delete", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a file channel that cannot be opened for a destination that did not exist is followed by a delete of that destination: the transfer cannot tell whether the device
	/// created a partial file before the channel failed, and the destination was empty, so nothing else can be lost.
	/// </summary>
	[Fact]
	public async Task TransferAsync_IosPutNewFileWhenTheFileChannelFails_DeletesWhatItMayHaveLeft()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new() { Failure = new DeviceConnectionException("The file channel failed.") };
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		await Assert.ThrowsAsync<DeviceConnectionException>(() => TransferAsync(session, provider, Put("flash:/image.bin"), NewEnvironment(), Ct));

		// Assert
		Assert.Equal("delete /force flash:/image.bin", device.Commands[^1]);
	}

	#endregion

	/// <summary>A platform that forwards to another one and replaces the delete, to probe how the service treats a cleanup that fails or hangs, and optionally the staged path, to probe how the service treats a path it did not build.</summary>
	private sealed class CleanupProbeCommandSet(FileTransferCommandSet inner, Func<CancellationToken, Task> onDelete, Func<string, string, string>? stagingPath = null) : FileTransferCommandSet
	{
		public override string Name => inner.Name;

		public override FileHashAlgorithm HashAlgorithm => inner.HashAlgorithm;

		public override string? DefaultFileSystem => inner.DefaultFileSystem;

		public override TimeSpan HashTimeout => inner.HashTimeout;

		public override bool StagesUploads => inner.StagesUploads;

		public override void ValidateFileSystem(string fileSystem) => inner.ValidateFileSystem(fileSystem);

		public override void ValidateRemotePath(string remotePath) => inner.ValidateRemotePath(remotePath);

		public override void ValidateChannelPath(string fullPath) => inner.ValidateChannelPath(fullPath);

		public override RemoteLocation Split(string remotePath) => inner.Split(remotePath);

		public override string Join(string fileSystem, string path) => inner.Join(fileSystem, path);

		public override Task<string> DetectFileSystemAsync(DeviceSession session, CancellationToken cancellationToken) => inner.DetectFileSystemAsync(session, cancellationToken);

		public override Task<bool> FileExistsAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken) => inner.FileExistsAsync(session, fullPath, cancellationToken);

		public override Task<long> GetFileSizeAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken) => inner.GetFileSizeAsync(session, fullPath, cancellationToken);

		public override Task<long> GetFreeSpaceAsync(DeviceSession session, string fileSystem, string fullPath, CancellationToken cancellationToken) => inner.GetFreeSpaceAsync(session, fileSystem, fullPath, cancellationToken);

		public override Task<string> GetRemoteHashAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken) => inner.GetRemoteHashAsync(session, fullPath, cancellationToken);

		public override string GetStagingPath(string path, string token) => stagingPath is null ? inner.GetStagingPath(path, token) : stagingPath(path, token);

		public override Task PrepareStagingAsync(DeviceSession session, string stagedFullPath, CancellationToken cancellationToken) => inner.PrepareStagingAsync(session, stagedFullPath, cancellationToken);

		public override Task<StagedFilePermissions> CommitStagedFileAsync(DeviceSession session, string stagedFullPath, string fullPath, CancellationToken cancellationToken) => inner.CommitStagedFileAsync(session, stagedFullPath, fullPath, cancellationToken);

		public override Task DeleteStagedFileAsync(DeviceSession session, string stagedFullPath, CancellationToken cancellationToken) => onDelete(cancellationToken);

		public override Task DeleteFileAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken) => onDelete(cancellationToken);
	}
}

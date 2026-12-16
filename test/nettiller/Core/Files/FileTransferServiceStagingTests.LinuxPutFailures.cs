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
}

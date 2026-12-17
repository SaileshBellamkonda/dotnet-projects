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
public sealed partial class FileTransferServiceStagingTests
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

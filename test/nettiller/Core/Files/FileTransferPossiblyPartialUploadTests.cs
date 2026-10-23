// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Core.Files.FileTransferRig;

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Tests that a failed upload to a platform that does not stage uploads (Cisco IOS) over a file that was already there says so: the file at the destination may be incomplete or replaced, and the
/// transfer cannot tell which. The cases where the transfer knows its own state (a destination that did not exist, a staged upload) keep the failure as it was.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileTransferPossiblyPartialUploadTests
{
	private const string POSSIBLY_PARTIAL_TEXT = "the file at the destination may be incomplete or replaced";

	private static readonly string _wrongMd5 = new('0', 32);

	private static readonly byte[] _old = Encoding.ASCII.GetBytes("previous archive");

	private static readonly byte[] _new = Encoding.ASCII.GetBytes("new archive bytes");

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static FileTransferRequest Put(bool overwrite) =>
		new()
		{
			Direction = FileTransferDirection.Put,
			RemotePath = "flash:/image.bin",
			Content = _new,
			Overwrite = overwrite,
			VerifyHash = true,
		};

	private static Task<FileTransferResult> TransferAsync(DeviceSession session, ScriptedFileTransferProvider provider, FileTransferRequest request) =>
		RunAsync(session, provider, request, null, NewEnvironment(), Ct);

	private static void PartialToIos(IosFileDevice device, ScriptedFileTransferProvider provider, Func<CancellationToken, Task> afterPartial)
	{
		provider.OnPartialUpload = (remotePath, partial) => device.Files[remotePath["flash:/".Length..]] = partial;
		provider.AfterPartialUpload = afterPartial;
	}

	private static Task Drop(CancellationToken token) => throw new DeviceFileTransferException("The SCP upload failed.");

	private async Task<DeviceSession> OpenIosAsync(IosFileDevice device) =>
		await TestSessions.OpenAsync("cisco_ios", device.Attach(_time), _time);

	/// <summary>
	/// Verifies that a copy that fails midway over an existing file fails with a message that says the destination may be incomplete or replaced, keeps the original failure as the inner exception, leaves
	/// the file alone, deletes nothing, and keeps the failure kind and the unknown state impact.
	/// </summary>
	[Fact]
	public async Task TransferAsync_IosPutOverAnExistingFileWhenTheCopyFailsMidway_SaysTheDestinationMayBePartial()
	{
		// Arrange
		IosFileDevice device = new();
		device.Files["image.bin"] = _old;
		ScriptedFileTransferProvider provider = new();
		PartialToIos(device, provider, Drop);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => TransferAsync(session, provider, Put(overwrite: true)));

		// Assert
		Assert.Contains(POSSIBLY_PARTIAL_TEXT, exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("image.bin", exception.Message, StringComparison.Ordinal);
		DeviceFileTransferException inner = Assert.IsType<DeviceFileTransferException>(exception.InnerException);
		Assert.Equal("The SCP upload failed.", inner.Message);
		Assert.True(device.Files.ContainsKey("image.bin"));
		Assert.DoesNotContain(device.Commands, static command => command.StartsWith("delete", StringComparison.Ordinal));
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, exception.FailureKind);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
	}

	/// <summary>
	/// Verifies that a file that does not match the source after it replaced an existing file fails with the same message, keeps the mismatch as the inner exception, and does not delete the file.
	/// </summary>
	[Fact]
	public async Task TransferAsync_IosPutOverAnExistingFileWithMismatchingHash_SaysTheDestinationMayBePartial()
	{
		// Arrange
		IosFileDevice device = new();
		device.Files["image.bin"] = _old;
		device.HashOverrides["image.bin"] = _wrongMd5;
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = (remotePath, content) => device.Files[remotePath["flash:/".Length..]] = content
		};
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => TransferAsync(session, provider, Put(overwrite: true)));

		// Assert
		Assert.Contains(POSSIBLY_PARTIAL_TEXT, exception.Message, StringComparison.Ordinal);
		DeviceFileTransferException inner = Assert.IsType<DeviceFileTransferException>(exception.InnerException);
		Assert.Contains("does not match", inner.Message, StringComparison.Ordinal);
		Assert.True(device.Files.ContainsKey("image.bin"));
		Assert.DoesNotContain(device.Commands, static command => command.StartsWith("delete", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a failed upload to a destination that did not exist keeps its own failure: the transfer knows the state, because it deletes what it may have left.
	/// </summary>
	[Fact]
	public async Task TransferAsync_IosPutNewFileWhenTheCopyFailsMidway_KeepsTheOriginalFailure()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		PartialToIos(device, provider, Drop);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => TransferAsync(session, provider, Put(overwrite: false)));

		// Assert
		Assert.Equal("The SCP upload failed.", exception.Message);
		Assert.Null(exception.InnerException);
		Assert.Empty(device.Files);
		Assert.Equal("delete /force flash:/image.bin", device.Commands[^1]);
	}

	/// <summary>
	/// Verifies that a failure of the connection over an existing file keeps its connection type, so it is still retried and classified as a connection failure.
	/// </summary>
	[Fact]
	public async Task TransferAsync_IosPutOverAnExistingFileWhenTheFileChannelFails_KeepsTheConnectionFailure()
	{
		// Arrange
		IosFileDevice device = new();
		device.Files["image.bin"] = _old;
		ScriptedFileTransferProvider provider = new() { Failure = new DeviceConnectionException("The file channel failed.") };
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		DeviceConnectionException exception = await Assert.ThrowsAsync<DeviceConnectionException>(() => TransferAsync(session, provider, Put(overwrite: true)));

		// Assert
		Assert.Equal("The file channel failed.", exception.Message);
		Assert.True(device.Files.ContainsKey("image.bin"));
	}

	/// <summary>
	/// Verifies that a failure before the upload starts (the request refuses to replace the existing file) keeps its own message: nothing was written.
	/// </summary>
	[Fact]
	public async Task TransferAsync_IosPutOverAnExistingFileThatMayNotBeReplaced_KeepsTheRefusal()
	{
		// Arrange
		IosFileDevice device = new();
		device.Files["image.bin"] = _old;
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => TransferAsync(session, provider, Put(overwrite: false)));

		// Assert
		Assert.DoesNotContain(POSSIBLY_PARTIAL_TEXT, exception.Message, StringComparison.Ordinal);
		Assert.Empty(provider.Uploads);
	}
}

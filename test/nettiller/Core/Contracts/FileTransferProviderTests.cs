// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the file transfer seam: that a provider moves bytes in both directions, reports only what it can know, and fails with a transfer failure.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FileTransferProviderTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a put moves the bytes of the local stream to the device with the requested permissions and reports the byte count, and that the rest of the result is left to the orchestration.
	/// </summary>
	[Fact]
	public async Task Put_MovesTheBytesAndReportsOnlyTheByteCount()
	{
		// Arrange
		FakeFileTransferProvider provider = new();
		using MemoryStream local = new([1, 2, 3, 4, 5]);

		// Act
		FileTransferResult result = await provider.TransferAsync(FileTransferDirection.Put, "/tmp/a.bin", local, UnixFileMode.UserRead | UnixFileMode.UserWrite, Ct);

		// Assert
		Assert.Equal(5, result.BytesTransferred);
		Assert.Equal([1, 2, 3, 4, 5], provider.Device["/tmp/a.bin"]);
		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, provider.LastCreateMode);
		Assert.Null(result.Sha256);
		Assert.False(result.Verified);
		Assert.False(result.Skipped);
		Assert.Equal(TimeSpan.Zero, result.Duration);
		Assert.Equal("scp", provider.Protocol);
	}

	/// <summary>
	/// Verifies that a get writes the bytes of the device file to the local stream.
	/// </summary>
	[Fact]
	public async Task Get_WritesTheDeviceFileToTheLocalStream()
	{
		// Arrange
		FakeFileTransferProvider provider = new();
		provider.Device["/etc/motd"] = [9, 8, 7];
		using MemoryStream local = new();

		// Act
		FileTransferResult result = await provider.TransferAsync(FileTransferDirection.Get, "/etc/motd", local, cancellationToken: Ct);

		// Assert
		Assert.Equal(3, result.BytesTransferred);
		Assert.Equal([9, 8, 7], local.ToArray());
	}

	/// <summary>
	/// Verifies that a missing file is a transfer failure with a fixed message and a classification, so the orchestration can decide about a retry.
	/// </summary>
	[Fact]
	public async Task Get_OfAMissingFile_ThrowsATransferFailure()
	{
		// Arrange
		FakeFileTransferProvider provider = new();
		using MemoryStream local = new();

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(async () => await provider.TransferAsync(FileTransferDirection.Get, "/nope", local, cancellationToken: Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, exception.FailureKind);
		Assert.DoesNotContain("/nope", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a transfer observes cancellation.
	/// </summary>
	[Fact]
	public async Task Transfer_WithACancelledToken_Throws()
	{
		// Arrange
		FakeFileTransferProvider provider = new();
		using MemoryStream local = new([1]);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act / Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await provider.TransferAsync(FileTransferDirection.Put, "/tmp/a", local, cancellationToken: cancelled.Token));
	}
}

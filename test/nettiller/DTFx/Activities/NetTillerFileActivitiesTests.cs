// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Unit tests for <see cref="NetTillerFileActivities"/> over a <see cref="FakeNetTillerClient"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerFileActivitiesTests
{
	private static async Task<DurableTaskFailureException> ThrowsFailureAsync(Func<Task> action)
		=> await Assert.ThrowsAsync<DurableTaskFailureException>(action).ConfigureAwait(true);

	#region UploadFileV2Async

	/// <summary>
	/// Verifies that a path-based upload maps to a put transfer and the result maps back.
	/// </summary>
	[Fact]
	public async Task UploadFileV2Async_LocalPath_MapsTransferAndResult()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnTransferFile = (_, _) => Task.FromResult(new FileTransferResult { BytesTransferred = 4096, Sha256 = "DEADBEEF", Verified = true, Skipped = true, Duration = TimeSpan.FromSeconds(9) }),
		};
		NetTillerFileActivities activities = TestHarness.Files(client);
		DeviceFileUploadRequestV2 request = new("flash:/image.bin") { LocalPath = "images/image.bin", FileSystem = "flash:", Overwrite = true, VerifyHash = false };

		// Act
		DeviceFileTransferResultV2 result = await activities.UploadFileV2Async(request).ConfigureAwait(true);

		// Assert
		Assert.Equal("flash:/image.bin", result.RemotePath);
		Assert.Equal("images/image.bin", result.LocalPath);
		Assert.Equal(4096, result.ByteCount);
		Assert.Equal("DEADBEEF", result.Sha256);
		Assert.True(result.Verified);
		Assert.True(result.Skipped);
		Assert.Equal(TimeSpan.FromSeconds(9), result.Duration);

		(DeviceTarget target, FileTransferRequest transfer) = Assert.Single(client.Transfers);
		Assert.Equal(TestHarness.HOST, target.Host);
		Assert.Null(target.Credentials);
		Assert.Equal(FileTransferDirection.Put, transfer.Direction);
		Assert.Equal("flash:/image.bin", transfer.RemotePath);
		Assert.Equal("images/image.bin", transfer.LocalPath);
		Assert.Null(transfer.Content);
		Assert.Equal("flash:", transfer.FileSystem);
		Assert.True(transfer.Overwrite);
		Assert.False(transfer.VerifyHash);
	}

	/// <summary>
	/// Verifies that inline content is decoded into the transfer and that no local path is reported.
	/// </summary>
	[Fact]
	public async Task UploadFileV2Async_InlineContent_IsDecoded()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerFileActivities activities = TestHarness.Files(client);
		byte[] content = "hello world"u8.ToArray();

		// Act
		DeviceFileTransferResultV2 result = await activities.UploadFileV2Async(new DeviceFileUploadRequestV2("flash:/motd.txt") { InlineContentBase64 = Convert.ToBase64String(content) }).ConfigureAwait(true);

		// Assert
		FileTransferRequest transfer = Assert.Single(client.Transfers).Request;
		Assert.Null(transfer.LocalPath);
		Assert.Equal(content, transfer.Content!.Value.ToArray());
		Assert.Null(result.LocalPath);
		Assert.True(transfer.VerifyHash);
		Assert.False(transfer.Overwrite);
	}

	/// <summary>
	/// Verifies that an inline upload exactly at the cap is accepted.
	/// </summary>
	[Fact]
	public async Task UploadFileV2Async_InlineAtCap_IsAccepted()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerFileActivities activities = TestHarness.Files(client, TestHarness.ActivityOptions(o => o.MaxInlineTransferBytes = 10));

		// Act
		await activities.UploadFileV2Async(new DeviceFileUploadRequestV2("flash:/a") { InlineContentBase64 = Convert.ToBase64String(new byte[10]) }).ConfigureAwait(true);

		// Assert
		Assert.Equal(10, Assert.Single(client.Transfers).Request.Content!.Value.Length);
	}

	/// <summary>
	/// Verifies that inline content over the cap, an unsupported inline upload, and malformed base64 all fail as unsupported.
	/// </summary>
	[Theory]
	[InlineData(10, 11)]
	[InlineData(10, 5000)]
	[InlineData(0, 1)]
	public async Task UploadFileV2Async_InlineOverCapOrDisabled_FailsUnsupported(int maxBytes, int contentBytes)
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerFileActivities activities = TestHarness.Files(client, TestHarness.ActivityOptions(o => o.MaxInlineTransferBytes = maxBytes));

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.UploadFileV2Async(
			new DeviceFileUploadRequestV2("flash:/a") { InlineContentBase64 = Convert.ToBase64String(new byte[contentBytes]) })).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Transfers);
	}

	/// <summary>
	/// Verifies that malformed base64 fails as unsupported.
	/// </summary>
	[Fact]
	public async Task UploadFileV2Async_InvalidBase64_FailsUnsupported()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerFileActivities activities = TestHarness.Files(client);

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.UploadFileV2Async(new DeviceFileUploadRequestV2("flash:/a") { InlineContentBase64 = "not base64 !!" })).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Unsupported] The inline content is not valid base64.", failure.Message);
		Assert.Empty(client.Transfers);
	}

	/// <summary>
	/// Verifies that exactly one content source is required, and the path arguments are validated.
	/// </summary>
	[Fact]
	public async Task UploadFileV2Async_InvalidRequests_Throw()
	{
		// Arrange
		NetTillerFileActivities activities = TestHarness.Files(new FakeNetTillerClient());

		// Act and Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => activities.UploadFileV2Async(null!)).ConfigureAwait(true);
		DurableTaskFailureException blankRemote = await ThrowsFailureAsync(() => activities.UploadFileV2Async(new DeviceFileUploadRequestV2(" ") { LocalPath = "a" })).ConfigureAwait(true);
		DurableTaskFailureException noSource = await ThrowsFailureAsync(() => activities.UploadFileV2Async(new DeviceFileUploadRequestV2("flash:/a"))).ConfigureAwait(true);
		DurableTaskFailureException bothSources = await ThrowsFailureAsync(() => activities.UploadFileV2Async(new DeviceFileUploadRequestV2("flash:/a") { LocalPath = "a", InlineContentBase64 = "AAAA" })).ConfigureAwait(true);

		// A request that no retry can fix is Unsupported, and names the option only.
		Assert.Equal("[NT:Unsupported] The remote path must not be blank.", blankRemote.Message);
		Assert.Equal("[NT:Unsupported] Exactly one of LocalPath and InlineContentBase64 must be set.", noSource.Message);
		Assert.Equal("[NT:Unsupported] Exactly one of LocalPath and InlineContentBase64 must be set.", bothSources.Message);
		Assert.All((DurableTaskFailureException[])[blankRemote, noSource, bothSources], static failure => Assert.True(NetTillerFailure.IsNonRetriable(failure)));
	}

	/// <summary>
	/// Verifies that a path-based upload leaves the transfer's content absent (<see langword="null"/>), never present and empty,
	/// whatever the other options say: a present, empty content would be an upload of an empty file (an overwrite with it would
	/// truncate the device file) in Core.
	/// </summary>
	/// <param name="overwrite">The overwrite option.</param>
	/// <param name="verifyHash">The hash verification option.</param>
	[Theory]
	[InlineData(false, true)]
	[InlineData(true, true)]
	[InlineData(true, false)]
	public async Task UploadFileV2Async_PathBasedUpload_KeepsTheContentAbsent(bool overwrite, bool verifyHash)
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerFileActivities activities = TestHarness.Files(client);

		// Act
		await activities.UploadFileV2Async(new DeviceFileUploadRequestV2("flash:/a") { LocalPath = "images/a.bin", Overwrite = overwrite, VerifyHash = verifyHash }).ConfigureAwait(true);

		// Assert
		FileTransferRequest transfer = Assert.Single(client.Transfers).Request;
		Assert.False(transfer.Content.HasValue);
		Assert.Null(transfer.Content);
		Assert.Equal("images/a.bin", transfer.LocalPath);
		Assert.Equal(overwrite, transfer.Overwrite);
	}

	/// <summary>
	/// Verifies that an overwriting upload with neither a local path nor inline content is rejected before any transfer, so a missing source can never replace a device file with an empty one.
	/// </summary>
	/// <param name="localPath">A blank local path, or <see langword="null"/>.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public async Task UploadFileV2Async_OverwriteWithNeitherSource_ThrowsAndTransfersNothing(string? localPath)
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerFileActivities activities = TestHarness.Files(client);

		// Act and Assert
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.UploadFileV2Async(new DeviceFileUploadRequestV2("flash:/a") { LocalPath = localPath, Overwrite = true })).ConfigureAwait(true);
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Transfers);
	}

	/// <summary>
	/// Verifies that an explicitly empty inline content (an empty base64 string) is a present, empty content, that is, a deliberate upload of an empty file, and that a blank local path next to it is dropped rather than passed on.
	/// </summary>
	[Fact]
	public async Task UploadFileV2Async_EmptyInlineContent_IsAnExplicitEmptyUpload()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerFileActivities activities = TestHarness.Files(client);

		// Act
		await activities.UploadFileV2Async(new DeviceFileUploadRequestV2("flash:/empty.txt") { InlineContentBase64 = string.Empty, LocalPath = " " }).ConfigureAwait(true);

		// Assert
		FileTransferRequest transfer = Assert.Single(client.Transfers).Request;
		Assert.True(transfer.Content.HasValue);
		Assert.Equal(0, transfer.Content.Value.Length);
		Assert.Null(transfer.LocalPath);
	}

	#endregion

	#region DownloadFileV2Async

	/// <summary>
	/// Verifies that a download maps to a get transfer to the local path.
	/// </summary>
	[Fact]
	public async Task DownloadFileV2Async_MapsTransferAndResult()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnTransferFile = (_, _) => Task.FromResult(new FileTransferResult { BytesTransferred = 12, Sha256 = "ABCD" }) };
		NetTillerFileActivities activities = TestHarness.Files(client);

		// Act
		DeviceFileTransferResultV2 result = await activities.DownloadFileV2Async(
			new DeviceFileDownloadRequestV2("flash:/crash.log", "logs/crash.log", new DeviceConnectionOverrideV2("sw3")) { FileSystem = "flash:", Overwrite = true, VerifyHash = false }).ConfigureAwait(true);

		// Assert
		Assert.Equal("logs/crash.log", result.LocalPath);
		Assert.Equal(12, result.ByteCount);
		Assert.Equal("ABCD", result.Sha256);
		(DeviceTarget target, FileTransferRequest transfer) = Assert.Single(client.Transfers);
		Assert.Equal("sw3", target.Host);
		Assert.Equal(FileTransferDirection.Get, transfer.Direction);
		Assert.Equal("flash:/crash.log", transfer.RemotePath);
		Assert.Equal("logs/crash.log", transfer.LocalPath);
		Assert.Equal("flash:", transfer.FileSystem);
		Assert.True(transfer.Overwrite);
		Assert.False(transfer.VerifyHash);
	}

	/// <summary>
	/// Verifies the argument guards and that a disabled override fails before any transfer.
	/// </summary>
	[Fact]
	public async Task DownloadFileV2Async_InvalidRequests_Fail()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerFileActivities activities = TestHarness.Files(client, TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = false));

		// Act and Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => activities.DownloadFileV2Async(null!)).ConfigureAwait(true);
		DurableTaskFailureException blankRemote = await ThrowsFailureAsync(() => activities.DownloadFileV2Async(new DeviceFileDownloadRequestV2(" ", "a"))).ConfigureAwait(true);
		DurableTaskFailureException blankLocal = await ThrowsFailureAsync(() => activities.DownloadFileV2Async(new DeviceFileDownloadRequestV2("a", " "))).ConfigureAwait(true);
		Assert.Equal("[NT:Unsupported] The remote path must not be blank.", blankRemote.Message);
		Assert.Equal("[NT:Unsupported] The local path must not be blank.", blankLocal.Message);
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.DownloadFileV2Async(new DeviceFileDownloadRequestV2("a", "b", new DeviceConnectionOverrideV2("other")))).ConfigureAwait(true);
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Transfers);
	}

	/// <summary>
	/// Verifies that a download never carries content: it is a get transfer with a local path only.
	/// </summary>
	[Fact]
	public async Task DownloadFileV2Async_NeverSetsContent()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerFileActivities activities = TestHarness.Files(client);

		// Act
		await activities.DownloadFileV2Async(new DeviceFileDownloadRequestV2("flash:/a", "backups/a.bin") { Overwrite = true }).ConfigureAwait(true);

		// Assert
		FileTransferRequest transfer = Assert.Single(client.Transfers).Request;
		Assert.Equal(FileTransferDirection.Get, transfer.Direction);
		Assert.False(transfer.Content.HasValue);
		Assert.Equal("backups/a.bin", transfer.LocalPath);
	}

	#endregion

	#region Failures

	/// <summary>
	/// Verifies that transfer, local I/O, and access failures are all reported as the retriable transfer failure.
	/// </summary>
	[Theory]
	[InlineData(typeof(DeviceFileTransferException))]
	[InlineData(typeof(IOException))]
	[InlineData(typeof(FileNotFoundException))]
	[InlineData(typeof(UnauthorizedAccessException))]
	public async Task Transfers_FileFailures_BecomeTransferFailed(Type exceptionType)
	{
		// Arrange
		FakeNetTillerClient client = new() { OnTransferFile = (_, _) => throw (Exception)Activator.CreateInstance(exceptionType, "disk problem")! };
		NetTillerFileActivities activities = TestHarness.Files(client);

		// Act
		DurableTaskFailureException upload = await ThrowsFailureAsync(() => activities.UploadFileV2Async(new DeviceFileUploadRequestV2("flash:/a") { LocalPath = "a" })).ConfigureAwait(true);
		DurableTaskFailureException download = await ThrowsFailureAsync(() => activities.DownloadFileV2Async(new DeviceFileDownloadRequestV2("flash:/a", "a"))).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:TransferFailed] disk problem", upload.Message);
		Assert.Equal("[NT:TransferFailed] disk problem", download.Message);
		Assert.False(NetTillerFailure.IsNonRetriable(upload));
	}

	/// <summary>
	/// Verifies that connection-level failures keep their own codes.
	/// </summary>
	[Fact]
	public async Task Transfers_AuthFailure_KeepsAuthCode()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnTransferFile = (_, _) => throw new DeviceAuthenticationException("no") };
		NetTillerFileActivities activities = TestHarness.Files(client);

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.DownloadFileV2Async(new DeviceFileDownloadRequestV2("flash:/a", "a"))).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:AuthFailed]", failure.Message, StringComparison.Ordinal);
	}

	#endregion
}

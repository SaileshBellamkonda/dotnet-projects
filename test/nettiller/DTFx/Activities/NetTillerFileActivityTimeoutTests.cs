// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Unit tests of the overall timeout of the file activities: it is never below the Core session-acquire, connection, and file transfer
/// allowances, whatever the (shorter) general activity timeout is, and other activities keep the plain activity timeout.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerFileActivityTimeoutTests
{
	private const string OPERATION = "NetTiller/File/Upload";

	private static NetTillerActivityExecutor Executor(TimeSpan activity, Action<NetTillerOptions>? configure = null, TimeProvider? time = null)
		=> TestHarness.Executor(TestHarness.ActivityOptions(o => o.ActivityTimeout = activity), TestHarness.CoreOptions(configure), time);

	#region FileActivityTimeout

	/// <summary>
	/// Verifies the effective file timeout for a range of settings: the greater of the activity timeout and the wait for a slot plus the
	/// connection plus the transfer plus the bounded close (10 seconds by default) and the cleanup time limit of Core
	/// (<see cref="NetTillerOptions.FileTransferCleanupTimeout"/>, 30 seconds: the numeric rows pin the sum, and the executor reads that value from Core
	/// instead of keeping a copy), counting the slot wait only when it is finite, and never above the timer limit.
	/// </summary>
	/// <param name="activitySeconds">The activity timeout in seconds.</param>
	/// <param name="transferSeconds">The Core file transfer timeout in seconds.</param>
	/// <param name="connectionSeconds">The Core connection timeout in seconds.</param>
	/// <param name="acquireSeconds">The Core session acquire timeout in seconds (-1 = infinite, 0 = do not wait).</param>
	/// <param name="expectedSeconds">The expected effective timeout in seconds.</param>
	[Theory]
	[InlineData(300, 1800, 30, 30, 1900)]
	[InlineData(300, 1800, 30, 0, 1870)]
	[InlineData(300, 1800, 30, -1, 1870)]
	[InlineData(7200, 1800, 30, 30, 7200)]
	[InlineData(300, 60, 30, 30, 300)]
	[InlineData(300, 240, 30, 30, 340)]
	[InlineData(300, 250, 30, 30, 350)]
	public void FileActivityTimeout_IsNeverBelowTheCoreAllowances(int activitySeconds, int transferSeconds, int connectionSeconds, int acquireSeconds, int expectedSeconds)
	{
		// Arrange
		NetTillerActivityExecutor executor = Executor(
			TimeSpan.FromSeconds(activitySeconds),
			o =>
			{
				o.FileTransferTimeout = TimeSpan.FromSeconds(transferSeconds);
				o.ConnectionTimeout = TimeSpan.FromSeconds(connectionSeconds);
				o.SessionAcquireTimeout = acquireSeconds < 0 ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(acquireSeconds);
			});

		// Act
		TimeSpan effective = executor.FileActivityTimeout;

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), effective);
		Assert.True(effective >= executor.Options.ActivityTimeout);
	}

	/// <summary>
	/// Verifies that the defaults (5 minute activity timeout, 30 minute transfer) give a file timeout that covers the transfer.
	/// </summary>
	[Fact]
	public void FileActivityTimeout_WithDefaults_CoversTheDefaultFileTransferTimeout()
	{
		// Arrange
		NetTillerActivityExecutor executor = TestHarness.Executor();

		// Act
		TimeSpan effective = executor.FileActivityTimeout;

		// Assert
		Assert.Equal(TimeSpan.FromMinutes(5), executor.Options.ActivityTimeout);
		Assert.True(effective > executor.CoreOptions.FileTransferTimeout + executor.CoreOptions.ConnectionTimeout);
		Assert.Equal(TimeSpan.FromMinutes(31) + TimeSpan.FromSeconds(40), effective);
	}

	/// <summary>
	/// Verifies that a transfer that hits its own timeout can still report it: the activity timeout also covers the bounded close of the SCP
	/// connection (<see cref="NetTillerOptions.SessionCloseTimeout"/>) and the 30 second cleanup of a partial file, so it does not replace the report.
	/// </summary>
	[Theory]
	[InlineData(10, 1800 + 30 + 30 + 10 + 30)]
	[InlineData(60, 1800 + 30 + 30 + 60 + 30)]
	public void FileActivityTimeout_IncludesTheCloseBoundAndTheCleanupAllowance(int closeSeconds, int expectedSeconds)
	{
		// Arrange
		NetTillerActivityExecutor executor = Executor(
			TimeSpan.FromMinutes(5),
			o =>
			{
				o.FileTransferTimeout = TimeSpan.FromMinutes(30);
				o.SessionCloseTimeout = TimeSpan.FromSeconds(closeSeconds);
			});

		// Act
		TimeSpan effective = executor.FileActivityTimeout;

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), effective);
		Assert.True(effective > executor.CoreOptions.FileTransferTimeout + executor.CoreOptions.ConnectionTimeout + executor.CoreOptions.SessionCloseTimeout);
	}

	/// <summary>
	/// Verifies that the value is clamped to what a timer accepts, so the largest valid Core transfer timeout does not make the
	/// activity fail to start.
	/// </summary>
	[Fact]
	public async Task FileActivityTimeout_WithTheLargestTransferTimeout_IsClampedAndUsable()
	{
		// Arrange
		ManualTimeProvider time = new();
		NetTillerActivityExecutor executor = Executor(TimeSpan.FromMinutes(5), o => o.FileTransferTimeout = TimeSpan.FromMilliseconds(int.MaxValue), time);

		// Act
		TimeSpan effective = executor.FileActivityTimeout;
		int result = await executor.RunAsync(OPERATION, null, _ => Task.FromResult(1), timeout: effective).ConfigureAwait(true);

		// Assert
		Assert.Equal(TimeSpan.FromMilliseconds(int.MaxValue), effective);
		Assert.Equal(1, result);
	}

	#endregion

	#region Timeout override

	/// <summary>
	/// Verifies that a timeout passed to the executor replaces the activity timeout, and that the failure names the limit that applied.
	/// </summary>
	[Fact]
	public async Task RunAsync_WithATimeoutOverride_UsesItInsteadOfTheActivityTimeout()
	{
		// Arrange
		ManualTimeProvider time = new();
		NetTillerActivityExecutor executor = Executor(TimeSpan.FromMinutes(5), time: time);

		// Act
		Task<int> running = executor.RunAsync<int>(OPERATION, null, async token =>
		{
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(true);
			return 0;
		}, timeout: TimeSpan.FromMinutes(40));
		time.Advance(TimeSpan.FromMinutes(6));
		bool doneAfterFiveMinutes = running.IsCompleted;
		time.Advance(TimeSpan.FromMinutes(34));
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => running).ConfigureAwait(true);

		// Assert
		Assert.False(doneAfterFiveMinutes);
		Assert.StartsWith("[NT:Timeout] The activity exceeded its timeout of 00:40:00.", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a timeout with a commit requested is reported as an unknown commit outcome, and only then.
	/// </summary>
	/// <param name="commitRequested">Whether the operation may have sent a commit.</param>
	/// <param name="expectedCode">The expected code.</param>
	[Theory]
	[InlineData(true, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN)]
	[InlineData(false, DeviceErrorCodes.TIMEOUT)]
	public async Task RunAsync_WhenTheTimeoutElapses_ReportsTheCodeThatMatchesTheCommitRequest(bool commitRequested, string expectedCode)
	{
		// Arrange
		ManualTimeProvider time = new();
		NetTillerActivityExecutor executor = Executor(TimeSpan.FromMinutes(1), time: time);

		// Act
		Task<int> running = executor.RunAsync<int>(OPERATION, null, async token =>
		{
			await Task.Delay(Timeout.Infinite, token).ConfigureAwait(true);
			return 0;
		}, commitRequested: commitRequested);
		time.Advance(TimeSpan.FromMinutes(1));
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => running).ConfigureAwait(true);

		// Assert
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(expectedCode, code);
	}

	#endregion

	#region File activities

	/// <summary>
	/// Verifies that an upload is not cut off at the short default activity timeout: it is still running after it, and is then bounded
	/// by the file timeout, with the failure naming the effective limit.
	/// </summary>
	[Fact]
	public async Task UploadFileV2Async_IsNotCutOffAtTheActivityTimeout()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new();
		client.OnTransferFile = async (_, _) =>
		{
			await Task.Delay(Timeout.Infinite, client.LastTransferToken).ConfigureAwait(true);
			return new FileTransferResult();
		};
		NetTillerFileActivities activities = TestHarness.Files(client, TestHarness.ActivityOptions(o => o.ActivityTimeout = TimeSpan.FromMinutes(5)), TestHarness.CoreOptions(), time);

		// Act
		Task<DeviceFileTransferResultV2> running = activities.UploadFileV2Async(new DeviceFileUploadRequestV2("flash:/image.bin") { LocalPath = "image.bin" });
		time.Advance(TimeSpan.FromMinutes(6));
		bool stillRunningAfterActivityTimeout = !running.IsCompleted;
		time.Advance(TimeSpan.FromMinutes(26));
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => running).ConfigureAwait(true);

		// Assert
		Assert.True(stillRunningAfterActivityTimeout);
		Assert.StartsWith("[NT:Timeout] The activity exceeded its timeout of 00:31:40.", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the same for a download, and that a transfer that finishes inside the window succeeds.
	/// </summary>
	[Fact]
	public async Task DownloadFileV2Async_ALongTransfer_CompletesWithinTheFileTimeout()
	{
		// Arrange
		ManualTimeProvider time = new();
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		FakeNetTillerClient client = new()
		{
			OnTransferFile = async (_, _) =>
		{
			await release.Task.ConfigureAwait(true);
			return new FileTransferResult { BytesTransferred = 1024 };
		}
		};
		NetTillerFileActivities activities = TestHarness.Files(client, coreOptions: TestHarness.CoreOptions(), timeProvider: time);

		// Act
		Task<DeviceFileTransferResultV2> running = activities.DownloadFileV2Async(new DeviceFileDownloadRequestV2("flash:/image.bin", "image.bin"));
		time.Advance(TimeSpan.FromMinutes(20));
		bool stillRunning = !running.IsCompleted;
		release.SetResult();
		DeviceFileTransferResultV2 result = await running.ConfigureAwait(true);

		// Assert
		Assert.True(stillRunning);
		Assert.Equal(1024, result.ByteCount);
	}

	#endregion
}

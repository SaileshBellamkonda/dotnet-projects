// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.NetTiller.Core.Telemetry;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core;

public sealed partial class ClientFileTransferTests
{
	#region Two connections (a platform that does not multiplex)

	/// <summary>
	/// Verifies that an upload to an IOS device takes two slots together, runs the commands on its one session, requests the file channel on a second connection that was opened without a shell and
	/// with the same credentials, and releases everything.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_OnIos_TakesTwoSlotsAndAsksTheConnectionWithoutAShellForTheFileChannel()
	{
		// Arrange
		Rig rig = NewRig(options =>
		{
			options.DeviceType = "cisco_ios";
			options.MaxConcurrentSessionsPerDevice = 2;
		});

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("flash:/image.bin", _archive), Ct);

		// Assert
		Assert.True(result.Verified);
		DeviceConnectionOptions session = Assert.Single(rig.Sessions.Connections);
		DeviceConnectionOptions fileConnection = Assert.Single(rig.Sessions.FileConnections);
		Assert.Equal((session.Host, session.Port, session.Username, session.Password, session.DeviceType), (fileConnection.Host, fileConnection.Port, fileConnection.Username, fileConnection.Password, fileConnection.DeviceType));
		Assert.Equal(2, Assert.Single(rig.Leases.Requests).Slots);
		Assert.Equal(_archive, Assert.Single(rig.Ios).Files["image.bin"]);
		Assert.Contains("verify /md5 flash:/image.bin", rig.Ios[0].Commands);
		Assert.Same(Assert.Single(rig.Sessions.FileTransports), Assert.Single(rig.Providers.Asked));
		Assert.Equal(1, rig.Leases.Releases);
		Assert.All(rig.Sessions.Transports, static transport => Assert.True(transport.Disposed));
		Assert.All(rig.Sessions.FileTransports, static transport => Assert.True(transport.Disposed));
		Assert.Equal(["flash:/image.bin"], rig.Channel.Uploads.Select(static upload => upload.RemotePath));
	}

	/// <summary>
	/// Verifies that a session factory that cannot open a connection without a shell (a replacement registered by the application) still gets a transfer: the file channel is requested on a second full
	/// session, and everything is released.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_OnIosWhenTheSessionFactoryHasNoFileConnections_AsksASecondSessionForTheFileChannel()
	{
		// Arrange
		Rig rig = NewRig(
			options =>
			{
				options.DeviceType = "cisco_ios";
				options.MaxConcurrentSessionsPerDevice = 2;
			},
			fileConnections: false);

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("flash:/image.bin", _archive), Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(2, rig.Sessions.Connections.Count);
		Assert.Empty(rig.Sessions.FileConnections);
		Assert.Empty(rig.Ios[1].Commands);
		Assert.Same(rig.Sessions.Transports[1], Assert.Single(rig.Providers.Asked));
		Assert.Equal(1, rig.Leases.Releases);
		Assert.All(rig.Sessions.Transports, static transport => Assert.True(transport.Disposed));
	}

	/// <summary>
	/// Verifies that the fallback to a second full session is not silent: the client says so once, at Warning level, with a fixed message that names neither the device nor a path, however many transfers use it.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_OnIosWhenTheSessionFactoryHasNoFileConnections_WarnsOnceThatASecondFullSessionIsUsed()
	{
		// Arrange
		CapturingLogger logger = new();
		Rig rig = NewRig(
			options =>
			{
				options.DeviceType = "cisco_ios";
				options.MaxConcurrentSessionsPerDevice = 2;
			},
			logger,
			fileConnections: false);

		// Act
		_ = await rig.Client.TransferFileAsync(new DeviceTarget(HOST), UploadUnverified("flash:/one.bin"), Ct);
		_ = await rig.Client.TransferFileAsync(new DeviceTarget(HOST), UploadUnverified("flash:/two.bin"), Ct);

		// Assert
		CapturedLog warning = Assert.Single(logger.Entries, static entry => entry.EventId.Id == FileTransferLog.SECOND_SESSION_FALLBACK);
		Assert.Equal(LogLevel.Warning, warning.Level);
		Assert.Equal(4002, warning.EventId.Id);
		Assert.Equal("FileSecondSessionFallback", warning.EventId.Name);
		Assert.Contains("second full session", warning.Message, StringComparison.Ordinal);
		Assert.Null(warning.Exception);
		Assert.DoesNotContain(HOST, warning.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("bin", warning.Message, StringComparison.Ordinal);
		Assert.Equal(4, rig.Sessions.Connections.Count);
		Assert.Empty(rig.Sessions.FileConnections);
	}

	/// <summary>
	/// Verifies that the note is once per client, not once per process: a second client with the same kind of session factory says it again.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_WhenTwoClientsFallBackToASecondFullSession_EachOfThemWarnsOnce()
	{
		// Arrange
		CapturingLogger logger = new();
		static void Configure(NetTillerOptions options)
		{
			options.DeviceType = "cisco_ios";
			options.MaxConcurrentSessionsPerDevice = 2;
		}

		Rig first = NewRig(Configure, logger, fileConnections: false);
		Rig second = NewRig(Configure, logger, fileConnections: false);

		// Act
		_ = await first.Client.TransferFileAsync(new DeviceTarget(HOST), UploadUnverified("flash:/one.bin"), Ct);
		_ = await second.Client.TransferFileAsync(new DeviceTarget(HOST), UploadUnverified("flash:/one.bin"), Ct);
		_ = await first.Client.TransferFileAsync(new DeviceTarget(HOST), UploadUnverified("flash:/two.bin"), Ct);

		// Assert
		Assert.Equal(2, logger.Entries.Count(static entry => entry.EventId.Id == FileTransferLog.SECOND_SESSION_FALLBACK));
	}

	/// <summary>
	/// Verifies that the note is only about the fallback: a session factory that opens connections without a shell, and a platform that carries the file channel on the connection of its shell, never log it.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios", true)]
	[InlineData("linux", false)]
	public async Task TransferFileAsync_WhenNoSecondFullSessionIsNeeded_LogsNoNoteAboutIt(string deviceType, bool fileConnections)
	{
		// Arrange
		CapturingLogger logger = new();
		Rig rig = NewRig(
			options =>
			{
				options.DeviceType = deviceType;
				options.MaxConcurrentSessionsPerDevice = 2;
			},
			logger,
			fileConnections: fileConnections);
		FileTransferRequest request = deviceType == "linux" ? Upload("/var/tmp/a.bin", _archive) : UploadUnverified("flash:/a.bin");

		// Act
		_ = await rig.Client.TransferFileAsync(new DeviceTarget(HOST), request, Ct);
		_ = await rig.Client.TransferFileAsync(new DeviceTarget(HOST), deviceType == "linux" ? Upload("/var/tmp/b.bin", _archive) : UploadUnverified("flash:/b.bin"), Ct);

		// Assert
		Assert.DoesNotContain(logger.Entries, static entry => entry.EventId.Id == FileTransferLog.SECOND_SESSION_FALLBACK);
		Assert.Equal(fileConnections ? 2 : 0, rig.Sessions.FileConnections.Count);
	}

	/// <summary>
	/// Verifies that with a limit of one session per device the transfer still runs, with the one slot there is, and says so once at debug level.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_OnIosWithALimitOfOne_RunsWithTheOneSlotAndLogsAtDebugLevel()
	{
		// Arrange
		CapturingLogger logger = new();
		Rig rig = NewRig(
			options =>
			{
				options.DeviceType = "cisco_ios";
				options.MaxConcurrentSessionsPerDevice = 1;
			},
			logger);

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("flash:/image.bin", _archive), Ct);

		// Assert
		Assert.True(result.Verified);
		CapturedLog note = Assert.Single(logger.Entries, static entry => entry.Message.Contains("second connection is not counted", StringComparison.Ordinal));
		Assert.Equal(LogLevel.Debug, note.Level);
		Assert.Contains("MaxConcurrentSessionsPerDevice is 1", note.Message, StringComparison.Ordinal);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that with room for both connections nothing is logged about the second one, and that a multiplexing platform never mentions it.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios", 2)]
	[InlineData("linux", 1)]
	public async Task TransferFileAsync_WithRoomForItsConnections_LogsNoNoteAboutTheSecondConnection(string deviceType, int limit)
	{
		// Arrange
		CapturingLogger logger = new();
		Rig rig = NewRig(
			options =>
			{
				options.DeviceType = deviceType;
				options.MaxConcurrentSessionsPerDevice = limit;
			},
			logger);
		FileTransferRequest request = deviceType == "linux" ? Upload("/var/tmp/a.bin", _archive) : Upload("flash:/a.bin", _archive);

		// Act
		_ = await rig.Client.TransferFileAsync(new DeviceTarget(HOST), request, Ct);

		// Assert
		Assert.DoesNotContain(logger.Entries, static entry => entry.Message.Contains("not counted", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a transfer on a limit of three leaves one slot to another operation on the same device while it runs, and that a transfer on a limit of two holds both.
	/// </summary>
	[Theory]
	[InlineData(3, true)]
	[InlineData(2, false)]
	public async Task TransferFileAsync_OnIos_HoldsTwoSlotsWhileItRuns(int limit, bool otherOperationFits)
	{
		// Arrange
		Rig rig = NewRig(options =>
		{
			options.DeviceType = "cisco_ios";
			options.MaxConcurrentSessionsPerDevice = limit;
		});
		(Task reached, TaskCompletionSource release) = rig.BlockTheCopy();
		Task<FileTransferResult> transfer = rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("flash:/image.bin", _archive), Ct);
		await reached.WaitAsync(Ct);

		// Act
		Task<string> other = rig.Client.ExecuteAsync(new DeviceTarget(HOST), static (session, token) => Task.FromResult(session.DeviceType), Ct);
		Exception? busy = otherOperationFits ? null : await Record.ExceptionAsync(() => other);
		if (otherOperationFits)
		{
			Assert.Equal("cisco_ios", await other);
		}

		release.SetResult();
		_ = await transfer;

		// Assert
		if (!otherOperationFits)
		{
			Assert.IsType<DeviceBusyException>(busy);
		}

		Assert.Equal(rig.Leases.Requests.Count - (otherOperationFits ? 0 : 1), rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that a transfer that cannot get both slots in time fails busy and leaves nothing open, and that the holder of the slots is not disturbed.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_WhileAnotherTransferHoldsBothSlots_FailsBusyWhenTheAcquireTimeoutElapses()
	{
		// Arrange
		Rig rig = NewRig(options =>
		{
			options.DeviceType = "cisco_ios";
			options.MaxConcurrentSessionsPerDevice = 2;
			options.SessionAcquireTimeout = TimeSpan.FromSeconds(5);

			// The fake clock may run ahead of the call that waits (the first use of the coordinator compiles code while the clock advances); the time limit of the first transfer must not be in reach.
			options.FileTransferTimeout = TimeSpan.FromDays(7);
		});
		(Task reached, TaskCompletionSource release) = rig.BlockTheCopy();
		Task<FileTransferResult> first = rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("flash:/first.bin", _archive), Ct);
		await reached.WaitAsync(Ct);
		int connections = rig.Sessions.Connections.Count;

		// Act
		Task<FileTransferResult> second = rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("flash:/second.bin", _archive), Ct);
		await rig.Time.AdvanceUntilCompletedAsync(second, TimeSpan.FromSeconds(1));
		_ = await Assert.ThrowsAsync<DeviceBusyException>(() => second);
		release.SetResult();
		FileTransferResult firstResult = await first;

		// Assert
		Assert.True(firstResult.Verified);
		Assert.Equal(connections, rig.Sessions.Connections.Count);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that when the second connection cannot be opened the first session and the slots are released and the failure reaches the caller unchanged.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_WhenTheSecondConnectionFails_ReleasesTheFirstSessionAndTheSlots()
	{
		// Arrange
		Rig rig = NewRig(options =>
		{
			options.DeviceType = "cisco_ios";
			options.MaxConcurrentSessionsPerDevice = 2;
		});
		rig.Sessions.FailFileConnection(new DeviceConnectionException("The second connection failed."));

		// Act
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(() => rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("flash:/image.bin", _archive), Ct));

		// Assert
		Assert.Equal("The second connection failed.", failure.Message);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.True(rig.Sessions.Transports[0].Disposed);
		Assert.Empty(rig.Channel.Calls);
	}

	/// <summary>
	/// Verifies that a caller that cancels during the copy on an IOS device gets the cancellation, and that the session, the connection without a shell and the slots are all released.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_OnIosWhenTheCallerCancels_ClosesBothConnectionsAndReleasesTheSlots()
	{
		// Arrange
		Rig rig = NewRig(options =>
		{
			options.DeviceType = "cisco_ios";
			options.MaxConcurrentSessionsPerDevice = 2;
		});
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		rig.Channel.BeforeTransfer = async token =>
		{
			await cancellation.CancelAsync();
			token.ThrowIfCancellationRequested();
		};

		// Act & Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("flash:/image.bin", _archive), cancellation.Token));
		Assert.Equal(1, rig.Leases.Releases);
		Assert.All(rig.Sessions.Transports, static transport => Assert.True(transport.Disposed));
		Assert.All(rig.Sessions.FileTransports, static transport => Assert.True(transport.Disposed));
		Assert.Single(rig.Sessions.FileTransports);
	}

	/// <summary>
	/// Verifies that when the file channel cannot be opened on the connection without a shell, the failure reaches the caller as it is and both connections and the slots are released.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_OnIosWhenTheFileChannelCannotBeOpened_ClosesBothConnectionsAndReleasesTheSlots()
	{
		// Arrange
		Rig rig = NewRig(options =>
		{
			options.DeviceType = "cisco_ios";
			options.MaxConcurrentSessionsPerDevice = 2;
		});
		rig.Channel.Failure = new DeviceBusyException("No further channel.");

		// Act
		DeviceBusyException failure = await Assert.ThrowsAsync<DeviceBusyException>(() => rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("flash:/image.bin", _archive), Ct));

		// Assert
		Assert.Equal("No further channel.", failure.Message);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.All(rig.Sessions.Transports, static transport => Assert.True(transport.Disposed));
		Assert.All(rig.Sessions.FileTransports, static transport => Assert.True(transport.Disposed));
		Assert.Single(rig.Sessions.FileTransports);
	}

	#endregion
}

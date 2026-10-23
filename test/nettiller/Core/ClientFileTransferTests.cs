// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.NetTiller.Core.Telemetry;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <c>INetTillerClient.TransferFileAsync</c> over scripted devices and a scripted file channel: what the client checks before it connects, how many slots and sessions a transfer takes on a
/// platform that multiplexes and on one that does not, where the file channel is requested, and that the sessions and the slots are released on every path.
/// </summary>
/// <remarks>
/// The mechanics of a transfer (planning, hashing, staging, verification, local path safety) are covered by the tests of the file transfer service; the SCP protocol by the tests of the SSH package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ClientFileTransferTests : IDisposable
{
	private const string HOST = "device.example.com";

	private static readonly byte[] _archive = Encoding.ASCII.GetBytes("archive bytes");

	private readonly List<IDisposable> _disposables = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (IDisposable disposable in _disposables)
		{
			disposable.Dispose();
		}
	}

	private static FileTransferRequest Upload(string remotePath, byte[]? content = null, string? localPath = null, bool overwrite = false) =>
		new() { Direction = FileTransferDirection.Put, RemotePath = remotePath, Content = content is null ? null : (ReadOnlyMemory<byte>?)content, LocalPath = localPath, Overwrite = overwrite };

	private static FileTransferRequest UploadUnverified(string remotePath) =>
		new() { Direction = FileTransferDirection.Put, RemotePath = remotePath, Content = _archive, VerifyHash = false };

	private static FileTransferRequest Download(string remotePath, string localPath) =>
		new() { Direction = FileTransferDirection.Get, RemotePath = remotePath, LocalPath = localPath };

	private static string NewTelemetryHost() => $"telemetry-{Guid.NewGuid():N}.example.com";

	private static void AssertOneFileTransferSpan(SpanCapture spans, string expectedOutcome)
	{
		Activity span = Assert.Single(spans.Spans, static candidate => candidate.OperationName == NetTillerTelemetryNames.SPAN_FILE_TRANSFER);
		Assert.Equal(expectedOutcome, span.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_OUTCOME));
		Assert.Equal("linux", span.GetTagItem(NetTillerTelemetryNames.ATTRIBUTE_DEVICE_TYPE));
		Assert.DoesNotContain(span.TagObjects, static tag => tag.Value is string text && text.Contains("secret-name", StringComparison.Ordinal));
	}

	private Rig NewRig(Action<NetTillerOptions>? configure = null, ILogger? logger = null, bool withChannel = true, IEnumerable<INetTillerOperationFilter>? filters = null, bool fileConnections = true, ISessionWriteGate? writeGate = null)
	{
		Rig rig = new(configure, logger, withChannel, filters, fileConnections, writeGate);
		_disposables.Add(rig);
		return rig;
	}

	#region One connection (a platform that multiplexes)

	/// <summary>
	/// Verifies that an upload to a Linux device takes one slot and one session, requests the file channel of that session, is staged and verified on the device, and releases the session and the slot.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_OnLinux_UsesOneSlotAndOneSessionAndReleasesBoth()
	{
		// Arrange
		Rig rig = NewRig(options => options.Port = 2200);

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(new DeviceTarget(HOST, 2222), Upload("/var/tmp/backup.tgz", _archive), Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.False(result.Skipped);
		Assert.Equal(_archive.Length, result.BytesTransferred);
		Assert.Equal(Convert.ToHexString(SHA256.HashData(_archive)), result.Sha256);
		(string RemotePath, byte[] Content) upload = Assert.Single(rig.Channel.Uploads);
		Assert.StartsWith("/var/tmp/.nettiller-", upload.RemotePath, StringComparison.Ordinal);
		Assert.EndsWith(".part/upload", upload.RemotePath, StringComparison.Ordinal);
		Assert.Equal(_archive, rig.Linux.Files["/var/tmp/backup.tgz"]);
		Assert.Equal([(upload.RemotePath, "/var/tmp/backup.tgz")], rig.Linux.Moves);
		DeviceConnectionOptions connection = Assert.Single(rig.Sessions.Connections);
		Assert.Equal(HOST, connection.Host);
		Assert.Equal(2222, connection.Port);
		DeviceLeaseRequest lease = Assert.Single(rig.Leases.Requests);
		Assert.Equal(1, lease.Slots);
		Assert.Equal(DeviceLeaseFailurePolicy.FailClosed, lease.FailurePolicy);
		Assert.Same(Assert.Single(rig.Sessions.Transports), Assert.Single(rig.Providers.Asked));
		Assert.Equal(1, rig.Leases.Releases);
		Assert.True(rig.Sessions.Transports[0].Disposed);
	}

	/// <summary>
	/// Verifies that an upload under a session write gate that denies everything is refused before anything is opened: the gate is asked once about the request, and nothing is transferred. The commands of a transfer (the checks, the
	/// staging and the final move) stay the engine's own text, so the gate is asked about the request and never about them.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_UnderADenyingWriteGate_RefusesTheUploadAndTheGateIsAskedOnce()
	{
		// Arrange
		DenyingGate gate = new();
		Rig rig = NewRig(writeGate: gate);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("/var/tmp/backup.tgz", _archive), Ct));

		// Assert
		Assert.Contains("reason code: gate.readonly", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(new GatedWrite { Kind = WriteKind.FileTransfer, Text = "Put /var/tmp/backup.tgz" }, Assert.Single(Assert.Single(gate.Requests).Writes));
		Assert.Empty(rig.Sessions.Connections);
		Assert.Empty(rig.Channel.Uploads);
		Assert.Empty(rig.Linux.Files);
	}

	/// <summary>
	/// Verifies that a download is written inside the transfer root and verified.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_Download_WritesInsideTheFileTransferRoot()
	{
		// Arrange
		using TempDirectory root = new();
		Rig rig = NewRig(options => options.FileTransferRoot = root.Path);
		rig.Linux.Files["/srv/backup.tgz"] = _archive;
		rig.Channel.Remote["/srv/backup.tgz"] = _archive;

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(new DeviceTarget(HOST), Download("/srv/backup.tgz", "backup.tgz"), Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(_archive, await File.ReadAllBytesAsync(root.Combine("backup.tgz"), Ct));
		Assert.Equal(["/srv/backup.tgz"], rig.Channel.Downloads);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that the telemetry filter and the registered filters see a transfer as the transfer operation, with the endpoint and without any path.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_RunsThroughTheFilters_AsATransferOperationWithoutAPath()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter filter = new("filter", events);
		Rig rig = NewRig(filters: [filter]);

		// Act
		_ = await rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("/var/tmp/secret-name.bin", _archive), Ct);

		// Assert
		DeviceOperationContext context = Assert.Single(filter.Contexts);
		Assert.Equal(DeviceOperationKind.TransferFile, context.Kind);
		Assert.Equal(HOST, context.Host);
		Assert.Equal("linux", context.DeviceType);
		Assert.DoesNotContain("secret-name", context.ToString(), StringComparison.Ordinal);
		Assert.Equal(["filter:before", "filter:after"], events.Events);
	}

	/// <summary>
	/// Verifies the telemetry of a transfer that succeeds: one span of the file transfer operation, tagged with the outcome <c>success</c> and the device type, and holding no part of the remote path.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_RecordsOneFileTransferSpanWithTheSuccessOutcome_AndWithoutThePath()
	{
		// Arrange
		string host = NewTelemetryHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		Rig rig = NewRig();

		// Act
		_ = await rig.Client.TransferFileAsync(new DeviceTarget(host), Upload("/var/tmp/secret-name.bin", _archive), Ct);

		// Assert
		AssertOneFileTransferSpan(spans, "success");
	}

	/// <summary>
	/// Verifies the telemetry of a transfer that is refused (the destination exists and may not be replaced): one span of the file transfer operation, tagged with the outcome <c>transfer</c>, and holding no part
	/// of the remote path or of the message.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_RecordsOneFileTransferSpanWithTheTransferOutcome_WhenTheDestinationExists()
	{
		// Arrange
		string host = NewTelemetryHost();
		using SpanCapture spans = SpanCapture.ForHost(host);
		Rig rig = NewRig();
		rig.Linux.Files["/var/tmp/secret-name.bin"] = Encoding.ASCII.GetBytes("older");

		// Act
		_ = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Client.TransferFileAsync(new DeviceTarget(host), Upload("/var/tmp/secret-name.bin", _archive), Ct));

		// Assert
		AssertOneFileTransferSpan(spans, "transfer");
	}

	/// <summary>
	/// Verifies that the warning about permissions that could not be copied goes through the logger of the client, once, without a path.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_WhenThePermissionsOfAnOverwrittenFileCannotBeCopied_LogsOneWarningThroughTheClientLogger()
	{
		// Arrange
		CapturingLogger logger = new();
		Rig rig = NewRig(logger: logger);
		rig.Linux.ChmodFails = true;
		rig.Linux.Files["/var/tmp/backup.tgz"] = _archive;
		rig.Linux.Modes["/var/tmp/backup.tgz"] = "600";

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("/var/tmp/backup.tgz", Encoding.ASCII.GetBytes("new bytes"), overwrite: true), Ct);

		// Assert
		Assert.True(result.Verified);
		CapturedLog warning = Assert.Single(logger.Entries, static entry => entry.Level == LogLevel.Warning);
		Assert.Contains("DeviceType=linux", warning.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("backup", logger.AllText, StringComparison.Ordinal);
	}

	#endregion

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

	#region Failures and limits

	/// <summary>
	/// Verifies that the client hands the configured start timeout to the file channel, on a platform that multiplexes (one connection) and on one that does not (a second connection), and 30 seconds when it is not configured.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="seconds">The configured start timeout in seconds, or zero for the default.</param>
	/// <param name="expectedSeconds">The start timeout the file channel is expected to get, in seconds.</param>
	[Theory]
	[InlineData("linux", 45, 45)]
	[InlineData("cisco_ios", 45, 45)]
	[InlineData("linux", 0, 30)]
	[InlineData("cisco_ios", 0, 30)]
	public async Task TransferFileAsync_HandsTheStartTimeoutOfTheOptionsToTheFileChannel(string deviceType, int seconds, int expectedSeconds)
	{
		// Arrange
		Rig rig = NewRig(options =>
		{
			options.DeviceType = deviceType;
			options.MaxConcurrentSessionsPerDevice = 2;
			if (seconds > 0)
			{
				options.FileTransferStartTimeout = TimeSpan.FromSeconds(seconds);
			}
		});

		// Act
		_ = await rig.Client.TransferFileAsync(new DeviceTarget(HOST), deviceType == "linux" ? Upload("/var/tmp/a.bin", _archive) : UploadUnverified("flash:/a.bin"), Ct);

		// Assert
		Assert.Equal([TimeSpan.FromSeconds(expectedSeconds)], rig.Channel.StartTimeouts);
	}

	/// <summary>
	/// Verifies that a transfer that exceeds the configured time limit fails with a transfer exception (not a cancellation), and releases everything.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_WhenTheConfiguredTimeoutElapses_FailsWithATransferExceptionAndReleasesEverything()
	{
		// Arrange
		Rig rig = NewRig(options => options.FileTransferTimeout = TimeSpan.FromMinutes(10));
		rig.Channel.BeforeTransfer = token =>
		{
			rig.Time.Advance(TimeSpan.FromMinutes(11));
			return Task.Delay(Timeout.Infinite, token);
		};

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("/var/tmp/a.bin", _archive), Ct));

		// Assert
		Assert.Contains("time limit", failure.Message, StringComparison.Ordinal);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.True(rig.Sessions.Transports[0].Disposed);
		Assert.Empty(rig.Linux.Files);
	}

	/// <summary>
	/// Verifies that the time limit is the default of thirty minutes when the options do not change it.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_WithTheDefaultOptions_UsesAThirtyMinuteTimeout()
	{
		// Arrange
		Rig rig = NewRig();
		rig.Channel.BeforeTransfer = token =>
		{
			rig.Time.Advance(TimeSpan.FromMinutes(29));
			return Task.CompletedTask;
		};
		FileTransferResult within = await rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("/var/tmp/a.bin", _archive), Ct);
		rig.Channel.BeforeTransfer = token =>
		{
			rig.Time.Advance(TimeSpan.FromMinutes(31));
			return Task.Delay(Timeout.Infinite, token);
		};

		// Act
		_ = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("/var/tmp/b.bin", _archive, overwrite: true), Ct));

		// Assert
		Assert.True(within.Verified);
	}

	/// <summary>
	/// Verifies that a caller that cancels gets the cancellation, and that the staged file is removed and everything released.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_WhenTheCallerCancels_ThrowsOperationCanceledAndReleasesEverything()
	{
		// Arrange
		Rig rig = NewRig();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		rig.Channel.BeforeTransfer = async token =>
		{
			await cancellation.CancelAsync();
			token.ThrowIfCancellationRequested();
		};

		// Act & Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("/var/tmp/a.bin", _archive), cancellation.Token));
		Assert.Equal(1, rig.Leases.Releases);
		Assert.True(rig.Sessions.Transports[0].Disposed);
		Assert.Empty(rig.Linux.Directories);
		Assert.Empty(rig.Linux.Files);
	}

	/// <summary>
	/// Verifies that a connection without a file channel is reported after the connection, and that the session and the slot are released.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_WithoutAFileChannelProvider_ThrowsUnsupportedAndReleasesEverything()
	{
		// Arrange
		Rig rig = NewRig(withChannel: false);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("/var/tmp/a.bin", _archive), Ct));

		// Assert
		Assert.Contains("offers no file channel", failure.Message, StringComparison.Ordinal);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.True(rig.Sessions.Transports[0].Disposed);
	}

	/// <summary>
	/// Verifies that a failure of the file channel reaches the caller as it is and releases everything.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_WhenTheFileChannelCannotBeOpened_ThrowsItAndReleasesEverything()
	{
		// Arrange
		Rig rig = NewRig();
		rig.Channel.Failure = new DeviceBusyException("No further channel.");

		// Act
		DeviceBusyException failure = await Assert.ThrowsAsync<DeviceBusyException>(() => rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("/var/tmp/a.bin", _archive), Ct));

		// Assert
		Assert.Equal("No further channel.", failure.Message);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.True(rig.Sessions.Transports[0].Disposed);
	}

	#endregion

	#region Idle pooled sessions

	/// <summary>
	/// Verifies that a transfer is not refused as busy because an idle pooled session holds the only slot of the device: the transfer asks without waiting, is refused, closes the idle session, and asks again.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_WhenAnIdlePooledSessionHoldsTheOnlySlot_ClosesItAndTransfers()
	{
		// Arrange
		Rig rig = NewRig(options => options.SessionPoolEnabled = true);
		_ = await rig.Client.SendCommandAsync(new DeviceTarget(HOST), "uname -r", cancellationToken: Ct);
		ScriptedDeviceTransport pooled = Assert.Single(rig.Sessions.Transports);
		Assert.False(pooled.Disposed);

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("/var/tmp/backup.tgz", _archive), Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.True(pooled.Disposed);
		Assert.Equal(2, rig.Sessions.Transports.Count);
		Assert.Equal([false, true, false], rig.Leases.Requests.Select(static request => request.IsProbe));
		Assert.Equal(2, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that a transfer that finds a free slot leaves the idle pooled session alone.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_WhenASlotIsFree_LeavesTheIdlePooledSessionAlone()
	{
		// Arrange
		Rig rig = NewRig(options =>
		{
			options.SessionPoolEnabled = true;
			options.MaxConcurrentSessionsPerDevice = 2;
		});
		_ = await rig.Client.SendCommandAsync(new DeviceTarget(HOST), "uname -r", cancellationToken: Ct);
		ScriptedDeviceTransport pooled = Assert.Single(rig.Sessions.Transports);

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("/var/tmp/backup.tgz", _archive), Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.False(pooled.Disposed);
		Assert.Equal([false, true], rig.Leases.Requests.Select(static request => request.IsProbe));
	}

	#endregion

	#region Validation

	/// <summary>
	/// Verifies that a request that can never succeed fails before anything is opened: no credentials looked up, no slot taken, no session.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_WithARequestThatCanNeverSucceed_ThrowsBeforeAnythingIsOpened()
	{
		// Arrange
		Rig rig = NewRig();
		DeviceTarget target = new(HOST);

		// Act & Assert
		_ = await Assert.ThrowsAsync<ArgumentException>(() => rig.Client.TransferFileAsync(target, Upload("/var/tmp/a.bin"), Ct));
		_ = await Assert.ThrowsAsync<ArgumentException>(() => rig.Client.TransferFileAsync(target, Upload("/var/tmp/a.bin", _archive, "a.bin"), Ct));
		_ = await Assert.ThrowsAsync<ArgumentException>(() => rig.Client.TransferFileAsync(target, new FileTransferRequest { Direction = FileTransferDirection.Get, RemotePath = "/var/tmp/a.bin" }, Ct));
		_ = await Assert.ThrowsAsync<ArgumentException>(() => rig.Client.TransferFileAsync(target, Upload(" ", _archive), Ct));
		_ = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Client.TransferFileAsync(target, Upload("/var/tmp/a\nb.bin", _archive), Ct));
		_ = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Client.TransferFileAsync(target, Upload("/var/tmp/a.bin", null, "local.bin"), Ct));
		_ = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Client.TransferFileAsync(target, Download("/var/tmp/a.bin", "local.bin"), Ct));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(new DeviceTarget(HOST, DeviceType: "cisco_xr"), Upload("flash:/a.bin", _archive), Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => rig.Client.TransferFileAsync(null!, Upload("/var/tmp/a.bin", _archive), Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => rig.Client.TransferFileAsync(target, null!, Ct));

		// Assert
		Assert.Empty(rig.Sessions.Connections);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Providers.Asked);
	}

	/// <summary>
	/// Verifies that an upload of explicitly empty content is an upload of an empty file, and that converting a null array gives present and empty content, not absent content.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_UploadOfExplicitlyEmptyContent_UploadsAnEmptyFile()
	{
		// Arrange
		Rig rig = NewRig();

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("/var/tmp/empty.bin", []), Ct);

		// Assert
		Assert.Equal(0, result.BytesTransferred);
		Assert.True(result.Verified);
		Assert.Empty(rig.Linux.Files["/var/tmp/empty.bin"]);
	}

	/// <summary>
	/// Verifies that a token that is cancelled already stops the call before anything is resolved.
	/// </summary>
	[Fact]
	public async Task TransferFileAsync_WithACancelledToken_ThrowsBeforeAnythingIsOpened()
	{
		// Arrange
		Rig rig = NewRig();
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		// Act & Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Client.TransferFileAsync(new DeviceTarget(HOST), Upload("/var/tmp/a.bin", _archive), cancellation.Token));
		Assert.Empty(rig.Sessions.Connections);
	}

	#endregion

	/// <summary>The file channel provider the client is given: it returns one scripted channel and remembers which transport it was asked about.</summary>
	private sealed class FakeFileChannels(ScriptedFileTransferProvider provider) : IDeviceCapabilityProvider<IFileTransferProvider>
	{
		internal List<IDeviceTransport> Asked { get; } = [];

		public ValueTask<IFileTransferProvider?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(context);

			Asked.Add(context.DeviceTransport);
			return ValueTask.FromResult<IFileTransferProvider?>(provider);
		}
	}

	/// <summary>A session write gate that denies every request and records it.</summary>
	private sealed class DenyingGate : ISessionWriteGate
	{
		/// <summary>Gets the requests the gate was asked about, in order.</summary>
		public List<WriteGateRequest> Requests { get; } = [];

		/// <inheritdoc/>
		public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
		{
			Requests.Add(request);
			return ValueTask.FromResult(CommandPolicyDecision.Deny("gate.readonly"));
		}
	}

	private sealed class Rig : IDisposable
	{
		private readonly TelemetryMeterFactory _meters = new();

		private readonly List<IosFileDevice> _ios = [];

		internal Rig(Action<NetTillerOptions>? configure, ILogger? logger, bool withChannel, IEnumerable<INetTillerOperationFilter>? filters, bool fileConnections, ISessionWriteGate? writeGate = null)
		{
			Time = new ManualTimeProvider();
			Options = new NetTillerOptions
			{
				DeviceType = "linux",
				Username = "netops",
				Password = TestSessions.PASSWORD,
				Port = 22,
				MaxConcurrentSessionsPerDevice = 1,
				SessionAcquireTimeout = TimeSpan.Zero,
			};
			configure?.Invoke(Options);

			Linux = new LinuxFileDevice();
			Channel = new ScriptedFileTransferProvider { OnUploaded = OnUploaded };
			Providers = new FakeFileChannels(Channel);
			Sessions = new RecordingSessions(Open);
			Leases = new RecordingLeaseCoordinator(new InProcessDeviceLeaseCoordinator(Time));
			Client = new NetTillerClient(
				Options,
				serviceKey: null,
				AllDrivers.Registry,
				fileConnections ? Sessions : new SessionsWithoutFileConnections(Sessions),
				Leases,
				new NetTillerTelemetry(_meters, Time),
				Time,
				new SignatureDeviceTypeDetector(AllDrivers.Registry, Time),
				HostNormalizer.Instance,
				SingleAttemptConnectRetryPolicy.Instance,
				filters,
				logger,
				outputParser: null,
				credentialProvider: null,
				fileTransferProviders: withChannel ? [Providers] : [],
				transport: TransportDescriptor.ForSshLike(),
				writeGate: writeGate);
		}

		internal ManualTimeProvider Time { get; }

		internal NetTillerOptions Options { get; }

		internal LinuxFileDevice Linux { get; }

		internal List<IosFileDevice> Ios => _ios;

		internal ScriptedFileTransferProvider Channel { get; }

		internal FakeFileChannels Providers { get; }

		internal RecordingSessions Sessions { get; }

		internal RecordingLeaseCoordinator Leases { get; }

		internal NetTillerClient Client { get; }

		/// <summary>Makes the copy wait until the returned source is completed, so a test can look at the slots while the transfer holds them.</summary>
		internal (Task Reached, TaskCompletionSource Release) BlockTheCopy()
		{
			TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
			TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
			Channel.BeforeTransfer = async token =>
			{
				_ = reached.TrySetResult();
				await release.Task.WaitAsync(token);
			};
			return (reached.Task, release);
		}

		public void Dispose() => _meters.Dispose();

		private ScriptedDeviceTransport Open(DeviceConnectionOptions options)
		{
			if (options.DeviceType != "cisco_ios")
			{
				return Linux.Attach(Time);
			}

			IosFileDevice device = new();
			_ios.Add(device);
			return device.Attach(Time);
		}

		private void OnUploaded(string remotePath, byte[] content)
		{
			if (_ios.Count > 0)
			{
				_ios[0].Files[remotePath["flash:/".Length..]] = content;
			}
			else
			{
				Linux.Receive(remotePath, content);
			}
		}
	}

	/// <summary>The scripted session factory, able to open the connection of a file channel without a shell like the default factory does.</summary>
	private sealed class RecordingSessions(Func<DeviceConnectionOptions, ScriptedDeviceTransport> open) : IDeviceSessionFactory, IDeviceFileConnectionFactory
	{
		private readonly FakeDeviceSessionFactory _inner = new(open);

		private readonly List<DeviceConnectionOptions> _fileConnections = [];

		private readonly List<FileOnlyTransport> _fileTransports = [];

		private Exception? _fileFailure;

		internal IReadOnlyList<DeviceConnectionOptions> Connections => _inner.Connections;

		internal IReadOnlyList<ScriptedDeviceTransport> Transports => _inner.Transports;

		internal List<DeviceConnectionOptions> FileConnections => _fileConnections;

		internal IReadOnlyList<FileOnlyTransport> FileTransports => _fileTransports;

		internal void FailFileConnection(Exception failure) => _fileFailure = failure;

		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => _inner.ConnectAsync(options, cancellationToken);

		public Task<DeviceFileConnection> ConnectFileChannelAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			_fileConnections.Add(options);
			if (_fileFailure is not null)
			{
				throw _fileFailure;
			}

			FileOnlyTransport transport = new();
			_fileTransports.Add(transport);
			return Task.FromResult(DeviceFileConnection.ForTransport(transport, options, TransportDescriptor.ForSshLike()));
		}
	}

	/// <summary>A session factory that cannot open a connection without a shell: only the sessions of the wrapped factory.</summary>
	private sealed class SessionsWithoutFileConnections(IDeviceSessionFactory inner) : IDeviceSessionFactory
	{
		public Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default) => inner.ConnectAsync(options, cancellationToken);
	}

	/// <summary>The transport of a connection that has no shell: nothing to read, nothing to write.</summary>
	private sealed class FileOnlyTransport : IDeviceTransport
	{
		public bool Disposed { get; private set; }

		public bool IsAlive => !Disposed;

		public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => throw new InvalidOperationException("A connection without a shell has nothing to write to.");

		public string ReadAvailable() => string.Empty;

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync()
		{
			Disposed = true;
			return ValueTask.CompletedTask;
		}
	}
}

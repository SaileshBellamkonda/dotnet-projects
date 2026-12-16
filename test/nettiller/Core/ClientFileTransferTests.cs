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
public sealed partial class ClientFileTransferTests : IDisposable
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
}

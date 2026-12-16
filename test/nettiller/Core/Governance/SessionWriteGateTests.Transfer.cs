// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.Governance;

/// <content>
/// The transfer of a file: an upload changes the file system of the device, so the client asks the gate once for the whole request (the upload, the move of a staged upload into place and the deletes that clean up) before it takes a
/// lease or opens a connection; a download and the commands of the transfer are never asked about.
/// </content>
public sealed partial class SessionWriteGateTests
{
	private const string LINUX_PATH = "/var/tmp/backup.tgz";

	private const string IOS_PATH = "flash:/image.bin";

	private const string LOCAL_MARKER = "4711";

	private static readonly byte[] _transferred = Encoding.ASCII.GetBytes("archive bytes");

	/// <summary>Gets the platforms an upload is tried on: one that stages the upload and moves it into place, and one that writes it where it belongs.</summary>
	/// <value>The device type and the remote path that suits it.</value>
	public static TheoryData<string, string> UploadPlatforms =>
		new()
		{
			{ "linux", LINUX_PATH },
			{ "cisco_ios", IOS_PATH },
		};

	private static FileTransferRequest UploadOf(string remotePath, bool overwrite = false) => new() { Direction = FileTransferDirection.Put, RemotePath = remotePath, Content = _transferred, Overwrite = overwrite };

	private static AuditOperationFilter AuditOf(RecordingAuditSink sink, ManualTimeProvider time, AuditFailureMode mode = AuditFailureMode.FailOpen) => new([sink], time, TimeSpan.FromSeconds(10), failureMode: mode);

	#region An upload is asked once, before anything is opened

	/// <summary>
	/// Verifies that an upload under a gate that denies everything is refused with the fixed text of a refusal and creates nothing on the way: no lease, no transport, no file channel, no staged file and no change of the
	/// device; and that the gate is asked exactly once.
	/// </summary>
	/// <param name="deviceType">The platform of the device.</param>
	/// <param name="remotePath">A remote path that suits the platform.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(UploadPlatforms))]
	public async Task TransferFileAsync_Upload_UnderADenyingGate_IsRefusedAndOpensNothing(string deviceType, string remotePath)
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		using TransferRig rig = new(deviceType, gate);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, UploadOf(remotePath), Ct));

		// Assert
		Assert.Contains($"reason code: {DENIED_CODE}", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		_ = Assert.Single(gate.Requests);
		Assert.Empty(rig.Sessions.Connections);
		Assert.Empty(rig.Sessions.Transports);
		Assert.Empty(rig.Leases.Requests);
		Assert.Equal(0, rig.Leases.Releases);
		Assert.Empty(rig.Channel.Calls);
		Assert.Empty(rig.Channel.Uploads);
		Assert.Empty(rig.Linux.Files);
		Assert.Empty(rig.Linux.Moves);
		Assert.Empty(rig.Linux.Received);
	}

	/// <summary>
	/// Verifies that a gate which allows an upload is asked exactly once, with the new kind and the direction and the path of the file as the text (these rows carry the whole path in the remote path and name no file system apart from it), before the client has opened a connection or taken a lease, and that the
	/// transfer then runs to its end: on a platform that stages, the move into place is made without a second question, and the commands of the transfer are not asked about.
	/// </summary>
	/// <param name="deviceType">The platform of the device.</param>
	/// <param name="remotePath">A remote path that suits the platform.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(UploadPlatforms))]
	public async Task TransferFileAsync_Upload_UnderAnAllowingGate_IsAskedOnceBeforeAnythingIsOpened(string deviceType, string remotePath)
	{
		// Arrange
		TransferRig? rig = null;
		(int Connections, int Leases) openedWhenAsked = (-1, -1);
		RecordingGate gate = new(
			(_, _) =>
			{
				openedWhenAsked = (rig!.Sessions.Connections.Count, rig.Leases.Requests.Count);
				return ValueTask.FromResult(CommandPolicyDecision.Allow());
			});
		rig = new TransferRig(deviceType, gate);
		using TransferRig scope = rig;

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(Target, UploadOf(remotePath), Ct);

		// Assert
		Assert.True(result.Verified);
		WriteGateRequest request = Assert.Single(gate.Requests);
		Assert.Equal(new GatedWrite { Kind = WriteKind.FileTransfer, Text = $"Put {remotePath}" }, Assert.Single(request.Writes));
		Assert.Equal(deviceType, request.DeviceType);
		PolicyContext operation = Assert.IsType<PolicyContext>(request.Operation);
		Assert.Equal(DeviceOperationKind.TransferFile, operation.Kind);
		Assert.Equal(ClientRig.HOST, operation.Host);
		Assert.Equal((0, 0), openedWhenAsked);
		Assert.True(rig.Sessions.Connections.Count >= 1);
		_ = Assert.Single(rig.Channel.Uploads);
	}

	/// <summary>
	/// Verifies that an upload to a platform that stages it is moved into place under one question: the staged file is moved over the destination, and the gate was asked about the request and about nothing else.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_StagedUpload_MovesTheFileIntoPlaceUnderTheSameQuestion()
	{
		// Arrange
		RecordingGate gate = new();
		using TransferRig rig = new("linux", gate);

		// Act
		_ = await rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), Ct);

		// Assert
		(string staged, string destination) = Assert.Single(rig.Linux.Moves);
		Assert.NotEqual(LINUX_PATH, staged);
		Assert.Equal(LINUX_PATH, destination);
		Assert.Equal(_transferred, rig.Linux.Files[LINUX_PATH]);
		Assert.Equal(new GatedWrite { Kind = WriteKind.FileTransfer, Text = $"Put {LINUX_PATH}" }, Assert.Single(Assert.Single(gate.Requests).Writes));
	}

	/// <summary>
	/// Verifies that an upload that replaces a file that is already there is one request: the gate is asked once, and the file is replaced.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UploadOverAnExistingFile_IsAskedOnce()
	{
		// Arrange
		RecordingGate gate = new();
		using TransferRig rig = new("linux", gate);
		rig.Linux.Files[LINUX_PATH] = Encoding.ASCII.GetBytes("old bytes");

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH, overwrite: true), Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(_transferred, rig.Linux.Files[LINUX_PATH]);
		_ = Assert.Single(Assert.Single(gate.Requests).Writes);
	}

	/// <summary>
	/// Verifies that an upload that fails part of the way is asked once, and that the delete that cleans it up is not asked about: the staged file and its directory are removed from the device, and the call ends with the failure of the copy
	/// and not with a refusal.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UploadThatFailsMidway_IsAskedOnce_AndItsCleanUpIsNotAsked()
	{
		// Arrange
		RecordingGate gate = new();
		using TransferRig rig = new("linux", gate);
		rig.Channel.FailAfterBytes = 1;

		// Act
		_ = await Assert.ThrowsAsync<DeviceFileTransferException>(() => rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), Ct));

		// Assert
		_ = Assert.Single(Assert.Single(gate.Requests).Writes);
		Assert.Contains(rig.Linux.Commands, static command => command.Contains(".nettiller-", StringComparison.Ordinal));
		Assert.Empty(rig.Linux.Directories);
		Assert.Empty(rig.Linux.Files);
		Assert.Empty(rig.Linux.Moves);
	}

	#endregion

	#region What the gate is told

	/// <summary>
	/// Verifies that the text the gate is told holds the direction and the path of the file and nothing else: not the local path of an upload that reads a file, and not a byte of its content nor of the content of an upload from
	/// memory, whether the request names a file system or not.
	/// </summary>
	/// <param name="fromFile">Whether the upload reads a local file; otherwise it sends content from memory.</param>
	/// <param name="withFileSystem">Whether the request names the file system separately from the remote path; otherwise the remote path is the whole path. The text is the same either way.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true, false)]
	[InlineData(false, false)]
	[InlineData(true, true)]
	[InlineData(false, true)]
	public async Task TransferFileAsync_Upload_TellsTheGateNoLocalPathAndNoContent(bool fromFile, bool withFileSystem)
	{
		// Arrange
		using TempDirectory root = new();
		string localName = $"local-name-{LOCAL_MARKER}.bin";
		byte[] content = Encoding.ASCII.GetBytes($"local-content-{LOCAL_MARKER}");
		_ = root.WriteFile(localName, content);
		RecordingGate gate = new();
		using TransferRig rig = new("linux", gate, options => options.FileTransferRoot = root.Path);
		string remotePath = withFileSystem ? "backup.tgz" : LINUX_PATH;
		string? fileSystem = withFileSystem ? "/var/tmp" : null;
		FileTransferRequest request = fromFile
			? new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = remotePath, FileSystem = fileSystem, LocalPath = localName }
			: new FileTransferRequest { Direction = FileTransferDirection.Put, RemotePath = remotePath, FileSystem = fileSystem, Content = content };

		// Act
		_ = await rig.Client.TransferFileAsync(Target, request, Ct);

		// Assert
		GatedWrite write = Assert.Single(Assert.Single(gate.Requests).Writes);
		Assert.Equal($"Put {LINUX_PATH}", write.Text);
		Assert.DoesNotContain(LOCAL_MARKER, write.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(LOCAL_MARKER, write.ToString(), StringComparison.Ordinal);
	}

	#endregion

	#region What is never asked

	/// <summary>
	/// Verifies that a download is never asked about: it only reads the device, so it runs to its end under a gate that denies everything, and the gate is not asked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_Download_UnderADenyingGate_RunsAndAsksNothing()
	{
		// Arrange
		using TempDirectory root = new();
		RecordingGate gate = RecordingGate.Denying();
		using TransferRig rig = new("linux", gate, options => options.FileTransferRoot = root.Path);
		rig.Linux.Files["/srv/backup.tgz"] = _transferred;
		rig.Channel.Remote["/srv/backup.tgz"] = _transferred;
		FileTransferRequest download = new() { Direction = FileTransferDirection.Get, RemotePath = "/srv/backup.tgz", LocalPath = "backup.tgz" };

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(Target, download, Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(_transferred, await File.ReadAllBytesAsync(root.Combine("backup.tgz"), Ct));
		Assert.Empty(gate.Requests);
	}

	/// <summary>
	/// Verifies that only a download is left out of the question: the upload is asked, and so is any direction that is not a download, so that a direction added later is gated until it is shown to only read the device.
	/// </summary>
	/// <param name="direction">The direction of the transfer.</param>
	/// <param name="expected">Whether the request is asked of the gate.</param>
	[Theory]
	[InlineData(FileTransferDirection.Put, true)]
	[InlineData(FileTransferDirection.Get, false)]
	[InlineData((FileTransferDirection)99, true)]
	public void IsMutation_OnlyADownloadIsLeftOutOfTheQuestion(FileTransferDirection direction, bool expected)
	{
		// Arrange
		FileTransferRequest request = new() { Direction = direction, RemotePath = LINUX_PATH };

		// Act
		bool mutation = SessionWriteGates.IsMutation(request);

		// Assert
		Assert.Equal(expected, mutation);
	}

	#endregion

	#region A gate that fails, and the audit of a refusal

	/// <summary>
	/// Verifies that a gate that throws denies the upload with the reason code of a gate that failed, that what it threw is neither in the message nor chained, and that nothing is opened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_WhenTheGateThrows_DeniesTheUploadAndOpensNothing()
	{
		// Arrange
		RecordingGate gate = new((_, _) => throw new InvalidOperationException("rule table broken for: Put /var/tmp/backup.tgz"));
		using TransferRig rig = new("linux", gate);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), Ct));

		// Assert
		Assert.Contains($"reason code: {SessionWriteGates.FAILED_CODE}", refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("rule table", refusal.Message, StringComparison.Ordinal);
		Assert.Null(refusal.InnerException);
		Assert.Empty(rig.Sessions.Connections);
		Assert.Empty(rig.Leases.Requests);
	}

	/// <summary>
	/// Verifies that the caller's cancellation while the gate is asked stays a cancellation, and that nothing is opened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_WhenTheCallerCancelsWhileTheGateIsAsked_IsACancellation()
	{
		// Arrange
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		RecordingGate gate = new(
			async (_, token) =>
			{
				await cancel.CancelAsync();
				token.ThrowIfCancellationRequested();
				return CommandPolicyDecision.Allow();
			});
		using TransferRig rig = new("linux", gate);

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), cancel.Token));
		Assert.Empty(rig.Sessions.Connections);
		Assert.Empty(rig.Leases.Requests);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller ends an upload whose gate never answers and ignores the token it was given: the call ends as a cancellation and not as a denial, nothing is opened, and a failure of the abandoned gate
	/// that comes later is read and dropped. The wait of the test is bounded in real time, so that a gate that is waited for without bound fails the test instead of hanging it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_WhenTheGateNeverAnswersAndTheCallerCancels_IsACancellationAndOpensNothing()
	{
		// Arrange
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource<CommandPolicyDecision> never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingGate gate = new(
			(_, _) =>
			{
				_ = asked.TrySetResult();
				return new ValueTask<CommandPolicyDecision>(never.Task);
			});
		using TransferRig rig = new("linux", gate);
		try
		{
			// Act
			Task<FileTransferResult> call = rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), cancel.Token);
			await asked.Task.WaitAsync(_hangBound, TimeProvider.System, Ct);
			await cancel.CancelAsync();

			// Assert
			_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(_hangBound, TimeProvider.System, Ct));
			Assert.Empty(rig.Sessions.Connections);
			Assert.Empty(rig.Leases.Requests);
		}
		finally
		{
			// The abandoned gate fails late, and nobody waits for it any more: the failure is read and dropped, and it does not reach the caller or crash the process.
			_ = never.TrySetException(new InvalidOperationException("a late failure that quotes the remote path"));
		}
	}

	/// <summary>
	/// Verifies that a refused upload is audited as Denied: one event for the call, with the reason code of the gate, the kind of the call and no classification of a failure, and with neither the remote path nor the content.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UnderADenyingGate_IsAuditedAsOneDeniedEvent()
	{
		// Arrange
		RecordingAuditSink sink = new();
		using TransferRig rig = new("linux", RecordingGate.Denying(), filters: [AuditOf(sink, new ManualTimeProvider())]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal(DeviceOperationKind.TransferFile, auditEvent.Kind);
		Assert.Equal(DENIED_CODE, auditEvent.ReasonCode);
		Assert.Null(auditEvent.FailureKind);
		Assert.DoesNotContain("backup.tgz", auditEvent.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that under an audit that fails closed the refused upload still ends in exactly one Denied event, after the event that records that the call started.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UnderADenyingGateAndAFailClosedAudit_EndsInOneDeniedEvent()
	{
		// Arrange
		RecordingAuditSink sink = new();
		using TransferRig rig = new("linux", RecordingGate.Denying(), filters: [AuditOf(sink, new ManualTimeProvider(), AuditFailureMode.FailClosed)]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), Ct));

		// Assert
		Assert.Equal([AuditOutcome.Started, AuditOutcome.Denied], sink.Events.Select(static auditEvent => auditEvent.Outcome));
		Assert.Empty(rig.Sessions.Connections);
	}

	#endregion
}

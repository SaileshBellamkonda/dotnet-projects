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

	#region The gate is asked before the approval hook

	private static ApprovalOperationFilter ApprovalOf(RecordingApprovalHook hook) => new([hook], new ManualTimeProvider(), TimeSpan.FromSeconds(30));

	/// <summary>
	/// Verifies the order of the two questions of an upload: the gate is asked first, the approval hook second, and both before the client takes a lease, each exactly once.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_Upload_AsksTheGateFirst_ThenTheApprovalHook_ThenTakesTheLease()
	{
		// Arrange
		EventLog events = new();
		RecordingApprovalHook hook = new() { Log = events };
		RecordingGate gate = new(
			(_, _) =>
			{
				events.Add("gate");
				return ValueTask.FromResult(CommandPolicyDecision.Allow());
			});
		using TransferRig rig = new("linux", gate, filters: [ApprovalOf(hook)], events: events);

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), Ct);

		// Assert
		Assert.True(result.Verified);
		List<string> log = [.. events.Events];
		Assert.Equal(["gate", "hook"], log.Take(2));
		Assert.True(log.IndexOf("hook") < log.IndexOf("lease:acquire"));
		Assert.Equal(1, log.Count(static entry => entry == "gate"));
		Assert.Equal(1, log.Count(static entry => entry == "hook"));
		Assert.Equal(DeviceOperationKind.TransferFile, Assert.Single(hook.Contexts).Kind);
		_ = Assert.Single(gate.Requests);
	}

	/// <summary>
	/// Verifies that an upload that the gate denies never reaches the approval hook: the refusal is the fixed text of the gate, the hook is not asked, and no lease is taken and no connection is opened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_Upload_UnderADenyingGate_NeverAsksTheApprovalHook_AndOpensNothing()
	{
		// Arrange
		RecordingApprovalHook hook = new();
		RecordingGate gate = RecordingGate.Denying();
		using TransferRig rig = new("linux", gate, filters: [ApprovalOf(hook)]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), Ct));

		// Assert
		Assert.Contains($"refused by the session write gate (reason code: {DENIED_CODE})", refusal.Message, StringComparison.Ordinal);
		Assert.Empty(hook.Contexts);
		_ = Assert.Single(gate.Requests);
		Assert.Empty(rig.Sessions.Connections);
		Assert.Empty(rig.Leases.Requests);
	}

	/// <summary>
	/// Verifies that an upload that the approval hook denies after the gate allowed it is refused with the text of the hook, as it is refused today: the gate was asked once, the hook was asked once, and nothing is opened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_Upload_WhenTheApprovalHookDeniesAfterTheGateAllowed_IsRefusedWithTheTextOfTheHook()
	{
		// Arrange
		RecordingApprovalHook hook = new() { Decision = ApprovalDecision.Deny("change-window.closed") };
		RecordingGate gate = new();
		using TransferRig rig = new("linux", gate, filters: [ApprovalOf(hook)]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), Ct));

		// Assert
		Assert.Contains("refused by the approval hook (reason code: change-window.closed)", refusal.Message, StringComparison.Ordinal);
		_ = Assert.Single(hook.Contexts);
		_ = Assert.Single(gate.Requests);
		Assert.Empty(rig.Sessions.Connections);
		Assert.Empty(rig.Leases.Requests);
	}

	/// <summary>
	/// Verifies that a download is asked of the approval hook and never of the gate, whatever the gate would answer: the hook is asked once and the download runs.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_Download_AsksTheApprovalHookAndNeverTheGate()
	{
		// Arrange
		using TempDirectory root = new();
		RecordingApprovalHook hook = new();
		RecordingGate gate = RecordingGate.Denying();
		using TransferRig rig = new("linux", gate, options => options.FileTransferRoot = root.Path, filters: [ApprovalOf(hook)]);
		rig.Linux.Files["/srv/backup.tgz"] = _transferred;
		rig.Channel.Remote["/srv/backup.tgz"] = _transferred;
		FileTransferRequest download = new() { Direction = FileTransferDirection.Get, RemotePath = "/srv/backup.tgz", LocalPath = "backup.tgz" };

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(Target, download, Ct);

		// Assert
		Assert.True(result.Verified);
		_ = Assert.Single(hook.Contexts);
		Assert.Empty(gate.Requests);
	}

	/// <summary>
	/// Verifies that an upload that the gate denies is audited as one Denied event with the reason code of the gate when an approval hook is registered too, and that the hook never saw the call: the event is the one that the audit
	/// filter writes for the call, so the refusal is audited as every other refusal is.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UnderADenyingGateAndAnApprovalHook_IsAuditedAsOneDeniedEvent_AndTheHookIsNeverAsked()
	{
		// Arrange
		RecordingAuditSink sink = new();
		RecordingApprovalHook hook = new();
		using TransferRig rig = new("linux", RecordingGate.Denying(), filters: [AuditOf(sink, new ManualTimeProvider()), ApprovalOf(hook)]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal(DeviceOperationKind.TransferFile, auditEvent.Kind);
		Assert.Equal(DENIED_CODE, auditEvent.ReasonCode);
		Assert.Empty(hook.Contexts);
	}

	/// <summary>
	/// Verifies that under an audit that fails closed an upload that the gate denies still ends in the Denied event after the event that records that the call started, and that the hook is never asked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UnderADenyingGateAnApprovalHookAndAFailClosedAudit_EndsInOneDeniedEvent()
	{
		// Arrange
		RecordingAuditSink sink = new();
		RecordingApprovalHook hook = new();
		using TransferRig rig = new("linux", RecordingGate.Denying(), filters: [AuditOf(sink, new ManualTimeProvider(), AuditFailureMode.FailClosed), ApprovalOf(hook)]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), Ct));

		// Assert
		Assert.Equal([AuditOutcome.Started, AuditOutcome.Denied], sink.Events.Select(static auditEvent => auditEvent.Outcome));
		Assert.Empty(hook.Contexts);
		Assert.Empty(rig.Sessions.Connections);
	}

	/// <summary>
	/// Verifies that the caller's cancellation while the gate is asked ends an upload as a cancellation, when an approval hook is registered, without the hook having been asked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_WhenTheCallerCancelsWhileTheGateIsAsked_NeverAsksTheApprovalHook()
	{
		// Arrange
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		RecordingApprovalHook hook = new();
		RecordingGate gate = new(
			async (_, token) =>
			{
				await cancel.CancelAsync();
				token.ThrowIfCancellationRequested();
				return CommandPolicyDecision.Allow();
			});
		using TransferRig rig = new("linux", gate, filters: [ApprovalOf(hook)]);

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), cancel.Token));
		Assert.Empty(hook.Contexts);
		Assert.Empty(rig.Sessions.Connections);
		Assert.Empty(rig.Leases.Requests);
	}

	#endregion

	#region A call that a filter runs more than once

	/// <summary>
	/// Verifies that a denial of the gate is not sticky by accident of the order of the questions: with no approval hook, a filter that runs the call again after the refusal (a retry filter, or a timeout filter that cancels and
	/// retries) is refused again on every attempt, the gate is asked on each of them, and no transfer runs.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UnderADenyingGateAndARetryingFilterButNoHook_IsDeniedOnEveryAttempt()
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		RetryingFilter retrying = new(attempts: 3);
		using TransferRig rig = new("linux", gate, filters: [retrying]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), Ct));

		// Assert
		Assert.Contains($"reason code: {DENIED_CODE}", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(3, retrying.Attempts);
		Assert.Equal(3, gate.Requests.Count);
		Assert.Empty(rig.Sessions.Connections);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Channel.Uploads);
		Assert.Empty(rig.Linux.Files);
	}

	/// <summary>
	/// Verifies that the same holds with an approval hook when the filter that retries sits outside the approval filter: the gate is asked first on every attempt and refuses it, and the hook is never asked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UnderADenyingGateAnApprovalHookAndAnOuterRetryingFilter_AsksTheGateOnEveryAttempt_AndNeverTheHook()
	{
		// Arrange
		RecordingApprovalHook hook = new();
		RecordingGate gate = RecordingGate.Denying();
		RetryingFilter retrying = new(attempts: 3);
		using TransferRig rig = new("linux", gate, filters: [retrying, ApprovalOf(hook)]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), Ct));

		// Assert
		Assert.Equal(3, retrying.Attempts);
		Assert.Equal(3, gate.Requests.Count);
		Assert.Empty(hook.Contexts);
		Assert.Empty(rig.Sessions.Connections);
		Assert.Empty(rig.Channel.Uploads);
	}

	/// <summary>
	/// Verifies that once the gate has allowed an upload the admission is complete for the rest of the call: a filter that runs the operation again after a failure of the transfer does not ask the gate a second time, and the
	/// second attempt runs to its end.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_AfterTheGateAllowed_AndAFilterRetriesTheTransfer_AsksTheGateOnlyOnce()
	{
		// Arrange
		TransferRig? rig = null;
		RecordingGate gate = new();
		RetryingFilter retrying = new(attempts: 2, beforeRetry: () => rig!.Channel.FailAfterBytes = null);
		rig = new TransferRig("linux", gate, filters: [retrying]);
		using TransferRig scope = rig;
		rig.Channel.FailAfterBytes = 1;

		// Act
		FileTransferResult result = await rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(2, retrying.Attempts);
		_ = Assert.Single(gate.Requests);
		Assert.Equal(_transferred, rig.Linux.Files[LINUX_PATH]);
	}

	/// <summary>
	/// Verifies where the gate sits relative to the filters of a plugin when no approval hook is registered: the filter runs first, then the operation asks the gate, so the filter sees an upload that the gate refuses. The next test
	/// shows what a hook changes.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UnderAGateAndAFilterButNoHook_RunsTheFilterThenTheGate()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter plugin = new("plugin", events);
		RecordingGate gate = new(
			(_, _) =>
			{
				events.Add("gate");
				return ValueTask.FromResult(CommandPolicyDecision.Deny(DENIED_CODE));
			});
		using TransferRig rig = new("linux", gate, filters: [plugin]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), Ct));

		// Assert
		Assert.Equal(["plugin:before", "gate", "plugin:after"], events.Events);
		_ = Assert.Single(plugin.Contexts);
	}

	/// <summary>
	/// Verifies that an approval hook moves the question of the gate in front of the filters of a plugin: the approval filter asks the gate before its first hook, so a plugin filter behind it never sees an upload that the gate
	/// refuses, as the approval hook does not either.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UnderAGateAnApprovalHookAndAFilter_AsksTheGateBeforeTheFilterSeesTheCall()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter plugin = new("plugin", events);
		RecordingApprovalHook hook = new() { Log = events };
		RecordingGate gate = new(
			(_, _) =>
			{
				events.Add("gate");
				return ValueTask.FromResult(CommandPolicyDecision.Deny(DENIED_CODE));
			});
		using TransferRig rig = new("linux", gate, filters: [ApprovalOf(hook), plugin]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), Ct));

		// Assert
		Assert.Equal(["gate"], events.Events);
		Assert.Empty(plugin.Contexts);
		Assert.Empty(hook.Contexts);
	}

	#endregion

	#region The question names the path the device will see

	/// <summary>Gets the uploads that name a file system, with the text the gate is asked for each: the direction and the file system joined to the remote path as the command set of the platform joins them.</summary>
	/// <value>The device type, the file system, the remote path, and the expected text.</value>
	public static TheoryData<string, string, string, string> JoinedUploads =>
		new()
		{
			{ "cisco_ios", "flash:", "image.bin", "Put flash:/image.bin" },
			{ "cisco_ios", "flash:", "flash:/image.bin", "Put flash:/image.bin" },
			{ "cisco_ios", "bootflash:", "images/image.bin", "Put bootflash:/images/image.bin" },
			{ "linux", "/srv", "backup.tgz", "Put /srv/backup.tgz" },
			{ "linux", "/var/tmp", "backup.tgz", "Put /var/tmp/backup.tgz" },
			{ "linux", "/srv/", "sub/backup.tgz", "Put /srv/sub/backup.tgz" },
		};

	/// <summary>
	/// Verifies that the gate is told the joined path when the request names a file system: the direction, one space, and the file system joined to the remote path, so the text is the path of the file on the device and a rule on its
	/// prefix sees it; the local path and the content are not in it.
	/// </summary>
	/// <param name="deviceType">The platform of the device.</param>
	/// <param name="fileSystem">The file system the request names.</param>
	/// <param name="remotePath">The remote path of the request.</param>
	/// <param name="expected">The text the gate is expected to be asked.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(JoinedUploads))]
	public async Task TransferFileAsync_UploadWithAFileSystem_TellsTheGateTheJoinedPath(string deviceType, string fileSystem, string remotePath, string expected)
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		using TransferRig rig = new(deviceType, gate);
		FileTransferRequest request = new() { Direction = FileTransferDirection.Put, RemotePath = remotePath, FileSystem = fileSystem, Content = _transferred };

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, request, Ct));

		// Assert
		GatedWrite write = Assert.Single(Assert.Single(gate.Requests).Writes);
		Assert.Equal(WriteKind.FileTransfer, write.Kind);
		Assert.Equal(expected, write.Text);
		Assert.Empty(rig.Sessions.Connections);
	}

	/// <summary>
	/// Verifies that a gate with a rule on a prefix cannot be bypassed by setting a file system on the request: the rule matches only the joined path, so an upload whose remote path alone does not start with the prefix is denied
	/// all the same, and nothing is opened for it.
	/// </summary>
	/// <param name="deviceType">The platform of the device.</param>
	/// <param name="prefix">The prefix the rule denies.</param>
	/// <param name="fileSystem">The file system the request names.</param>
	/// <param name="remotePath">The remote path of the request, which does not start with <paramref name="prefix"/>.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("cisco_ios", "Put flash:", "flash:", "image.bin")]
	[InlineData("linux", "Put /srv/", "/srv", "backup.tgz")]
	public async Task TransferFileAsync_UploadWithAFileSystem_UnderAPrefixDenyRule_IsDeniedByTheJoinedPathOnly(string deviceType, string prefix, string fileSystem, string remotePath)
	{
		// Arrange
		Assert.False(string.Concat("Put ", remotePath).StartsWith(prefix, StringComparison.Ordinal), "The remote path alone must not match the prefix, or the row does not show that the joined path is what is matched.");
		RecordingGate gate = new((request, _) => ValueTask.FromResult(request.Writes.Any(write => write.Text.StartsWith(prefix, StringComparison.Ordinal)) ? CommandPolicyDecision.Deny(DENIED_CODE) : CommandPolicyDecision.Allow()));
		using TransferRig rig = new(deviceType, gate);
		FileTransferRequest request = new() { Direction = FileTransferDirection.Put, RemotePath = remotePath, FileSystem = fileSystem, Content = _transferred };

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, request, Ct));

		// Assert
		Assert.Contains($"reason code: {DENIED_CODE}", refusal.Message, StringComparison.Ordinal);
		_ = Assert.Single(gate.Requests);
		Assert.Empty(rig.Sessions.Connections);
		Assert.Empty(rig.Channel.Uploads);
	}

	/// <summary>
	/// Verifies that a request that names no file system, and whose path names none, keeps the text of the question as the remote path of the request: the direction, one space, and the remote path as the caller gave it.
	/// </summary>
	/// <param name="deviceType">The platform of the device.</param>
	/// <param name="remotePath">The remote path of the request.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("linux", "backup.tgz")]
	[InlineData("linux", "sub/backup.tgz")]
	[InlineData("cisco_ios", "image.bin")]
	public async Task TransferFileAsync_UploadWithNoFileSystem_KeepsTheRemotePathAsTheCallerGaveIt(string deviceType, string remotePath)
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		using TransferRig rig = new(deviceType, gate);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, UploadOf(remotePath), Ct));

		// Assert
		Assert.Equal(new GatedWrite { Kind = WriteKind.FileTransfer, Text = $"Put {remotePath}" }, Assert.Single(Assert.Single(gate.Requests).Writes));
	}

	/// <summary>Gets the uploads whose remote path is absolute while the request names a file system, which is the case where a naive concatenation and the join of the platform differ.</summary>
	/// <value>The device type, the file system, the absolute remote path, and the expected text.</value>
	public static TheoryData<string, string, string, string> AbsolutePathUploads =>
		new()
		{
			{ "linux", "/srv", "/etc/x", "Put /etc/x" },
			{ "linux", "/srv/", "/etc/x", "Put /etc/x" },
			{ "cisco_ios", "flash:", "/image.bin", "Put flash:/image.bin" },
		};

	/// <summary>
	/// Verifies that the gate is told the path of the file on the device when the remote path is absolute and the request names a file system: the text is built by the very call that the engine makes for the shell and the file channel
	/// (<see cref="FileTransferPlan.ValidateFullPath"/>, which joins the file system and the path with the command set of the platform), so a rule on the path that the device writes to sees that path. On Linux an absolute path
	/// wins over the file system, so the text is the absolute path alone and not the file system and the path run together.
	/// </summary>
	/// <param name="deviceType">The platform of the device.</param>
	/// <param name="fileSystem">The file system the request names.</param>
	/// <param name="remotePath">The absolute remote path of the request.</param>
	/// <param name="expected">The text the gate is expected to be asked.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(AbsolutePathUploads))]
	public async Task TransferFileAsync_UploadWithAFileSystemAndAnAbsolutePath_TellsTheGateTheAbsolutePath(string deviceType, string fileSystem, string remotePath, string expected)
	{
		// Arrange
		Assert.True(AllDrivers.Registry.TryGetFileTransferCommandSet(deviceType, out FileTransferCommandSet? commandSet));
		string devicePath = FileTransferPlan.ValidateFullPath(commandSet, fileSystem, remotePath);
		RecordingGate gate = RecordingGate.Denying();
		using TransferRig rig = new(deviceType, gate);
		FileTransferRequest request = new() { Direction = FileTransferDirection.Put, RemotePath = remotePath, FileSystem = fileSystem, Content = _transferred };

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, request, Ct));

		// Assert
		GatedWrite write = Assert.Single(Assert.Single(gate.Requests).Writes);
		Assert.Equal($"Put {devicePath}", write.Text);
		Assert.Equal(expected, write.Text);
	}

	/// <summary>
	/// Verifies the documented limit of the text: it is the joined path as it stands and is not canonicalised, so a path with <c>..</c> segments reaches the gate with the segments in it (<c>Put /srv/../etc/x</c>), and a rule on
	/// a prefix has to allow for them.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_UploadWithDotDotSegments_TellsTheGateThePathUnnormalised()
	{
		// Arrange
		RecordingGate gate = RecordingGate.Denying();
		using TransferRig rig = new("linux", gate);
		FileTransferRequest request = new() { Direction = FileTransferDirection.Put, RemotePath = "../etc/x", FileSystem = "/srv", Content = _transferred };

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, request, Ct));

		// Assert
		Assert.Equal(new GatedWrite { Kind = WriteKind.FileTransfer, Text = "Put /srv/../etc/x" }, Assert.Single(Assert.Single(gate.Requests).Writes));
	}

	/// <summary>
	/// Verifies that an upload to a platform that stages it is one question that carries the joined path, and that the move of the staged file into place is made under it: the gate is asked once with the path of the file on the device,
	/// and the destination of the move is that path.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_StagedUploadWithAFileSystem_IsOneQuestionWithTheJoinedPath_AndTheMoveIsUnderIt()
	{
		// Arrange
		RecordingGate gate = new();
		using TransferRig rig = new("linux", gate);
		FileTransferRequest request = new() { Direction = FileTransferDirection.Put, RemotePath = "backup.tgz", FileSystem = "/var/tmp", Content = _transferred };

		// Act
		_ = await rig.Client.TransferFileAsync(Target, request, Ct);

		// Assert
		(string _, string destination) = Assert.Single(rig.Linux.Moves);
		Assert.Equal(LINUX_PATH, destination);
		Assert.Equal(new GatedWrite { Kind = WriteKind.FileTransfer, Text = $"Put {LINUX_PATH}" }, Assert.Single(Assert.Single(gate.Requests).Writes));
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

	/// <summary>A plugin filter that runs the call again when it ends with a failure of the library, up to a number of attempts, as a retry filter does, and that can do something between two attempts.</summary>
	/// <param name="attempts">The most attempts it makes, the first one included.</param>
	/// <param name="beforeRetry">What it does before each new attempt, or <see langword="null"/> for nothing.</param>
	private sealed class RetryingFilter(int attempts, Action? beforeRetry = null) : INetTillerOperationFilter
	{
		/// <summary>Gets the number of times the filter ran the call, the first attempt included.</summary>
		public int Attempts { get; private set; }

		/// <inheritdoc/>
		public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			ArgumentNullException.ThrowIfNull(context);
			ArgumentNullException.ThrowIfNull(continuation);

			while (true)
			{
				Attempts++;
				try
				{
					return await continuation(cancellationToken).ConfigureAwait(false);
				}
				catch (NetTillerException) when (Attempts < attempts)
				{
					beforeRetry?.Invoke();
				}
			}
		}
	}

	/// <summary>A client over a scripted device that can take a file, with the gate a test gives; the second connection of a platform that cannot carry the file channel on its shell is a second session.</summary>
	private sealed class TransferRig : IDisposable
	{
		private readonly ClientRig _rig;

		private readonly List<IosFileDevice> _ios = [];

		private readonly ManualTimeProvider _clock = new();

		internal TransferRig(string deviceType, ISessionWriteGate gate, Action<NetTillerOptions>? configure = null, IEnumerable<INetTillerOperationFilter>? filters = null, EventLog? events = null)
		{
			Linux = new LinuxFileDevice();
			Channel = new ScriptedFileTransferProvider { OnUploaded = OnUploaded };
			Sessions = new FakeDeviceSessionFactory(Open);
			_rig = new ClientRig(
				options =>
				{
					options.DeviceType = deviceType;
					options.Port = 22;
					options.MaxConcurrentSessionsPerDevice = 2;
					configure?.Invoke(options);
				},
				sessions: Sessions,
				time: _clock,
				filters: filters,
				eventLog: events,
				writeGate: gate,
				fileTransferProviders: [new FileChannels(Channel)]);
		}

		internal LinuxFileDevice Linux { get; }

		internal ScriptedFileTransferProvider Channel { get; }

		internal FakeDeviceSessionFactory Sessions { get; }

		internal RecordingLeaseCoordinator Leases => _rig.Leases;

		internal NetTillerClient Client => _rig.Client;

		public void Dispose() => _rig.Dispose();

		private ScriptedDeviceTransport Open(DeviceConnectionOptions options)
		{
			if (options.DeviceType != "cisco_ios")
			{
				return Linux.Attach(_clock);
			}

			IosFileDevice device = new();
			_ios.Add(device);
			return device.Attach(_clock);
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

	/// <summary>The file channels the client is given: one scripted channel.</summary>
	private sealed class FileChannels(ScriptedFileTransferProvider provider) : IDeviceCapabilityProvider<IFileTransferProvider>
	{
		/// <inheritdoc/>
		public ValueTask<IFileTransferProvider?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult<IFileTransferProvider?>(provider);
	}
}

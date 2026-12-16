// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class SessionWriteGateTests
{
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
}

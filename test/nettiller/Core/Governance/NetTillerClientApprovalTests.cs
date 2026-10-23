// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of the approval filter as the client runs it, over the client rig and its recording lease coordinator: a denial happens before the lease and the connection, so it leaves no connection open and no lease held, a hook
/// that is allowed leaves the order of a call as it was with the hook first, and a hook that does not answer in time fails closed on the fake clock of the client.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientApprovalTests
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	private static string RefusalText(string code) => $"The operation was refused by the approval hook (reason code: {code}). Nothing was sent to the device.";

	/// <summary>
	/// Verifies that a denial leaves nothing behind: no lease was requested (so none is held or released), no transport was created, no filter behind the approval filter saw the operation, and the audit filter in front of it
	/// wrote one denied event with the reason code of the hook.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheHookDenies_LeavesNoConnectionAndNoLease_AndIsAuditedAsDenied()
	{
		// Arrange
		EventLog events = new();
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		RecordingApprovalHook hook = new() { Log = events, Decision = ApprovalDecision.Deny("change-window.closed") };
		RecordingOperationFilter behind = new("behind", events);
		using ClientRig rig = new(
			filters: [new AuditOperationFilter([sink], time, TimeSpan.FromSeconds(10)), new ApprovalOperationFilter([hook], time, _timeout), behind],
			eventLog: events,
			time: time);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(RefusalText("change-window.closed"), refusal.Message);
		Assert.Empty(rig.Leases.Requests);
		Assert.Equal(0, rig.Leases.Releases);
		Assert.Empty(rig.Transports.Requests);
		Assert.Empty(behind.Contexts);
		Assert.Equal(["hook"], events.Events);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal("change-window.closed", auditEvent.ReasonCode);
		Assert.Null(auditEvent.FailureKind);
	}

	/// <summary>
	/// Verifies that an allowance changes nothing about a call except that the hook is asked first: the hook runs before the filter behind it, the filter before the lease and the connection, and the lease is released.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheHookAllows_AsksItFirst_ThenRunsTheCallAsItAlwaysDid()
	{
		// Arrange
		EventLog events = new();
		ManualTimeProvider time = new();
		RecordingApprovalHook hook = new() { Log = events };
		RecordingOperationFilter behind = new("behind", events);
		using ClientRig rig = new(filters: [new ApprovalOperationFilter([hook], time, _timeout), behind], eventLog: events, time: time);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		IReadOnlyList<string> log = events.Events;
		Assert.Equal(0, log.ToList().IndexOf("hook"));
		Assert.True(log.ToList().IndexOf("behind:before") < log.ToList().IndexOf("lease:acquire"));
		Assert.True(log.ToList().IndexOf("lease:acquire") < log.ToList().IndexOf("transport:create"));
		Assert.Single(rig.Leases.Requests);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(DeviceOperationKind.SendCommand, Assert.Single(hook.Contexts).Kind);
	}

	/// <summary>
	/// Verifies that a hook that does not answer fails closed on the fake clock of the client: the call is refused with the code <c>approval.timeout</c> when the clock reaches the timeout, and no lease was requested and no
	/// transport created.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheHookDoesNotAnswer_FailsClosedAtTheTimeout_WithNothingOpened()
	{
		// Arrange
		ManualTimeProvider time = new();
		TaskCompletionSource<ApprovalDecision> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingApprovalHook hook = new() { Handler = (_, _) => new ValueTask<ApprovalDecision>(pending.Task) };
		using ClientRig rig = new(filters: [new ApprovalOperationFilter([hook], time, _timeout)], time: time);
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Act
		time.Advance(_timeout - TimeSpan.FromMilliseconds(1));

		// The timeout is a timer of the fake clock, which cancels the token of the hook inside Advance: a token that is not canceled means the call cannot have ended.
		bool earlyExpiry = Assert.Single(hook.Tokens).IsCancellationRequested;
		bool earlyEnd = call.IsCompleted;
		time.Advance(TimeSpan.FromMilliseconds(1));
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => call.WaitAsync(TimeSpan.FromSeconds(10), Ct));

		// Assert
		Assert.False(earlyExpiry);
		Assert.False(earlyEnd);
		Assert.Equal(RefusalText("approval.timeout"), refusal.Message);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies that a hook which throws fails closed in the same way, with the code <c>approval.failed</c>, and that what it threw reaches neither the caller nor the log of the client.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheHookThrows_FailsClosed_AndTheLogCarriesNothingOfIt()
	{
		// Arrange
		ManualTimeProvider time = new();
		EventLogger logger = new();
		RecordingApprovalHook hook = new() { ThrowsSynchronously = new InvalidOperationException("ticket CR-4711 is closed for uname -r") };
		using ClientRig rig = new(filters: [new ApprovalOperationFilter([hook], time, _timeout)], time: time, logger: logger);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(RefusalText("approval.failed"), refusal.Message);
		Assert.DoesNotContain("CR-4711", logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("CR-4711", refusal.ToString(), StringComparison.Ordinal);
		Assert.Empty(rig.Leases.Requests);
	}
}

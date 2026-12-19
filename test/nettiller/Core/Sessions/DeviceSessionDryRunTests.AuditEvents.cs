// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class DeviceSessionDryRunTests
{
	#region The audit event of a dry run

	private AuditOperationFilter AuditOf(RecordingAuditSink sink, AuditFailureMode mode = AuditFailureMode.FailOpen) => new([sink], _time, TimeSpan.FromSeconds(10), failureMode: mode);

	private ClientRig IosRig(RecordingAuditSink sink, AuditFailureMode mode = AuditFailureMode.FailOpen, ISessionWriteGate? gate = null)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		return new ClientRig(static options => options.DeviceType = "cisco_ios", filters: [AuditOf(sink, mode)], sessions: new FakeDeviceSessionFactory(_ => device.Attach(_time)), time: _time, writeGate: gate);
	}

	/// <summary>
	/// Verifies that the dry run of a command through the client writes exactly one event, a successful one of the kind of the call, and that it carries the marker of a dry run.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendCommandAsync_WithDryRun_WritesOneSucceededAuditEventWithTheMarker()
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", new CommandOptions { DryRun = true }, Ct);

		// Assert
		Assert.True(result.IsDryRun);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.SendCommand, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.True(auditEvent.IsDryRun);
		Assert.Equal(1, auditEvent.CommandCount);
	}

	/// <summary>
	/// Verifies that the dry run of a batch through the client writes exactly one event for the batch, successful, with the count of its commands and the marker.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendCommandsAsync_WithDryRun_WritesOneSucceededAuditEventWithTheMarker()
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time);

		// Act
		_ = await rig.Client.SendCommandsAsync(Target, ["uname -r", "id"], new CommandOptions { DryRun = true }, Ct);

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.SendCommands, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.True(auditEvent.IsDryRun);
		Assert.Equal(2, auditEvent.CommandCount);
	}

	/// <summary>
	/// Verifies that the dry run of a configuration send through the client writes exactly one event, a successful one of the kind of the call, and that it carries the marker of a dry run.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendConfigAsync_WithDryRun_WritesOneSucceededAuditEventWithTheMarker()
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = IosRig(sink);

		// Act
		ConfigResult result = await rig.Client.SendConfigAsync(Target, ["hostname lab1"], new ConfigOptions { DryRun = true }, Ct);

		// Assert
		Assert.True(result.IsDryRun);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.SendConfig, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.True(auditEvent.IsDryRun);
		Assert.Equal(1, auditEvent.CommandCount);
	}

	/// <summary>
	/// Verifies that a command that is really sent, with no options and with the option set to <see langword="false"/>, writes an event without the marker: the member tells a plan from a change.
	/// </summary>
	/// <param name="explicitOptions">Whether the call passes options with the dry run off, or none.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Client_SendCommandAsync_WithoutDryRun_WritesAnAuditEventWithoutTheMarker(bool explicitOptions)
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", explicitOptions ? new CommandOptions { DryRun = false } : null, Ct);

		// Assert
		Assert.False(result.IsDryRun);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.False(auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a configuration send that is really sent writes an event without the marker.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendConfigAsync_WithoutDryRun_WritesAnAuditEventWithoutTheMarker()
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = IosRig(sink);

		// Act
		ConfigResult result = await rig.Client.SendConfigAsync(Target, ["hostname lab1"], new ConfigOptions(), Ct);

		// Assert
		Assert.False(result.IsDryRun);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.False(auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a dry run that a command policy of the client refuses is one Denied event with the reason code of the policy and the marker, and that the refusal of a real run has no marker.
	/// </summary>
	/// <param name="dryRun">Whether the call is a dry run.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Client_SendCommandAsync_UnderADenyingPolicy_WritesOneDeniedAuditEvent_WithTheMarkerOfTheCall(bool dryRun)
	{
		// Arrange
		RecordingAuditSink sink = new();
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("policy.denied") };
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time, policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "reload", new CommandOptions { DryRun = dryRun }, Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal("policy.denied", auditEvent.ReasonCode);
		Assert.Equal(dryRun, auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a dry run of a configuration send that a command policy of the client refuses is one Denied event with the marker.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendConfigAsync_WithDryRun_UnderADenyingPolicy_WritesOneDeniedAuditEventWithTheMarker()
	{
		// Arrange
		RecordingAuditSink sink = new();
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("policy.denied") };
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time, policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(Target, ["reload"], new ConfigOptions { DryRun = true, ErrorPattern = string.Empty }, Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.True(auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a dry run that the write gate of the session refuses is one Denied event with the reason code of the gate and the marker: the refusal comes from inside the call, and the event still says that the call planned.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendCommandAsync_WithDryRun_UnderADenyingGate_WritesOneDeniedAuditEventWithTheMarker()
	{
		// Arrange
		RecordingAuditSink sink = new();
		RecordingGate gate = new("uname -r");
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time, writeGate: gate);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", new CommandOptions { DryRun = true }, Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal(DENIED_CODE, auditEvent.ReasonCode);
		Assert.True(auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a domain that fails closed writes the Started event of a dry run with the marker, and the event of its end too, in that order; the sequence and the outcomes are those of a real run, whose events have no marker.
	/// </summary>
	/// <param name="dryRun">Whether the call is a dry run.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Client_SendCommandAsync_UnderFailClosed_WritesTheStartedAndTheEndEvent_WithTheMarkerOfTheCall(bool dryRun)
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink, AuditFailureMode.FailClosed)], time: _time);

		// Act
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", new CommandOptions { DryRun = dryRun }, Ct);

		// Assert
		Assert.Equal([AuditOutcome.Started, AuditOutcome.Succeeded], sink.Events.Select(static auditEvent => auditEvent.Outcome));
		Assert.Equal([1L, 2L], sink.Events.Select(static auditEvent => auditEvent.Sequence));
		Assert.All(sink.Events, auditEvent => Assert.Equal(dryRun, auditEvent.IsDryRun));
	}

	/// <summary>
	/// Verifies that a call of a kind that has no dry run (an operation that runs a delegate on a session) writes an event without the marker: a call that does not say that it is a dry run is not one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_ExecuteAsync_WritesOneAuditEventWithoutTheMarker()
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time);

		// Act
		int result = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(7), Ct);

		// Assert
		Assert.Equal(7, result);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.Execute, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.False(auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a batch that is really sent, with no options and with the option set to <see langword="false"/>, writes an event without the marker.
	/// </summary>
	/// <param name="explicitOptions">Whether the call passes options with the dry run off, or none.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Client_SendCommandsAsync_WithoutDryRun_WritesAnAuditEventWithoutTheMarker(bool explicitOptions)
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time);

		// Act
		IReadOnlyList<CommandResult> results = await rig.Client.SendCommandsAsync(Target, ["uname -r", "id"], explicitOptions ? new CommandOptions { DryRun = false } : null, Ct);

		// Assert
		Assert.All(results, static result => Assert.False(result.IsDryRun));
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.SendCommands, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
		Assert.Equal(2, auditEvent.CommandCount);
		Assert.False(auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a batch that a command policy of the client refuses is one Denied event with the reason code of the policy, with the marker when the call is a dry run and without it when it is not.
	/// </summary>
	/// <param name="dryRun">Whether the call is a dry run.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Client_SendCommandsAsync_UnderADenyingPolicy_WritesOneDeniedAuditEvent_WithTheMarkerOfTheCall(bool dryRun)
	{
		// Arrange
		RecordingAuditSink sink = new();
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("policy.denied") };
		using ClientRig rig = new(filters: [AuditOf(sink)], time: _time, policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandsAsync(Target, ["uname -r", "reload"], new CommandOptions { DryRun = dryRun }, Ct));

		// Assert
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.SendCommands, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal("policy.denied", auditEvent.ReasonCode);
		Assert.Equal(dryRun, auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a domain that fails closed writes both events of a batch, the Started event and the event of its end, with the marker when the call is a dry run and without it when it is not.
	/// </summary>
	/// <param name="dryRun">Whether the call is a dry run.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Client_SendCommandsAsync_UnderFailClosed_WritesTheStartedAndTheEndEvent_WithTheMarkerOfTheCall(bool dryRun)
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = new(filters: [AuditOf(sink, AuditFailureMode.FailClosed)], time: _time);

		// Act
		_ = await rig.Client.SendCommandsAsync(Target, ["uname -r", "id"], new CommandOptions { DryRun = dryRun }, Ct);

		// Assert
		Assert.Equal([AuditOutcome.Started, AuditOutcome.Succeeded], sink.Events.Select(static auditEvent => auditEvent.Outcome));
		Assert.Equal([1L, 2L], sink.Events.Select(static auditEvent => auditEvent.Sequence));
		Assert.All(sink.Events, auditEvent => Assert.Equal(dryRun, auditEvent.IsDryRun));
	}

	/// <summary>
	/// Verifies that a configuration send that the write gate of the session refuses is one Denied event with the reason code of the gate, with the marker when the call is a dry run and without it when it is not.
	/// </summary>
	/// <param name="dryRun">Whether the call is a dry run.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Client_SendConfigAsync_UnderADenyingGate_WritesOneDeniedAuditEvent_WithTheMarkerOfTheCall(bool dryRun)
	{
		// Arrange
		RecordingAuditSink sink = new();
		RecordingGate gate = new("hostname lab1");
		using ClientRig rig = IosRig(sink, gate: gate);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(Target, ["hostname lab1"], new ConfigOptions { DryRun = dryRun }, Ct));

		// Assert
		Assert.Single(gate.Requests);
		AuditEvent auditEvent = Assert.Single(sink.Events);
		Assert.Equal(DeviceOperationKind.SendConfig, auditEvent.Kind);
		Assert.Equal(AuditOutcome.Denied, auditEvent.Outcome);
		Assert.Equal(DENIED_CODE, auditEvent.ReasonCode);
		Assert.Equal(dryRun, auditEvent.IsDryRun);
	}

	/// <summary>
	/// Verifies that a domain that fails closed writes both events of a configuration send, the Started event and the event of its end, with the marker when the call is a dry run and without it when it is not.
	/// </summary>
	/// <param name="dryRun">Whether the call is a dry run.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Client_SendConfigAsync_UnderFailClosed_WritesTheStartedAndTheEndEvent_WithTheMarkerOfTheCall(bool dryRun)
	{
		// Arrange
		RecordingAuditSink sink = new();
		using ClientRig rig = IosRig(sink, AuditFailureMode.FailClosed);

		// Act
		_ = await rig.Client.SendConfigAsync(Target, ["hostname lab1"], new ConfigOptions { DryRun = dryRun }, Ct);

		// Assert
		Assert.Equal([AuditOutcome.Started, AuditOutcome.Succeeded], sink.Events.Select(static auditEvent => auditEvent.Outcome));
		Assert.Equal([1L, 2L], sink.Events.Select(static auditEvent => auditEvent.Sequence));
		Assert.All(sink.Events, auditEvent => Assert.Equal(dryRun, auditEvent.IsDryRun));
	}

	#endregion
}

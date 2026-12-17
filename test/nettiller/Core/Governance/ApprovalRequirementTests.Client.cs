// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class ApprovalRequirementTests
{
	/// <summary>
	/// Verifies that the approval hook of a request that a policy wants approved reads the code of the policy, and is given the code of no policy for a request that none asked about.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenAPolicyRequiresApproval_TheHookReadsTheCode_AndIsNotToldForAPlainRequest()
	{
		// Arrange
		ManualTimeProvider time = new();
		List<string?> seen = [];
		RecordingApprovalHook hook = new()
		{
			Handler = (context, _) =>
			{
				seen.Add(context.ApprovalReasonCodes is [string first, ..] ? first : null);
				return ValueTask.FromResult(ApprovalDecision.Approve(context.ApprovalReasonCodes));
			},
		};
		RecordingCommandPolicy approver = new() { Decision = CommandPolicyDecision.RequireApproval("policy.change-window") };
		RecordingCommandPolicy allower = new();
		using ClientRig asked = new(filters: [Filter(time, hook)], time: time, policies: [approver]);
		using ClientRig plain = new(filters: [Filter(time, hook)], time: time, policies: [allower]);

		// Act
		CommandResult result = await asked.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		_ = await plain.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(["policy.change-window", null], seen);
	}

	/// <summary>
	/// Verifies that the write gate sees the codes that the hooks confirmed when they approved a request that a policy wanted approved, and that the command then reaches the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheHooksApproveTheCode_TheWriteGateSeesTheGrant()
	{
		// Arrange
		ManualTimeProvider time = new();
		WriteGateSpy gate = new();
		RecordingCommandPolicy approver = new() { Decision = CommandPolicyDecision.RequireApproval("policy.change-window") };
		using ClientRig rig = new(filters: [Filter(time, Echoing())], time: time, policies: [approver], writeGate: gate);

		// Act
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		WriteGateRequest request = Assert.Single(gate.Requests, static request => request.Writes.Any(static write => write.Text == "uname -r"));
		Assert.Equal(["policy.change-window"], request.Operation!.ApprovedReasonCodes);
		Assert.Contains(Assert.Single(rig.Transports.Transports).Writes, static write => write.Contains("uname -r", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a request that a policy wants approved and a hook refuses is refused with the code of the hook, before anything is opened, taken or sent, and that the write gate is never asked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenTheHookRefusesAnApprovedRequest_SendsNothing()
	{
		// Arrange
		ManualTimeProvider time = new();
		WriteGateSpy gate = new();
		RecordingApprovalHook hook = new() { Decision = ApprovalDecision.Deny("change-window.closed") };
		RecordingCommandPolicy approver = new() { Decision = CommandPolicyDecision.RequireApproval("policy.change-window") };
		using ClientRig rig = new(filters: [Filter(time, hook)], time: time, policies: [approver], writeGate: gate);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Contains("reason code: change-window.closed", refusal.Message, StringComparison.Ordinal);
		Assert.Empty(rig.Transports.Requests);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(gate.Requests);
	}

	/// <summary>
	/// Verifies that a request that a policy wants approved is refused with the fixed text and the code when no approval hook is registered, is recorded by the audit as denied with that code, and opens and sends nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WhenAPolicyRequiresApprovalAndNoHookExists_IsRefused_AndAudited()
	{
		// Arrange
		ManualTimeProvider time = new();
		RecordingAuditSink sink = new();
		RecordingCommandPolicy approver = new() { Decision = CommandPolicyDecision.RequireApproval("policy.change-window") };
		using ClientRig rig = new(filters: [new AuditOperationFilter([sink], time, TimeSpan.FromSeconds(10))], time: time, policies: [approver]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Equal(UNAVAILABLE_TEXT, refusal.Message);
		AuditEvent denied = Assert.Single(sink.Events);
		Assert.Equal(AuditOutcome.Denied, denied.Outcome);
		Assert.Equal("policy.approval-unavailable", denied.ReasonCode);
		Assert.Empty(rig.Transports.Requests);
		Assert.Empty(rig.Leases.Requests);
	}

	/// <summary>
	/// Verifies that every client member that asks the policies (a command, a batch, a configuration send and a configuration read with a command) refuses a request that a policy wants approved when no approval hook exists.
	/// </summary>
	/// <param name="member">The name of the client member.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("SendCommandAsync")]
	[InlineData("SendCommandsAsync")]
	[InlineData("SendConfigAsync")]
	[InlineData("GetConfigAsync")]
	public async Task EveryMemberThatAsksThePolicies_WhenAPolicyRequiresApprovalAndNoHookExists_IsRefused(string member)
	{
		// Arrange
		RecordingCommandPolicy approver = new() { Decision = CommandPolicyDecision.RequireApproval("policy.change-window") };
		using ClientRig rig = new(policies: [approver]);
		Task Call() => member switch
		{
			"SendCommandAsync" => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct),
			"SendCommandsAsync" => rig.Client.SendCommandsAsync(Target, ["uname -r"], cancellationToken: Ct),
			"SendConfigAsync" => rig.Client.SendConfigAsync(CiscoTarget, ["interface Gi0/1"], cancellationToken: Ct),
			_ => rig.Client.GetConfigAsync(Target, ConfigSource.Running, new ConfigRetrievalOptions { Command = "uname -r" }, Ct),
		};

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(Call);

		// Assert
		Assert.Equal(UNAVAILABLE_TEXT, refusal.Message);
		Assert.Empty(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies that a request that no policy asked about does not see a grant at the write gate even when a hook allowed it, and that a caller-defined operation, which no policy judges, is not granted either: the write gate tells an approved write from one nobody was asked about.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ExecuteAsync_WhenNoPolicyAskedForApproval_TheWriteGateSeesNoGrant_EvenThoughAHookAllowed()
	{
		// Arrange
		ManualTimeProvider time = new();
		WriteGateSpy gate = new();
		RecordingApprovalHook hook = new();
		RecordingCommandPolicy approver = new() { Decision = CommandPolicyDecision.RequireApproval("policy.change-window") };
		using ClientRig rig = new(filters: [Filter(time, hook)], time: time, policies: [approver], writeGate: gate);

		// Act
		_ = await rig.Client.ExecuteAsync(Target, (session, token) => session.SendCommandAsync("uname -r", null, token), Ct);

		// Assert
		Assert.Empty(approver.Evaluations);
		Assert.Empty(Assert.Single(hook.Contexts).ApprovalReasonCodes);
		WriteGateRequest request = Assert.Single(gate.Requests, static request => request.Writes.Any(static write => write.Text == "uname -r"));
		Assert.Empty(request.Operation!.ApprovedReasonCodes);
	}

	/// <summary>
	/// Verifies that the grant needs every hook: with two hooks, the second of which refuses, the call is refused, both hooks have seen the code, and the write gate is never asked, so a grant is never made while a hook is still to answer.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithTwoHooks_NeedsBothToAllow()
	{
		// Arrange
		ManualTimeProvider time = new();
		WriteGateSpy gate = new();
		RecordingApprovalHook first = Echoing();
		RecordingApprovalHook second = new() { Decision = ApprovalDecision.Deny("second.refused") };
		RecordingCommandPolicy approver = new() { Decision = CommandPolicyDecision.RequireApproval("policy.change-window") };
		using ClientRig rig = new(filters: [Filter(time, first, second)], time: time, policies: [approver], writeGate: gate);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Contains("second.refused", refusal.Message, StringComparison.Ordinal);
		Assert.Equal(["policy.change-window"], Assert.Single(first.Contexts).ApprovalReasonCodes);
		Assert.Equal(["policy.change-window"], Assert.Single(second.Contexts).ApprovalReasonCodes);
		Assert.Empty(gate.Requests);
	}
}

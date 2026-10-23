// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <content>
/// A gate that answers allowed and asks for approval in one decision: every reader of the answer treats it as a request for approval that a gate can never have granted, so the write is refused.
/// </content>
public sealed partial class SessionWriteGateTests
{
	private const string APPROVAL_CODE = "gate.change-window";

	private static CommandPolicyDecision Contradictory() => new() { Allowed = true, RequiresApproval = true, ReasonCode = APPROVAL_CODE };

	private static RecordingGate ContradictoryGate() => new((_, _) => ValueTask.FromResult(Contradictory()));

	/// <summary>
	/// Verifies that a write of a session is refused, and nothing is written to the device, when the gate answers allowed and asks for approval.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_UnderAGateThatAnswersAllowedAndRequiresApproval_IsRefused_AndWritesNothing()
	{
		// Arrange
		RecordingGate gate = ContradictoryGate();
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("show clock", null, Ct));

		// Assert
		Assert.Contains($"reason code: {APPROVAL_CODE}", refusal.Message, StringComparison.Ordinal);
		_ = Assert.Single(gate.Requests);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that an upload is refused before anything is opened when the gate answers allowed and asks for approval.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TransferFileAsync_Upload_UnderAGateThatAnswersAllowedAndRequiresApproval_IsRefused_AndOpensNothing()
	{
		// Arrange
		RecordingGate gate = ContradictoryGate();
		using TransferRig rig = new("linux", gate);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.TransferFileAsync(Target, UploadOf(LINUX_PATH), Ct));

		// Assert
		Assert.Contains($"reason code: {APPROVAL_CODE}", refusal.Message, StringComparison.Ordinal);
		_ = Assert.Single(gate.Requests);
		Assert.Empty(rig.Sessions.Connections);
		Assert.Empty(rig.Channel.Uploads);
		Assert.Empty(rig.Linux.Files);
	}

	/// <summary>
	/// Verifies that the composition of gates stops at a gate that answers allowed and asks for approval and returns that answer as a refusal, the same as for a denial: a gate behind it is not asked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task CompositeGate_StopsAtAGateThatAnswersAllowedAndRequiresApproval_AndDoesNotAskTheNext()
	{
		// Arrange
		RecordingGate allowing = new();
		RecordingGate contradictory = ContradictoryGate();
		RecordingGate behind = new();
		CompositeSessionWriteGate composite = new([allowing, contradictory, behind]);
		WriteGateRequest request = SessionWriteGates.RequestOf([new GatedWrite { Kind = WriteKind.Command, Text = "show clock" }], "cisco_ios", operation: null);

		// Act
		CommandPolicyDecision decision = await composite.EvaluateAsync(request, Ct);

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal(APPROVAL_CODE, decision.ReasonCode);
		_ = Assert.Single(allowing.Requests);
		_ = Assert.Single(contradictory.Requests);
		Assert.Empty(behind.Requests);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class DeviceSessionDryRunTests
{
	#region Through the client

	/// <summary>
	/// Verifies that a command policy of the client denies a dry run as it denies a send: the refusal is raised before a lease is taken or a session is opened, and the policy was asked about the command.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendCommandAsync_WithDryRun_UnderADenyingPolicy_IsDeniedBeforeAnythingIsOpened()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("policy.denied") };
		using ClientRig rig = new(policies: [policy]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "reload", new CommandOptions { DryRun = true }, Ct));

		// Assert
		Assert.Contains("reason code: policy.denied", refusal.Message, StringComparison.Ordinal);
		(DeviceOperationKind kind, string[] commands) = Assert.Single(policy.Evaluations);
		Assert.Equal(DeviceOperationKind.SendCommand, kind);
		Assert.Equal(["reload"], commands);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Transports);
	}

	/// <summary>
	/// Verifies that a command policy of the client denies the dry run of a configuration send before a lease is taken or a session is opened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendConfigAsync_WithDryRun_UnderADenyingPolicy_IsDeniedBeforeAnythingIsOpened()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("policy.denied") };
		using ClientRig rig = new(policies: [policy]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(Target, ["reload"], new ConfigOptions { DryRun = true, ErrorPattern = string.Empty }, Ct));

		// Assert
		Assert.Contains("reason code: policy.denied", refusal.Message, StringComparison.Ordinal);
		(DeviceOperationKind kind, string[] commands) = Assert.Single(policy.Evaluations);
		Assert.Equal(DeviceOperationKind.SendConfig, kind);
		Assert.Equal(["reload"], commands);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Transports);
	}

	/// <summary>
	/// Verifies that a dry run through the client still takes and releases a lease and opens a session, that none of the text of the command reaches the device, and that the result is the planned one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendCommandAsync_WithDryRun_TakesALeaseAndSendsNoTextOfTheCommand()
	{
		// Arrange
		using ClientRig rig = new();

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r  ", new CommandOptions { DryRun = true }, Ct);

		// Assert
		Assert.True(result.IsDryRun);
		Assert.Equal("uname -r", result.PlannedText);
		Assert.Equal(string.Empty, result.Output);
		Assert.Single(rig.Leases.Requests);
		Assert.Equal(1, rig.Leases.Releases);
		ScriptedDeviceTransport transport = Assert.Single(rig.Transports.Transports);
		Assert.DoesNotContain(transport.Writes, static write => write.Contains("uname", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a batch with the option plans every command of it, in order, over one session, and sends none.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendCommandsAsync_WithDryRun_PlansEveryCommandAndSendsNone()
	{
		// Arrange
		using ClientRig rig = new();

		// Act
		IReadOnlyList<CommandResult> results = await rig.Client.SendCommandsAsync(Target, ["uname -r", "id  "], new CommandOptions { DryRun = true }, Ct);

		// Assert
		Assert.Equal(["uname -r", "id"], results.Select(static result => result.PlannedText));
		Assert.All(results, static result => Assert.True(result.IsDryRun));
		ScriptedDeviceTransport transport = Assert.Single(rig.Transports.Transports);
		Assert.DoesNotContain(transport.Writes, static write => write.Contains("uname", StringComparison.Ordinal) || write.TrimEnd() == "id");
	}

	/// <summary>
	/// Verifies that a gate of the client denies a dry run: the gate of the container reaches the session the client opens, and the refusal leaves the device without any text of the command.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Client_SendCommandAsync_WithDryRun_UnderADenyingGate_IsDenied()
	{
		// Arrange
		RecordingGate gate = new("uname -r");
		using ClientRig rig = new(writeGate: gate);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendCommandAsync(Target, "uname -r", new CommandOptions { DryRun = true }, Ct));

		// Assert
		Assert.Contains($"reason code: {DENIED_CODE}", refusal.Message, StringComparison.Ordinal);
		Assert.Single(gate.Requests);
		ScriptedDeviceTransport transport = Assert.Single(rig.Transports.Transports);
		Assert.DoesNotContain(transport.Writes, static write => write.Contains("uname", StringComparison.Ordinal));
	}

	#endregion
}

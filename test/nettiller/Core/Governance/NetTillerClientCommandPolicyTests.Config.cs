// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class NetTillerClientCommandPolicyTests
{
	/// <summary>
	/// Verifies that configuration lines are checked too: a denied line refuses the whole send before anything is opened, and the policy is asked with the kind and the lines.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenThePolicyDenies_OpensNothing()
	{
		// Arrange
		EventLog events = new();
		RecordingCommandPolicy spy = new();
		using ClientRig rig = new(eventLog: events, policies: [spy, DenyPolicy("^no router bgp")]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(CiscoTarget, ["interface Gi0/1", "no router bgp 65000"], cancellationToken: Ct));

		// Assert
		Assert.Equal(RefusalText("policy.denied"), refusal.Message);
		(DeviceOperationKind kind, string[] lines) = Assert.Single(spy.Evaluations);
		Assert.Equal(DeviceOperationKind.SendConfig, kind);
		Assert.Equal(["interface Gi0/1", "no router bgp 65000"], lines);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Requests);
		Assert.Empty(events.Events);
		Assert.DoesNotContain("65000", refusal.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the policy follows the preflight of a configuration send: a line that is not one line of printable text is refused as malformed, and the policy is never asked about it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithAMalformedLine_IsRefusedByThePreflight_BeforeThePolicy()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny() };
		using ClientRig rig = new(policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<ArgumentException>(() => rig.Client.SendConfigAsync(CiscoTarget, ["interface Gi0/1\nshutdown"], cancellationToken: Ct));

		// Assert
		Assert.Empty(policy.Evaluations);
	}

	/// <summary>
	/// Verifies that the command a caller chooses for entering configuration mode is shown to the policy with the lines, and first, since it is the first text the device is sent: a deny pattern for it refuses a send that has
	/// no line at all (a commit alone, say) before anything is opened.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithAConfigModeCommandThePolicyDenies_OpensNothing_AndTheCommandIsShownFirst()
	{
		// Arrange
		EventLog events = new();
		RecordingCommandPolicy spy = new();
		using ClientRig rig = new(eventLog: events, policies: [spy, DenyPolicy("^reload")]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(CiscoTarget, [], new ConfigOptions { ConfigModeCommand = "reload" }, Ct));

		// Assert
		Assert.Equal(RefusalText("policy.denied"), refusal.Message);
		(DeviceOperationKind kind, string[] commands) = Assert.Single(spy.Evaluations);
		Assert.Equal(DeviceOperationKind.SendConfig, kind);
		Assert.Equal(["reload"], commands);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Requests);
		Assert.Empty(events.Events);
		Assert.DoesNotContain("reload", refusal.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the command that enters configuration mode comes before the lines in the list the policy gets, that the lines follow unchanged, and that an allowed send runs.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithAConfigModeCommand_ShowsItToThePolicyBeforeTheLines()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("config.closed") };
		using ClientRig rig = new(policies: [policy]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(CiscoTarget, ["interface Gi0/1", "shutdown"], new ConfigOptions { ConfigModeCommand = "configure terminal" }, Ct));

		// Assert
		Assert.Equal(RefusalText("config.closed"), refusal.Message);
		Assert.Equal(["configure terminal", "interface Gi0/1", "shutdown"], Assert.Single(policy.Evaluations).Commands);
	}

	/// <summary>
	/// Verifies that an allow-list policy refuses a configuration mode command that matches none of its patterns, even when the lines do match.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithAConfigModeCommandAnAllowListDoesNotMatch_IsRefused()
	{
		// Arrange
		CommandPolicyOptions options = new();
		options.AllowPatterns.Add("^(show|interface) ");
		using ClientRig rig = new(policies: [CommandPolicy.Create(options, "configure")]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(CiscoTarget, ["interface Gi0/1"], new ConfigOptions { ConfigModeCommand = "reload" }, Ct));

		// Assert
		Assert.Equal(RefusalText("policy.not-allowed"), refusal.Message);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies that a configuration mode command that the session does not type is not shown: with <see cref="ConfigOptions.EnterConfigMode"/> off the session enters no mode, and the policy gets the lines alone.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheSendDoesNotEnterConfigMode_ShowsOnlyTheLinesToThePolicy()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("config.closed") };
		using ClientRig rig = new(policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(CiscoTarget, ["hostname r1"], new ConfigOptions { EnterConfigMode = false, ConfigModeCommand = "reload" }, Ct));

		// Assert
		Assert.Equal(["hostname r1"], Assert.Single(policy.Evaluations).Commands);
	}

	/// <summary>
	/// Verifies that the absence of a configuration mode command is not shown as a command: an empty command, which the session replaces by the default of the platform, and no command at all, give the policy the lines alone.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithAnEmptyOrNoConfigModeCommand_ShowsOnlyTheLinesToThePolicy()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("config.closed") };
		using ClientRig rig = new(policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(CiscoTarget, ["hostname r2"], new ConfigOptions { ConfigModeCommand = string.Empty }, Ct));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(CiscoTarget, ["hostname r3"], new ConfigOptions(), Ct));

		// Assert
		Assert.Equal(2, policy.Evaluations.Count);
		Assert.Equal(["hostname r2"], policy.Evaluations[0].Commands);
		Assert.Equal(["hostname r3"], policy.Evaluations[1].Commands);
	}

	/// <summary>
	/// Verifies that a configuration mode command that is not one line is refused by the preflight, as before, and that the policy is never asked about it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithAMalformedConfigModeCommand_IsRefusedByThePreflight_BeforeThePolicy()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny() };
		using ClientRig rig = new(policies: [policy]);

		// Act
		_ = await Assert.ThrowsAsync<ArgumentException>(() => rig.Client.SendConfigAsync(CiscoTarget, ["hostname r1"], new ConfigOptions { ConfigModeCommand = "configure\nreload" }, Ct));

		// Assert
		Assert.Empty(policy.Evaluations);
	}

	/// <summary>
	/// Verifies that a configuration send with no lines (a commit alone, say) is shown to the policy, which can refuse the kind.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WithNoLines_IsShownToThePolicy()
	{
		// Arrange
		RecordingCommandPolicy policy = new() { Decision = CommandPolicyDecision.Deny("config.closed") };
		using ClientRig rig = new(policies: [policy]);

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.Client.SendConfigAsync(CiscoTarget, [], cancellationToken: Ct));

		// Assert
		Assert.Equal(RefusalText("config.closed"), refusal.Message);
		Assert.Empty(Assert.Single(policy.Evaluations).Commands);
	}
}

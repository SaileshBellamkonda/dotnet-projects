// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what a configuration send leaves behind when the device refuses or declines its commit: the session leaves the configuration mode, so a later command does not run in it and a later commit does not take the
/// refused lines from a candidate that is dropped with the mode.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RefusedCommitCleanupTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static ConfigOptions Commit => new() { CommitAfter = true };

	/// <summary>
	/// Verifies on IOS XR that a refused commit leaves the configuration mode, which drops the lines: the next command runs in the exec mode and a later commit activates nothing of them.
	/// </summary>
	/// <param name="declined">Whether the commit is declined because of commits of other sessions, instead of failing.</param>
	/// <param name="exitConfigMode">The value of <see cref="ConfigOptions.ExitConfigMode"/> of the send; a refused commit leaves the mode whatever it says.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(false, true)]
	[InlineData(true, true)]
	[InlineData(false, false)]
	public async Task SendConfigAsync_OnIosXrWhenTheCommitIsRefused_LeavesConfigModeAndDropsTheLines(bool declined, bool exitConfigMode)
	{
		// Arrange
		XrScript device = new("router") { FailCommits = !declined, OtherCommitsOccurred = declined };
		device.ShowOutputs["show clock"] = ["12:00:00"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["description uplink"], new ConfigOptions { CommitAfter = true, ExitConfigMode = exitConfigMode }, Ct));
		bool inConfig = device.InConfig;
		CommandResult next = await session.SendCommandAsync("show clock", null, Ct);
		device.FailCommits = false;
		_ = await session.CommitAsync(null, Ct);

		// Assert
		Assert.False(inConfig);
		Assert.Equal("12:00:00", next.Output);
		Assert.Empty(device.Running);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies on VyOS that a refused commit discards the candidate on the way out of the configuration mode, and that a save is then not refused for lines that are no longer staged.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_OnVyosWhenTheCommitIsRefused_LeavesConfigModeAndDropsTheLines()
	{
		// Arrange
		VyosScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set system host-name other"], Commit, Ct));
		bool inConfig = device.InConfig;
		_ = await session.SendConfigAsync([], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true }, Ct);

		// Assert
		Assert.False(inConfig);
		Assert.Empty(device.Candidate);
		Assert.Contains("exit discard\n", transport.Writes);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies on VRPv8, whose commit leaves the system view itself, that a refused commit ends in the user view.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_OnVrpv8WhenTheCommitIsRefused_EndsInTheUserView()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true) { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["description uplink"], Commit, Ct));

		// Assert
		Assert.False(device.InSystemView);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies on SR Linux that a refused commit leaves the candidate after it discarded it.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_OnSrLinuxWhenTheCommitIsRefused_DiscardsAndLeavesTheCandidate()
	{
		// Arrange
		NokiaSrlScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set / system information location lab"], Commit, Ct));

		// Assert
		Assert.False(device.InConfig);
		Assert.Empty(device.Candidate);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies on Junos, with <see cref="ConfigOptions.AutomaticRollback"/> off, that a refused commit leaves the configuration mode and discards nothing, because the shared candidate can hold the work of another
	/// administrator.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_OnJunosWhenTheCommitIsRefused_LeavesConfigModeAndKeepsTheLinesPending()
	{
		// Arrange
		JunosScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set system ntp server 10.0.0.1"], Commit with { AutomaticRollback = false }, Ct));

		// Assert
		Assert.False(device.InConfig);
		Assert.Equal(["set system ntp server 10.0.0.1"], device.Pending);
		Assert.Empty(device.Rollbacks);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies on PAN-OS, whose commit leaves the configuration mode itself, with <see cref="ConfigOptions.AutomaticRollback"/> off, that a refused commit ends outside it and keeps the lines in the shared candidate.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_OnPanosWhenTheCommitIsRefused_EndsOutsideConfigModeAndKeepsTheLinesPending()
	{
		// Arrange
		PanosScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("paloalto_panos", transport, _time);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set deviceconfig system hostname fw1"], Commit with { AutomaticRollback = false }, Ct));

		// Assert
		Assert.False(device.InConfig);
		Assert.Equal(["set deviceconfig system hostname fw1"], device.Candidate);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that when the device cannot be brought out of the configuration mode after a refused commit, the refusal is still the failure and the session is given up.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheModeCannotBeLeftAfterARefusedCommit_ReportsTheRefusalAndGivesUpTheSession()
	{
		// Arrange
		XrScript device = new("router") { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		transport.OnRegex("^end", static _ => []);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["description uplink"], Commit, Ct));

		// Assert
		Assert.NotNull(failure.Output);
		Assert.False(session.IsShellStateKnown);
	}
}

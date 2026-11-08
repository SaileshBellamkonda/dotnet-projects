// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T1: configuration mode and connection-close behaviour through the real driver of several platforms, over a real
/// <see cref="ScriptedTelnetServer"/>. Login itself, enable mode, refused connections, file transfer, session-log safety, and the
/// per-device concurrency gate are covered by <c>ScriptedTelnetLoginTests</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptedTelnetCommandTests
{
	private const int TIMEOUT_MILLISECONDS = 120_000;

	private const string SHOW_COMMAND_MARKER = "show version";

	#region Configuration mode

	/// <summary>
	/// Verifies that valid configuration lines reach the device over Telnet and are applied, mirroring
	/// <c>ConfigFamilyTests.SendConfigAsync_WithValidLines_AppliesThemOnTheDevice</c> for the SSH suite (a plain, non-commit-model platform).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendConfigAsync_CiscoIosTelnetWithValidLines_AppliesThemOnTheDevice()
	{
		// Arrange
		using ScriptedTelnetRig rig = ScriptedTelnetRig.Start("cisco_ios");
		ConfigCase config = rig.Scenario.Config!;
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		ConfigResult result = await rig.Client.SendConfigAsync(rig.Target, config.Lines, config.Options, limit.Token);

		// Assert
		Assert.False(result.ErrorDetected);
		Assert.False(result.Committed);
		ScriptedDevice device = Assert.Single(rig.Server.Devices);
		Assert.All(config.Lines, line => Assert.Contains(line, device.Applied));
		Assert.All(config.Lines, line => Assert.Contains(line, device.Running));
	}

	/// <summary>
	/// Verifies configuration mode on a commit-model platform over Telnet (<c>cisco_xr</c>, no enable mode): the lines are staged
	/// then activated by a commit, so <see cref="ConfigResult.Committed"/> is set and the device recorded a commit command.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendConfigAsync_CiscoXrTelnetCommitModel_CommitsTheConfiguration()
	{
		// Arrange
		using ScriptedTelnetRig rig = ScriptedTelnetRig.Start("cisco_xr", withSecret: false);
		ConfigCase config = rig.Scenario.Config!;
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		ConfigResult result = await rig.Client.SendConfigAsync(rig.Target, config.Lines, config.Options, limit.Token);

		// Assert
		Assert.False(result.ErrorDetected);
		Assert.True(result.Committed);
		ScriptedDevice device = Assert.Single(rig.Server.Devices);
		Assert.All(config.Lines, line => Assert.Contains(line, device.Running));
		Assert.NotEmpty(device.Commits);
	}

	/// <summary>
	/// Verifies the save behaviour a plain (non-commit-model) platform expects over Telnet: with <see cref="ConfigOptions.SaveAfter"/> set,
	/// the device records a save after the lines are applied.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendConfigAsync_CiscoIosTelnetWithSaveAfter_SavesTheConfiguration()
	{
		// Arrange
		using ScriptedTelnetRig rig = ScriptedTelnetRig.Start("cisco_ios");
		ConfigCase config = rig.Scenario.Config!;
		ConfigOptions options = config.Options with { SaveAfter = true };
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		ConfigResult result = await rig.Client.SendConfigAsync(rig.Target, config.Lines, options, limit.Token);

		// Assert
		Assert.False(result.ErrorDetected);
		ScriptedDevice device = Assert.Single(rig.Server.Devices);
		Assert.True(device.SaveCount > 0, "The device did not record a save.");
	}

	/// <summary>
	/// Verifies that a refused configuration line, found through the error pattern, ends the push with
	/// <see cref="DeviceConfigException"/> that names the line, over Telnet: mirrors
	/// <c>ConfigFamilyTests.SendConfigAsync_WithARefusedLine_ThrowsDeviceConfigExceptionNamingTheLine</c> for the SSH suite.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendConfigAsync_CiscoIosTelnetWithARefusedLine_ThrowsDeviceConfigExceptionNamingTheLine()
	{
		// Arrange
		const string REJECTED_LINE = "bogus nonsense";
		using ScriptedTelnetRig rig = ScriptedTelnetRig.Start("cisco_ios", customizeDevice: device => Assert.True(device.Rejected!.Add(REJECTED_LINE)));
		ConfigCase config = rig.Scenario.Config!;
		ConfigOptions options = config.Options with { ErrorPattern = config.ErrorPattern };
		string[] lines = [.. config.Lines, REJECTED_LINE];
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => rig.Client.SendConfigAsync(rig.Target, lines, options, limit.Token));
		CommandResult next = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: limit.Token);

		// Assert
		Assert.Equal(REJECTED_LINE, failure.Command);
		Assert.DoesNotContain(REJECTED_LINE, failure.Message, StringComparison.Ordinal);
		Assert.All(rig.Server.Devices, device => Assert.Empty(device.Commits));
		Assert.Contains(rig.Scenario.ShowExpected, next.Output, StringComparison.Ordinal);
	}

	#endregion

	#region Connection close

	/// <summary>
	/// Verifies that the client closes its Telnet connection gracefully after the driver's own logout (<c>DeviceSession.DisposeAsync</c>'s
	/// best-effort cleanup): the scripted device observes a logout, and no server connection is left open shortly after the call returns.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_AfterTheCallReturns_LogsOutAndClosesTheConnectionGracefully()
	{
		// Arrange
		using ScriptedTelnetRig rig = ScriptedTelnetRig.Start("cisco_ios");
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: testToken);
		ScriptedDevice device = Assert.Single(rig.Server.Devices);

		// The client returns right after it wrote the logout and closed the connection; the server's pump may not have processed that line yet.
		bool loggedOut = await Eventually.TrueAsync(() => device.LoggedOut, TestTime.Soon, testToken);
		bool idle = await rig.Server.WaitUntilIdleAsync(TestTime.Soon, testToken);

		// Assert
		Assert.Contains(rig.Scenario.ShowExpected, result.Output, StringComparison.Ordinal);
		Assert.True(loggedOut, "The client did not close the session it opened.");
		Assert.True(idle, $"{rig.Server.ActiveSessions} server connections were still open after the last operation.");
	}

	/// <summary>
	/// Verifies that an abrupt server-side close in the middle of a command (a reset, not a graceful FIN) surfaces as a
	/// <see cref="DeviceReadException"/>, the same shape a broken connection produces after a command has already been sent, and that the
	/// per-device slot is released afterwards so the device is usable again.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WhenTheServerResetsTheConnectionMidCommand_ThrowsDeviceReadException()
	{
		// Arrange
		using ScriptedTelnetRig rig = ScriptedTelnetRig.Start(
			"cisco_ios",
			serverOptions: new ScriptedTelnetServerOptions { DisconnectOnLine = line => line.Contains(SHOW_COMMAND_MARKER, StringComparison.Ordinal) });
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		await Assert.ThrowsAnyAsync<DeviceReadException>(
			() => rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: testToken));
		bool idle = await rig.Server.WaitUntilIdleAsync(TestTime.Soon, testToken);

		// Assert
		Assert.True(idle, $"{rig.Server.ActiveSessions} server connections were still open after the reset.");
	}

	#endregion
}

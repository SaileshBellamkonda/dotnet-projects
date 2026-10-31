// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Scripted-transcript tests of the <c>cisco_nxos</c> driver that read nothing of the internals of the core: the sending of a command with the line ends and the escape sequences of the platform, the lines of a configuration set, the configuration read, the refusal of a commit, the close in each mode, the template platform, and the Telnet session.
/// </summary>
/// <remarks>
/// The expected write sequences are the product's own requirements for sending commands, configuration and logout. The tests that read the driver or the base prompt that the session found, or the privileged, configuration-mode and save entry points of the session, are in the test project of the core.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoNxosSessionTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Line-feed normalization and ANSI

	/// <summary>
	/// Verifies that command output with NX-OS line endings comes back with single line feeds.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithNxosLineEndings_ReturnsCleanOutput()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		device.ShowOutputs["show version"] = ["Cisco Nexus Operating System (NX-OS) Software", "  BIOS: version 05.33\r\r\n\r  NXOS: version 9.3(8)"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal(["\n", "show version\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("Cisco Nexus Operating System (NX-OS) Software\n  BIOS: version 05.33\n  NXOS: version 9.3(8)", result.Output);
		Assert.Equal("switch#", result.Prompt);
	}

	/// <summary>
	/// Verifies that ANSI escape sequences are stripped because the driver enables it during preparation.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAnsiEscapeSequences_StripsThem()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		device.ShowOutputs["show clock"] = ["\u001b[8D\u001b[K12:00:00.000 UTC"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		Assert.Equal("12:00:00.000 UTC", result.Output);
	}

	#endregion

	#region Modes

	/// <summary>
	/// Verifies that entering configuration mode from user mode fails with a mode exception.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_FromUserMode_ThrowsDeviceModeException()
	{
		// Arrange
		NxosScript device = new("switch");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnterConfigModeAsync(null, Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
	}

	#endregion

	#region Sending configuration lines

	/// <summary>
	/// Verifies the exact writes of a configuration set: enter, each command, exit.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommands_EntersSendsAndExitsConfigMode()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["interface Ethernet1/1", "description uplink"], null, Ct);

		// Assert
		Assert.Equal(
			["\n", "configure terminal\n", "\n", "interface Ethernet1/1\n", "description uplink\n", "\n", "end\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(["interface Ethernet1/1", "description uplink"], device.AppliedConfig);
		Assert.False(device.InConfig);
		Assert.False(result.Saved);
		Assert.False(result.Committed);
	}

	/// <summary>
	/// Verifies that a matched error pattern stops the send, leaves configuration mode, and reports the offending line.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenErrorPatternMatches_ThrowsDeviceConfigExceptionAndLeavesConfigMode()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		device.RejectedConfig.Add("bogus command");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);
		ConfigOptions options = new() { ErrorPattern = "% Invalid command" };

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["interface Ethernet1/1", "bogus command", "description never sent"], options, Ct));

		// Assert
		Assert.Equal("bogus command", exception.Command);
		Assert.Equal("% Invalid command", exception.MatchedError);
		Assert.DoesNotContain("bogus command", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("description never sent\n", transport.Writes);
		Assert.False(device.InConfig);
		Assert.Equal(["interface Ethernet1/1"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that the line with which NX-OS refuses an interface it does not have, in the form a recording shows it, rejects the configuration line.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheReplyIsAnErrorLine_ThrowsDeviceConfigException()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);
		transport.On("interface ethernet1/1\n", "interface ethernet1/1\r\r\nError: Invalid range: Ethernet1/1\r\n\rswitch(config)# ");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["interface ethernet1/1", "description never sent"], null, Ct));

		// Assert
		Assert.Equal("interface ethernet1/1", exception.Command);
		Assert.Equal("Error:", exception.MatchedError);
		Assert.DoesNotContain("description never sent\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that the word counts as a rejection only where it starts a line of the reply to a configuration line: the output of a command is not judged, and neither is a configuration reply that holds the word further on.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithErrorLinesInTheOutput_Succeeds()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		device.ShowOutputs["show logging"] = ["Error: a message of the log", "  Error: an indented one"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);
		transport.On("logging note\n", "logging note\r\r\nNote: the last Error: was cleared\r\nswitch(config)# ");

		// Act
		CommandResult shown = await session.SendCommandAsync("show logging", null, Ct);
		ConfigResult configured = await session.SendConfigAsync(["logging note"], null, Ct);

		// Assert
		Assert.Contains("Error: a message of the log", shown.Output, StringComparison.Ordinal);
		Assert.Contains("last Error: was cleared", configured.Output, StringComparison.Ordinal);
	}

	#endregion

	#region Save, commit, and retrieval

	/// <summary>
	/// Verifies that NX-OS has no commit model.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnNxos_ThrowsDeviceUnsupportedException()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => commit);
	}

	/// <summary>
	/// Verifies that the running and startup configurations are retrieved with the Cisco commands.
	/// </summary>
	[Theory]
	[InlineData(ConfigSource.Running, "show running-config")]
	[InlineData(ConfigSource.Startup, "show startup-config")]
	public async Task GetConfigAsync_WithSource_SendsTheShowCommand(ConfigSource source, string command)
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		device.ShowOutputs[command] = ["!Command: " + command, "hostname switch"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);

		// Act
		string config = await session.GetConfigAsync(source, Ct);

		// Assert
		Assert.Equal("!Command: " + command + "\nhostname switch", config);
	}

	#endregion

	#region Cleanup

	/// <summary>
	/// Verifies that disposing right after the open, whose last prompt still shows the privileged mode, logs out with <c>exit</c> at once: the mode is known, so no Enter
	/// asks for it first.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InPrivilegedMode_WritesExitAtOnce()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["exit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that disposing while in configuration mode leaves it before logging out.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InConfigMode_LeavesConfigModeThenLogsOut()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.False(device.InConfig);
		Assert.Contains("end\n", transport.Writes);
		Assert.Equal("exit\n", transport.Writes[^1]);
		Assert.True(device.LoggedOut);
	}

	#endregion

	#region Parser platform

	/// <summary>
	/// Verifies that the parser platform of every NX-OS device type, is <c>cisco_nxos</c>.
	/// </summary>
	[Theory]
	[InlineData("cisco_nxos")]
	public void GetTemplatePlatform_WithNxosDeviceType_ReturnsCiscoNxos(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		string platform = driver.GetTemplatePlatform(deviceType);

		// Assert
		Assert.Equal("cisco_nxos", platform);
	}

	#endregion

	/// <summary>
	/// Verifies that a session over Telnet writes the Enter key of the platform, a line feed, like the SSH form; the Telnet transport turns it into a carriage return and a line feed on the wire.
	/// </summary>
	[Fact]
	public async Task OpenAsync_CiscoNxosTelnet_WritesTheEnterOfThePlatform()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		Assert.Equal(["\n", "terminal width 511\n", "terminal length 0\n", "\n"], transport.Writes);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

public partial class FortinetSessionTests
{
	#region Session preparation

	/// <summary>
	/// Verifies that a device that already uses standard output is left alone.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenOutputIsAlreadyStandard_DoesNotTouchTheConsoleSettings()
	{
		// Arrange
		FortinetScript device = new(outputMode: "standard");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		Assert.Equal(
			["\n", "\n", "get system status | grep Virtual\n", "get system status | grep Version\n", "show full-configuration system console\n"],
			transport.Writes);
		Assert.Equal("standard", device.OutputMode);
	}

	/// <summary>
	/// Verifies that every supported release reads the output mode from the console configuration (with a detected prompt),
	/// and never sends <c>get system console</c>.
	/// </summary>
	[Theory]
	[InlineData("v6.0.0")]
	[InlineData("v6.4.9")]
	[InlineData("v7.2.0")]
	[InlineData("v7.6.0")]
	[InlineData("v8.0.0")]
	public async Task OpenAsync_OfASupportedRelease_ReadsTheOutputModeFromTheConsoleConfiguration(string version)
	{
		// Arrange
		FortinetScript device = new(version: version);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		string[] commands = CommandsOf(transport.Writes);
		AssertProbesCome(commands);
		Assert.Equal(["show full-configuration system console\n", "config system console\n", "set output standard\n", "end\n"], commands[2..]);
		Assert.DoesNotContain("get system console\n", transport.Writes);
		Assert.Equal("standard", device.OutputMode);
	}

	/// <summary>
	/// Verifies that with virtual domains every console command runs inside a <c>config global</c> scope that is left again with <c>end</c>: the read
	/// comes first and the switch to standard output follows, and no scope or console block stays open.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithVirtualDomains_WrapsTheConsoleCommandsInConfigGlobal()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		string[] commands = CommandsOf(transport.Writes);
		AssertProbesCome(commands);
		AssertConsoleCommandsAreInsideTheGlobalScope(commands[2..]);
		AssertInOrder(commands, "show full-configuration system console\n", "config system console\n", "set output standard\n");
		Assert.Equal("standard", device.OutputMode);
		Assert.Equal("FGT-01 # ", device.Prompt);
	}

	/// <summary>
	/// Verifies that a release other than 6, 7 or 8 fails session preparation as unsupported, after the two probes and before anything is changed.
	/// </summary>
	[Theory]
	[InlineData("v4.0.1")]
	[InlineData("v5.6.13")]
	[InlineData("v9.1.0")]
	public async Task OpenAsync_WithAnUnsupportedRelease_ThrowsDeviceUnsupportedException(string version)
	{
		// Arrange
		FortinetScript device = new(version: version);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => open);
		Assert.Equal(["get system status | grep Virtual\n", "get system status | grep Version\n"], CommandsOf(transport.Writes).Where(static command => command != "exit\n"));
		Assert.Equal("more", device.OutputMode);
	}

	/// <summary>
	/// Verifies that an output mode other than <c>more</c> or <c>standard</c> fails session preparation as a failed mode change that carries no inner
	/// exception and no text of the device.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithUnknownOutputMode_ThrowsDeviceModeException()
	{
		// Arrange
		FortinetScript device = new(outputMode: "brief");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => open);
		Assert.Equal(DeviceModeKind.Unknown, exception.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Null(exception.InnerException);
		Assert.False(string.IsNullOrWhiteSpace(exception.Message));
		Assert.DoesNotContain("brief", exception.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain(BASE_PROMPT, exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a device that does not answer <c>config global</c> fails with a mode exception that wraps the read timeout and carries no text of
	/// the device.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenConfigGlobalIsNotAnswered_ThrowsDeviceModeException()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On("config global\n", string.Empty);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => open);
		Assert.Equal(DeviceModeKind.Unknown, exception.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.IsType<DeviceReadTimeoutException>(exception.InnerException);
		Assert.False(string.IsNullOrWhiteSpace(exception.Message));
		Assert.DoesNotContain(BASE_PROMPT, exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that disabling paging again once the driver has read a device at standard output does nothing: the driver remembers what it read, so the second call writes nothing and returns no text, and a driver that changed nothing owes the device no
	/// restore. The call runs through the context of an open session, with a driver of its own, because the driver that the session holds is only visible to the test project of the core.
	/// </summary>
	[Fact]
	public async Task TurnPagingOffAsync_WhenOutputIsStandard_DoesNothing()
	{
		// Arrange
		FortinetScript device = new(outputMode: "standard");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		FortinetDriver driver = new();
		string first = await SessionContextBridge.RunAsync(session, (context, token) => driver.TurnPagingOffAsync(context, token), Ct);
		int writesAfterTheRead = transport.Writes.Count;

		// Act
		string output = await SessionContextBridge.RunAsync(session, (context, token) => driver.TurnPagingOffAsync(context, token), Ct);

		// Assert
		Assert.Equal(string.Empty, first);
		Assert.Equal(string.Empty, output);
		Assert.Equal(writesAfterTheRead, transport.Writes.Count);
		Assert.Equal("show full-configuration system console\n", transport.Writes[^1]);
		Assert.Equal("standard", device.OutputMode);
		Assert.False(driver.CleanupRestoresDeviceSettings);
	}

	/// <summary>
	/// Verifies that disabling paging on a device at <c>more</c> switches it to standard output with the three lines of the console block, that the driver then owes the device the restore, and that a second call does nothing: the driver remembers that
	/// its own switch left the device at standard output, so it neither reads the mode again nor writes a line. The device reports <c>more</c> to the driver of the test after the session itself already switched it, so the switch is the driver's own.
	/// </summary>
	[Fact]
	public async Task TurnPagingOffAsync_AfterItSwitchedTheOutputToStandard_DoesNothingTheSecondTime()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		_ = transport.On("show full-configuration system console\n", CONSOLE_AT_MORE);
		FortinetDriver driver = new();
		bool owedBefore = driver.CleanupRestoresDeviceSettings;
		int writesBefore = transport.Writes.Count;

		// Act
		string first = await SessionContextBridge.RunAsync(session, (context, token) => driver.TurnPagingOffAsync(context, token), Ct);
		string[] firstWrites = CommandsOf(transport.Writes.Skip(writesBefore));
		int writesAfterTheSwitch = transport.Writes.Count;
		string second = await SessionContextBridge.RunAsync(session, (context, token) => driver.TurnPagingOffAsync(context, token), Ct);

		// Assert
		Assert.False(owedBefore);
		Assert.Equal(string.Empty, first);
		Assert.Equal(["show full-configuration system console\n", "config system console\n", "set output standard\n", "end\n"], firstWrites);
		Assert.True(driver.CleanupRestoresDeviceSettings);
		Assert.Equal(string.Empty, second);
		Assert.Equal(writesAfterTheSwitch, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a device that refuses a line of the console block ends the switch with a failed mode change instead of going on as if paging were off, and that the driver does not
	/// owe the restore of a setting that was never applied: the three lines of the block are each answered with a rejection in turn.
	/// </summary>
	/// <param name="rejectedLine">The line of the block that the device rejects.</param>
	/// <param name="rejection">The text the device prints.</param>
	[Theory]
	[InlineData("config system console", "command parse error before 'console'")]
	[InlineData("set output standard", "command parse error before 'standard'")]
	[InlineData("set output standard", "Command fail. Return code -61")]
	[InlineData("end", "Command fail. Return code 1")]
	public async Task TurnPagingOffAsync_WhenTheDeviceRejectsALineOfTheConsoleBlock_ThrowsDeviceModeExceptionAndOwesNoRestore(string rejectedLine, string rejection)
	{
		// Arrange
		FortinetScript device = new(outputMode: "standard");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		_ = transport.On("show full-configuration system console\n", CONSOLE_AT_MORE);
		_ = transport.On(rejectedLine + "\n", rejectedLine + "\r\n" + rejection + "\r\nFGT-01 # ");
		FortinetDriver driver = new();

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => SessionContextBridge.RunAsync(session, (context, token) => driver.TurnPagingOffAsync(context, token), Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, exception.FailureKind);
		Assert.Contains(rejectedLine, exception.Message, StringComparison.Ordinal);
		Assert.False(driver.CleanupRestoresDeviceSettings);
	}

	/// <summary>
	/// Verifies that command output comes back without the trailing prompt.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_GetCommand_ReturnsOutputWithoutPrompt()
	{
		// Arrange
		FortinetScript device = new();
		device.ShowOutputs["get system status"] = ["Version: FortiGate-VM64 v7.0.5", "Hostname: FGT-01"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("get system status", null, Ct);

		// Assert
		Assert.Equal(["\n", "get system status\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("Version: FortiGate-VM64 v7.0.5\nHostname: FGT-01", result.Output);
		Assert.Equal("FGT-01 #", result.Prompt);
	}

	#endregion
}

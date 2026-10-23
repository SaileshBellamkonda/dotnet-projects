// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the validation of configuration input: every line, and the command that enters configuration mode, must be one line of printable text, and a
/// refused send writes nothing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionConfigInputTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, CiscoIosScript Device)> OpenIosAsync()
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", _time));
		return (session, transport, device);
	}

	#region Lines

	/// <summary>
	/// Verifies that a line with an embedded line break, NUL, or another control character is refused with an <see cref="ArgumentException"/> before anything
	/// is written (not even the command that enters configuration mode), that the message names the line and not its text, and that the refusal leaves the shell
	/// state known.
	/// </summary>
	/// <param name="line">The rejected line.</param>
	[Theory]
	[InlineData("hostname edge\nreload")]
	[InlineData("hostname edge\r\nreload")]
	[InlineData("hostname edge\rreload")]
	[InlineData("hostname edge\0reload")]
	[InlineData("hostname edge\u001breload")]
	[InlineData("hostname edge\u0003reload")]
	[InlineData("hostname edge\u007freload")]
	[InlineData("hostname edge\u0085reload")]
	[InlineData("\u0003")]
	public async Task SendConfigAsync_WithControlCharactersInALine_ThrowsBeforeWritingAnything(string line)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writesBefore = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => session.SendConfigAsync(["ntp server 10.0.0.1", line], null, Ct));
		session.NoteOperationFailure(exception);

		// Assert
		Assert.Equal("commands", exception.ParamName);
		Assert.Contains("number 2", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("reload", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("hostname", exception.Message, StringComparison.Ordinal);
		Assert.Equal(writesBefore, transport.Writes.Count);
		Assert.Empty(device.AppliedConfig);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that all lines are inspected before the first is written: a bad line late in the list does not leave the device with the lines before it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithABadLineAfterGoodOnes_SendsNoneOfThem()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writesBefore = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
			() => session.SendConfigAsync(["hostname a", "ntp server 10.0.0.1", "ntp server 10.0.0.2", "snmp-server contact x\nreload"], null, Ct));

		// Assert
		Assert.Contains("number 4", exception.Message, StringComparison.Ordinal);
		Assert.Equal(writesBefore, transport.Writes.Count);
		Assert.Empty(device.AppliedConfig);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a <see langword="null"/> element is refused by position, like any other bad line.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithANullLine_ThrowsBeforeWritingAnything()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writesBefore = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => session.SendConfigAsync(["hostname a", null!], null, Ct));

		// Assert
		Assert.Equal("commands", exception.ParamName);
		Assert.Contains("number 2", exception.Message, StringComparison.Ordinal);
		Assert.Equal(writesBefore, transport.Writes.Count);
	}


	/// <summary>
	/// Verifies what stays allowed: a plain line, an empty line, a trailing line break (it is stripped, and the Enter key is added), and a tab.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithPrintableLines_SendsThem()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act
		await session.SendConfigAsync(["hostname edge\r\n", "ntp server 10.0.0.1\n", "ntp\tserver 10.0.0.2"], null, Ct);

		// Assert
		Assert.Equal(["hostname edge", "ntp server 10.0.0.1", "ntp\tserver 10.0.0.2"], device.AppliedConfig);
		Assert.Equal(3, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that the rule concerns what is typed into the device only: the regular expressions of the options (the error pattern, the terminator, the
	/// bypass pattern) are matched against text and may contain a line break.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithLineBreaksInTheRegularExpressionsOfTheOptions_IsNotRefused()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		ConfigOptions options = new() { ErrorPattern = "rejected\nline", PromptSuffix = "#|\n", EchoBypassPattern = "^motd\n" };

		// Act
		await session.SendConfigAsync(["hostname edge01"], options, Ct);

		// Assert
		Assert.Equal(["hostname edge01"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that a bypass pattern with a line break replaces the default one, so a banner line the device does not echo is still checked and the send fails for want of the echo.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithALineBreakInTheBypassPattern_StillChecksTheEchoOfABannerLine()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("banner motd ^Ctext^C\n", "router(config)#");

		// Act
		Task<ConfigResult> send = session.SendConfigAsync(["banner motd ^Ctext^C", "hostname edge01"], new ConfigOptions { EchoBypassPattern = "^motd\n" }, Ct);

		// Assert
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => send);
	}

	#endregion

	#region Configuration mode command

	/// <summary>
	/// Verifies that a command that enters configuration mode with a line break in it is refused before anything is written, and that the message says which
	/// option is at fault without quoting the command.
	/// </summary>
	/// <param name="command">The rejected command.</param>
	[Theory]
	[InlineData("configure terminal\nreload")]
	[InlineData("configure terminal\r\nreload")]
	[InlineData("configure terminal\0")]
	[InlineData("configure\u0003terminal")]
	public async Task SendConfigAsync_WithControlCharactersInTheConfigModeCommand_ThrowsBeforeWritingAnything(string command)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writesBefore = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
			() => session.SendConfigAsync(["hostname a"], new ConfigOptions { ConfigModeCommand = command }, Ct));
		session.NoteOperationFailure(exception);

		// Assert
		Assert.Equal("options", exception.ParamName);
		Assert.Contains("ConfigModeCommand", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("reload", exception.Message, StringComparison.Ordinal);
		Assert.Equal(writesBefore, transport.Writes.Count);
		Assert.Empty(device.AppliedConfig);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a plain single-line command passes the inspection of <see cref="ConfigOptions.ConfigModeCommand"/> and is typed as given.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAPlainConfigModeCommand_IsNotRefused()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act
		await session.SendConfigAsync(["hostname a"], new ConfigOptions { ConfigModeCommand = "configure terminal" }, Ct);

		// Assert
		Assert.Contains("configure terminal\n", transport.Writes);
		Assert.Equal(["hostname a"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that <see cref="ConfigOptions.ConfigModeCommand"/> is inspected as part of the options, whether or not this send enters configuration mode
	/// with it (<see cref="ConfigOptions.EnterConfigMode"/> off): the documented rule is that a send with such a value is refused, so an options object does not
	/// become acceptable by switching another flag, and the value is never typed by a later use of the same options.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAControlCharacterInTheConfigModeCommandAndNoEntry_IsStillRefused()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writesBefore = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
			() => session.SendConfigAsync(["hostname a"], new ConfigOptions { EnterConfigMode = false, ConfigModeCommand = "configure terminal\nreload" }, Ct));
		session.NoteOperationFailure(exception);

		// Assert
		Assert.Equal("options", exception.ParamName);
		Assert.DoesNotContain("reload", exception.Message, StringComparison.Ordinal);
		Assert.Equal(writesBefore, transport.Writes.Count);
		Assert.Empty(device.AppliedConfig);
		Assert.True(session.IsShellStateKnown);
	}

	#endregion

	#region The other commands that enter the device from arguments

	/// <summary>
	/// Verifies that the command that enters configuration mode, and the save command and its answer, are refused before anything is written when they hold
	/// a line break, and that a plain value and <see langword="null"/> (the driver default) are not.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_AndSaveConfigAsync_WithALineBreak_ThrowBeforeWriting()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writesBefore = transport.Writes.Count;

		// Act
		ArgumentException enter = await Assert.ThrowsAsync<ArgumentException>(() => session.EnterConfigModeAsync("configure terminal\nreload", Ct));
		ArgumentException save = await Assert.ThrowsAsync<ArgumentException>(() => session.SaveConfigAsync("write memory\nreload", null, null, Ct));
		ArgumentException answer = await Assert.ThrowsAsync<ArgumentException>(() => session.SaveConfigAsync(null, true, "y\nreload", Ct));
		session.NoteOperationFailure(answer);

		// Assert
		Assert.Equal("configCommand", enter.ParamName);
		Assert.Equal("command", save.ParamName);
		Assert.Equal("confirmResponse", answer.ParamName);
		Assert.DoesNotContain("reload", enter.Message + save.Message + answer.Message, StringComparison.Ordinal);
		Assert.Equal(writesBefore, transport.Writes.Count);
		Assert.False(device.InConfig);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the same methods still work with plain values and with the driver defaults.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_AndSaveConfigAsync_WithPlainValues_AreSent()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act
		await session.EnterConfigModeAsync("configure terminal", Ct);
		await session.ExitConfigModeAsync(Ct);
		await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(1, device.SaveCount);
		Assert.False(device.InConfig);
	}

	#endregion

	#region Pre-flight

	/// <summary>
	/// Verifies that the pre-flight of a one-shot send applies the same rule for every device type, so a client refuses the input before it connects.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("linux")]
	[InlineData("fortinet")]
	[InlineData("juniper_junos")]
	[InlineData("cisco_xr")]
	public void ThrowIfConfigWouldNotPersist_WithALineThatHoldsALineBreak_ThrowsArgumentException(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);
		ConfigOptions options = new() { CommitAfter = true };

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => Preflight.ThrowIfConfigWouldNotPersist(driver, deviceType, ["hostname a", "hostname b\nreload"], options));

		// Assert
		Assert.Equal("commands", exception.ParamName);
		Assert.Contains("number 2", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("reload", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the pre-flight refuses a command that enters configuration mode with a control character, and accepts printable input.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_WithAControlCharacterInTheConfigModeCommand_Throws()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("cisco_ios");

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(
			() => driver.ThrowIfConfigWouldNotPersist("cisco_ios", ["hostname a"], new ConfigOptions { ConfigModeCommand = "configure terminal\nreload" }));
		Exception? accepted = Record.Exception(() => driver.ThrowIfConfigWouldNotPersist("cisco_ios", ["hostname a", string.Empty, "ntp\tserver x\r\n"], new ConfigOptions { ConfigModeCommand = "configure terminal" }));

		// Assert
		Assert.Equal("options", exception.ParamName);
		Assert.Null(accepted);
	}

	/// <summary>
	/// Verifies that the input rule is checked before the persistence rule, so a request that breaks both reports the malformed line.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_WithAMalformedLineOnACommitModelPlatform_ReportsTheLineFirst()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("juniper_junos");

		// Act & Assert (no CommitAfter: the persistence rule alone would throw DeviceConfigException)
		Assert.Throws<ArgumentException>(() => driver.ThrowIfConfigWouldNotPersist("juniper_junos", ["set system a\nb"], new ConfigOptions()));
	}

	#endregion

	#region Fortinet

	/// <summary>
	/// Verifies that a refused send does not touch a device that keeps an open block from an earlier failure: the driver must not abort (a write) for input
	/// that is refused.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnFortinetWithAMalformedLine_WritesNothingEvenWhileABlockIsMarkedOpen()
	{
		// Arrange
		ManualTimeProvider time = new();
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, time);
		transport.On("set alias x\n", string.Empty);
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync(["config system interface", "edit port1", "set alias x"], null, TestSessions.Token));
		int writesBefore = transport.Writes.Count;

		// Act
		await Assert.ThrowsAsync<ArgumentException>(() => session.SendConfigAsync(["end\nreload"], null, TestSessions.Token));

		// Assert
		Assert.Equal(writesBefore, transport.Writes.Count);
		Assert.Equal(0, device.AbortCount);
	}

	#endregion

	/// <summary>
	/// Verifies that the engine enforces the rule itself, so a driver that reaches the device through its hooks (the line it writes through the context) is checked too.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_ThroughTheDriver_WithAnEmbeddedLineBreak_Throws()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writesBefore = transport.Writes.Count;

		// Act
		await Assert.ThrowsAsync<ArgumentException>(() => session.RunDriverAsync(
			async (context, token) =>
			{
				await context.WriteLineAsync("hostname a\nreload", token);
				return string.Empty;
			},
			Ct));

		// Assert
		Assert.Equal(writesBefore, transport.Writes.Count);
	}
}

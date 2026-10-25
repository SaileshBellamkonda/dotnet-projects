// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

/// <summary>
/// Scripted-transcript tests of the <c>arista_eos</c> driver over SSH and Telnet that read nothing of the internals of the core: the setup writes over Telnet, ANSI stripping, entering the configuration mode from user mode, the sending of configuration lines in a
/// configuration mode and in a configuration session, the commit, the configuration read, the cleanup, and the template platform.
/// </summary>
/// <remarks>
/// The expected write sequences are the product's own requirements for session setup, the configuration mode, leaving the configuration mode, and the logout; the vendor documents name the commands, not their order. The tests that read the driver or the base prompt that the
/// session found, or the privileged, prompt-search, configuration-mode check and save entry points of the session, are in the test project of the core; the tests that pin the same writes through the public surface are in the test classes of this project that
/// name them.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AristaSessionTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies that ANSI escape sequences are stripped because the driver enables it during preparation.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAnsiEscapeSequences_StripsThem()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		device.ShowOutputs["show clock"] = ["\u001b[8D\u001b[KMon Jan  1 12:00:00 2024"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		Assert.Equal("Mon Jan  1 12:00:00 2024", result.Output);
	}

	#endregion

	#region Modes

	/// <summary>
	/// Verifies that entering configuration mode from user mode times out: the Arista driver forces a read up to the
	/// configuration prompt (<c>host.*)#</c>), which a rejected command never prints, and the read timeout is not converted to a mode error.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_FromUserMode_ThrowsDeviceReadTimeoutException()
	{
		// Arrange
		EosScript device = new("arista1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Act
		Task<string> enter = session.EnterConfigModeAsync(null, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => enter);
		Assert.False(device.InConfig);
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
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.SendConfigAsync(["interface Ethernet1", "description uplink"], null, Ct);

		// Assert
		Assert.Equal(
			["\n", "configure terminal\n", "\n", "interface Ethernet1\n", "description uplink\n", "\n", "end\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(["interface Ethernet1", "description uplink"], device.AppliedConfig);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a configuration set can run inside a named configuration session through the configuration mode command, and that it ends with
	/// <c>end</c>, which leaves the session pending: the line is held by the session and is not part of the running configuration until a commit. The
	/// send still returns normally, which is why the driver documents that a <c>commit</c> line is required.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithConfigSessionCommand_EntersTheNamedSessionAndLeavesItPending()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;
		ConfigOptions options = new() { ConfigModeCommand = "configure session s1" };

		// Act
		await session.SendConfigAsync(["vlan 100"], options, Ct);

		// Assert
		Assert.Equal(
			["\n", "configure session s1\n", "\n", "vlan 100\n", "\n", "end\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("s1", device.PendingSession);
		Assert.Empty(device.AppliedConfig);
		Assert.Equal(["vlan 100"], device.SessionLines("s1"));
	}

	/// <summary>
	/// Verifies that a <c>commit</c> line as the last line applies the session and ends it, so nothing is left pending. The driver leaves configuration
	/// mode only when the session is still in it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithConfigSessionAndACommitLine_AppliesTheSession()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		ConfigOptions options = new() { ConfigModeCommand = "configure session s1" };

		// Act
		await session.SendConfigAsync(["vlan 100", "commit"], options, Ct);

		// Assert
		Assert.Equal(["vlan 100"], device.AppliedConfig);
		Assert.Null(device.PendingSession);
		Assert.Empty(device.SessionLines("s1"));
		Assert.False(device.InConfig);
		Assert.DoesNotContain("end\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that an <c>abort</c> line as the last line discards the session: nothing is applied and nothing is left pending.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithConfigSessionAndAnAbortLine_DiscardsTheSession()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		ConfigOptions options = new() { ConfigModeCommand = "configure session s1" };

		// Act
		await session.SendConfigAsync(["vlan 100", "abort"], options, Ct);

		// Assert
		Assert.Empty(device.AppliedConfig);
		Assert.Null(device.PendingSession);
		Assert.Empty(device.SessionLines("s1"));
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a pending session can be resumed and committed by a later call, the reason the driver does not commit or abort on the caller's behalf.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_ResumingAPendingSession_CommitsTheLinesOfBothCalls()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		ConfigOptions options = new() { ConfigModeCommand = "configure session s1" };
		await session.SendConfigAsync(["vlan 100"], options, Ct);

		// Act
		await session.SendConfigAsync(["vlan 200", "commit"], options, Ct);

		// Assert
		Assert.Equal(["vlan 100", "vlan 200"], device.AppliedConfig);
		Assert.Null(device.PendingSession);
	}

	/// <summary>
	/// Verifies that <c>commit</c> outside a configuration session is not accepted as a configuration line (EOS has no commit there).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithACommitLineOutsideAConfigSession_IsRejectedByTheDevice()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["vlan 100", "commit"], new ConfigOptions { ErrorPattern = "% Invalid input" }, Ct));

		// Assert
		Assert.Equal("commit", exception.Command);
		Assert.Equal(["vlan 100"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that a matched error pattern stops the send, leaves configuration mode, and reports the offending line.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenErrorPatternMatches_ThrowsDeviceConfigExceptionAndLeavesConfigMode()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		device.RejectedConfig.Add("bogus command");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		ConfigOptions options = new() { ErrorPattern = "% Invalid input" };

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["interface Ethernet1", "bogus command", "description never sent"], options, Ct));

		// Assert
		Assert.Equal("bogus command", exception.Command);
		Assert.Equal("% Invalid input", exception.MatchedError);
		Assert.DoesNotContain("bogus command", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("description never sent\n", transport.Writes);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a line the device rejects stops the send although the caller names no error pattern: the rejection of the platform (a percent sign and the words <c>Invalid input</c> at the start of a line) is the default, so the call throws, leaves configuration
	/// mode, reports the line and the text that matched, and writes no line after it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithoutAnErrorPatternOfTheCaller_ThrowsDeviceConfigExceptionForARejectedLine()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		device.RejectedConfig.Add("bogus command");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["interface Ethernet1", "bogus command", "description never sent"], null, Ct));

		// Assert
		Assert.Equal("bogus command", exception.Command);
		Assert.Equal("% Invalid input", exception.MatchedError);
		Assert.DoesNotContain("description never sent\n", transport.Writes);
		Assert.False(device.InConfig);
	}

	#endregion

	#region Save, commit, and retrieval

	/// <summary>
	/// Verifies that a save the device could not write fails the send that asked for it: the reply that starts with the error mark (<c>% Error opening nvram:/startup-config</c>) is judged by the save pattern of the platform that names the error word, and the exception
	/// carries the save command and the text that matched. The lines of the set were applied before the save, so they stay applied.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheDeviceCannotWriteTheStartupConfiguration_ThrowsDeviceConfigExceptionForTheSave()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
		_ = transport.On("copy running-config startup-config\n", "copy running-config startup-config\r\n% Error opening nvram:/startup-config (Permission denied)\r\narista1#");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["vlan 100"], new ConfigOptions { SaveAfter = true }, Ct));

		// Assert
		Assert.Equal("copy running-config startup-config", exception.Command);
		Assert.Equal("% Error", exception.MatchedError);
		Assert.Equal(["vlan 100"], device.AppliedConfig);
		Assert.Equal(0, device.SaveCount);
	}

	/// <summary>
	/// Verifies that the Arista driver has no commit model.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnArista_ThrowsDeviceUnsupportedException()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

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
		EosScript device = new("arista1", startPrivileged: true);
		device.ShowOutputs[command] = ["! Command: " + command, "hostname arista1"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Act
		string config = await session.GetConfigAsync(source, Ct);

		// Assert
		Assert.Equal("! Command: " + command + "\nhostname arista1", config);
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
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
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
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);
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
	/// Verifies that the parser platform of the Arista device type is <c>arista_eos</c>.
	/// </summary>
	[Fact]
	public void GetTemplatePlatform_WithAristaDeviceType_ReturnsAristaEos()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("arista_eos");

		// Act
		string platform = driver.GetTemplatePlatform("arista_eos");

		// Assert
		Assert.Equal("arista_eos", platform);
	}

	#endregion

	/// <summary>
	/// Verifies that a session over Telnet writes the Enter key of the platform, a line feed, like the SSH form; the Telnet transport turns it into a carriage return and a line feed on the wire.
	/// </summary>
	[Fact]
	public async Task OpenAsync_AristaEosTelnet_WritesTheEnterOfThePlatform()
	{
		// Arrange
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		Assert.Equal(["\n", "terminal length 0\n", "terminal width 511\n", "\n"], transport.Writes);
	}
}

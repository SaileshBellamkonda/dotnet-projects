// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of sending configuration lines, configuration retrieval, and their options on <see cref="DeviceSession"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionConfigTests
{
	private const string ERROR_PATTERN = "% Invalid input.*$";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, CiscoIosScript Device)> OpenIosAsync(bool privileged = true)
	{
		CiscoIosScript device = new("router", startPrivileged: privileged);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		return (session, transport, device);
	}

	#region Sending

	/// <summary>
	/// Verifies the happy path: enter configuration mode, send each line with echo verification, and leave.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_SendsEveryCommandBetweenEnterAndExit()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["interface Gi0/1", "description uplink", "shutdown"], null, Ct);

		// Assert
		Assert.Equal(["interface Gi0/1", "description uplink", "shutdown"], device.AppliedConfig);
		Assert.False(device.InConfig);
		Assert.Contains("configure terminal\n", transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(["\n", "configure terminal\n", "\n", "interface Gi0/1\n"], transport.Writes.Skip(writesAfterOpen).Take(4));
		Assert.Contains("interface Gi0/1", result.Output, StringComparison.Ordinal);
		Assert.Contains("router(config-if)#", result.Output, StringComparison.Ordinal);
		Assert.False(result.ErrorDetected);
		Assert.False(result.Saved);
		Assert.False(result.Committed);
	}

	/// <summary>
	/// Verifies that entering and exiting configuration mode can be disabled for multi-step flows.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithEnterAndExitDisabled_StaysInConfigurationMode()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		await session.EnterConfigModeAsync(null, Ct);

		// Act
		await session.SendConfigAsync(["hostname edge02"], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false }, Ct);

		// Assert
		Assert.True(device.InConfig);
		Assert.Equal(["hostname edge02"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that a custom configuration-mode command is used.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithConfigModeCommand_UsesItToEnterConfigurationMode()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("conf t\n", "conf t\r\nEnter configuration commands, one per line.  End with CNTL/Z.\r\nrouter(config)#");

		// Act
		await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync(["hostname x"], new ConfigOptions { ConfigModeCommand = "conf t" }, Ct));

		// Assert
		Assert.Contains("conf t\n", transport.Writes);
		Assert.Empty(device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that the trailing prompt is removed from the output only when requested.
	/// </summary>
	[Theory]
	[InlineData(false, "router#")]
	[InlineData(true, "router(config-if)#end")]
	public async Task SendConfigAsync_StripPromptOption_ControlsTheTrailingPromptLine(bool stripPrompt, string expectedLastLine)
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act
		ConfigResult result = await session.SendConfigAsync(["interface Gi0/1"], new ConfigOptions { StripPrompt = stripPrompt }, Ct);

		// Assert
		string lastLine = result.Output.Split('\n')[^1];
		Assert.Equal(expectedLastLine, lastLine);
	}

	#endregion

	#region ConfigLinesSent

	/// <summary>
	/// Verifies that every configuration line the device received is counted, with and without command echo verification, and that entering and leaving
	/// configuration mode is not counted.
	/// </summary>
	/// <param name="verifyEcho">Whether each command echo is verified.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendConfigAsync_WithLines_CountsEveryLineItWrote(bool verifyEcho)
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int before = session.ConfigLinesSent;

		// Act
		await session.SendConfigAsync(["interface Gi0/1", "description uplink", "shutdown"], new ConfigOptions { VerifyCommandEcho = verifyEcho }, Ct);

		// Assert
		Assert.Equal(0, before);
		Assert.Equal(3, session.ConfigLinesSent);
		Assert.Equal(["interface Gi0/1", "description uplink", "shutdown"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that each call starts from zero, so the count is the one of the most recent call.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnASecondCall_ResetsTheCount()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		await session.SendConfigAsync(["interface Gi0/1", "description uplink", "shutdown"], null, Ct);

		// Act
		await session.SendConfigAsync(["hostname edge01"], null, Ct);

		// Assert
		Assert.Equal(1, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that a failure before the first line (configuration mode could not be entered) leaves the count at zero, even after an earlier call
	/// counted lines: a caller must be able to tell that nothing reached the device.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenConfigurationModeCannotBeEntered_LeavesTheCountAtZero()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		await session.SendConfigAsync(["hostname edge01", "ntp server 10.0.0.1"], null, Ct);
		transport.On("conf t\n", "conf t\r\nEnter configuration commands, one per line.  End with CNTL/Z.\r\nrouter(config)#");

		// Act
		await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync(["hostname x"], new ConfigOptions { ConfigModeCommand = "conf t" }, Ct));

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.Equal(["hostname edge01", "ntp server 10.0.0.1"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that a read timeout while entering configuration mode (nothing written yet) leaves the count at zero.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheDeviceIsSilentWhileEnteringConfigurationMode_LeavesTheCountAtZero()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("configure terminal\n", string.Empty);

		// Act
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync(["hostname edge01"], null, Ct));

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that the rejected line counts (the device received it) and the lines after it do not.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejected_CountsTheLinesUpToAndIncludingIt()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add("bogus command");

		// Act
		await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["hostname edge01", "bogus command", "shutdown"], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));

		// Assert
		Assert.Equal(2, session.ConfigLinesSent);
	}

	/// <summary>
	/// Verifies that a save-only call (no lines) counts nothing.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithNoLines_CountsNothing()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		await session.SendConfigAsync(["hostname edge01"], null, Ct);

		// Act
		await session.SendConfigAsync([], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true }, Ct);

		// Assert
		Assert.Equal(0, session.ConfigLinesSent);
	}

	#endregion

	#region Error pattern

	/// <summary>
	/// Verifies that a rejected command raises a configuration exception with the command, the matched text, and the output.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheErrorPatternMatches_ThrowsDeviceConfigException()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add("bogus command");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["interface Gi0/1", "bogus command", "shutdown"], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));

		// Assert
		Assert.Equal("bogus command", exception.Command);
		Assert.Equal("% Invalid input detected at '^' marker.", exception.MatchedError);
		Assert.NotNull(exception.Output);
		Assert.Contains("% Invalid input detected", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("bogus command", exception.Message, StringComparison.Ordinal);
		Assert.Equal(["interface Gi0/1"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that after an error the session leaves configuration mode.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterAnError_LeavesConfigurationMode()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add("bogus command");

		// Act
		await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["bogus command"], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));

		// Assert
		Assert.False(device.InConfig);
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies that the session stays in configuration mode after an error when the caller asked not to exit.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterAnErrorWithExitDisabled_StaysInConfigurationMode()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add("bogus command");

		// Act
		await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["bogus command"], new ConfigOptions { ErrorPattern = ERROR_PATTERN, ExitConfigMode = false }, Ct));

		// Assert
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies error detection on the quiet-period path (no echo verification).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithoutEchoVerification_StillDetectsErrors()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add("bogus command");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["hostname ok", "bogus command"], new ConfigOptions { ErrorPattern = ERROR_PATTERN, VerifyCommandEcho = false }, Ct));

		// Assert
		Assert.Equal("bogus command", exception.Command);
		Assert.Equal(["hostname ok"], device.AppliedConfig);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies the explicit opt-out (ConfigOptions.ErrorPattern is null by default, which asks for the driver's own
	/// DefaultErrorPattern; an explicit empty string is the only way to turn detection off, the same precedent as EchoBypassPattern).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithEmptyErrorPattern_ReturnsTheDeviceOutput()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add("bogus command");

		// Act
		ConfigResult result = await session.SendConfigAsync(["bogus command"], new ConfigOptions { ErrorPattern = string.Empty }, Ct);

		// Assert
		Assert.Contains("% Invalid input detected", result.Output, StringComparison.Ordinal);
		Assert.False(result.ErrorDetected);
	}

	/// <summary>
	/// Verifies the default-on behavior: a null ConfigOptions (the default) detects a rejected line through the driver's
	/// own DefaultErrorPattern, with no ErrorPattern of the caller's own.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithDefaultOptions_UsesTheDriverDefaultErrorPatternAndThrows()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add("bogus command");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["hostname edge01", "bogus command"], null, Ct));

		// Assert
		Assert.Equal("bogus command", exception.Command);
		Assert.Equal(1, exception.LineIndex);
		Assert.Equal(["hostname edge01"], device.AppliedConfig);
	}

	/// <summary>
	/// Verifies the default-on behavior at the <see cref="INetTillerClient"/> and <see cref="DeviceSession.SendConfigAsync"/>
	/// choke point when the caller passes an explicit <see cref="ConfigOptions"/> that simply does not set ErrorPattern (as against
	/// null options), so the same resolution applies either way.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithConfigOptionsThatOmitErrorPattern_UsesTheDriverDefaultAndThrows()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.RejectedConfig.Add("bogus command");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["bogus command"], new ConfigOptions { StripPrompt = true }, Ct));

		// Assert
		Assert.Equal("bogus command", exception.Command);
	}

	/// <summary>
	/// Verifies that the driver's default error pattern is exposed, and that it matches Cisco IOS's own rejection text
	/// instead of being empty.
	/// </summary>
	[Fact]
	public async Task DefaultConfigErrorPattern_ForIos_MatchesTheDeviceRejectionText()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenIosAsync();
		await using DeviceSession scope = session;

		// Act
		string pattern = session.Driver.DefaultErrorPattern;

		// Assert
		Assert.NotEmpty(pattern);
		Assert.Matches(pattern, "% Invalid input detected at '^' marker.");
		Assert.DoesNotMatch(pattern, "%LINK-3-UPDOWN: Interface Gi0/1, changed state to up");
	}

	#endregion

	#region Bypass commands

	/// <summary>
	/// Verifies that a banner line does not make the send wait for an echo: the device takes the text of a banner in without echoing it, so the reply is read to the configuration prompt instead, and the
	/// send does not wait for a quiet period.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithBannerCommand_BypassesEchoVerificationByDefault()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("banner motd ^Ctext^C\n", "router(config)#");
		TimeSpan before = _time.Elapsed;

		// Act
		await session.SendConfigAsync(["banner motd ^Ctext^C", "hostname edge01"], null, Ct);

		// Assert
		Assert.Equal(["hostname edge01"], device.AppliedConfig);
		Assert.Equal(2, session.ConfigLinesSent);
		Assert.True(_time.Elapsed - before < TimeSpan.FromSeconds(1), "The reply is read to the prompt, without a quiet period.");
	}

	/// <summary>
	/// Verifies that an empty bypass pattern forces echo verification even for banners: the same swallowed banner line then fails for want of an echo.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithEmptyBypassPattern_VerifiesEchoForBanners()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("banner motd ^Ctext^C\n", "router(config)#");
		TimeSpan before = _time.Elapsed;

		// Act
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.SendConfigAsync(["banner motd ^Ctext^C", "hostname edge01"], new ConfigOptions { EchoBypassPattern = string.Empty }, Ct));

		// Assert
		Assert.Contains("echo", failure.Message, StringComparison.OrdinalIgnoreCase);
		Assert.Empty(device.AppliedConfig);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(16));
	}

	#endregion

	#region Save, commit, timeouts

	/// <summary>
	/// Verifies that requesting a commit on a platform without one fails before the device is touched.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfterOnIos_FailsBeforeTouchingTheDevice()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writes = transport.Writes.Count;

		// Act & Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname x"], new ConfigOptions { CommitAfter = true }, Ct));
		Assert.Equal(writes, transport.Writes.Count);
		Assert.Empty(device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that a silent device fails with a read timeout that honors the configured configuration timeout.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheDeviceGoesSilent_ThrowsTimeoutAfterTheConfigReadTimeout()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("hostname mute\n", string.Empty);
		TimeSpan before = _time.Elapsed;

		// Act
		Task<ConfigResult> send = session.SendConfigAsync(["hostname mute"], new ConfigOptions { ReadTimeout = TimeSpan.FromSeconds(7) }, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => send);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(8));
	}

	#endregion

	#region GetConfigAsync

	/// <summary>
	/// Verifies that the running and startup configurations use their commands and return clean text.
	/// </summary>
	[Theory]
	[InlineData(ConfigSource.Running, "show running-config")]
	[InlineData(ConfigSource.Startup, "show startup-config")]
	public async Task GetConfigAsync_UsesTheDriverCommand(ConfigSource source, string expectedCommand)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs[expectedCommand] = ["hostname router", "!", "end"];

		// Act
		string config = await session.GetConfigAsync(source, Ct);

		// Assert
		Assert.Equal("hostname router\n!\nend", config);
		Assert.Equal(expectedCommand + "\n", transport.Writes[^1]);
	}

	/// <summary>
	/// Verifies that the command of the retrieval options replaces the driver's command and that the text is returned unredacted.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithACommandOverride_SendsThatCommand()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config | section bgp"] = ["router bgp 65000", " neighbor 10.0.0.1 password 7 0861A0D55422"];

		// Act
		string config = await session.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { Command = "show running-config | section bgp" }, Ct);

		// Assert
		Assert.Equal("router bgp 65000\n neighbor 10.0.0.1 password 7 0861A0D55422", config);
		Assert.Equal("show running-config | section bgp\n", transport.Writes[^1]);
	}

	/// <summary>
	/// Verifies that a silent device fails with a read timeout that honors the retrieval options' read timeout instead of the driver's 100 seconds.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithAReadTimeoutOverride_ThrowsTimeoutAfterThatLimit()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync();
		await using DeviceSession scope = session;
		transport.On("show mute\n", string.Empty);
		TimeSpan before = _time.Elapsed;

		// Act
		Task<string> get = session.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { Command = "show mute", ReadTimeout = TimeSpan.FromSeconds(5) }, Ct);

		// Assert: bounded by the option (the read waits for the echo and then for the output), far below the driver's own limit of 100 seconds per read.
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => get);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15));
	}

	/// <summary>
	/// Verifies that a login that stayed in user mode, where the device rejects <c>show running-config</c>, is refused instead of returning the
	/// rejection as the configuration, and that neither the message nor the exception carries the device output or the command.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WhenTheDeviceRejectsTheCommand_ThrowsWithoutEchoingTheReply()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync(privileged: false);
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config"] = ["            ^", "% Invalid input detected at '^' marker."];

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.GetConfigAsync(ConfigSource.Running, Ct));

		// Assert
		Assert.DoesNotContain("Invalid input", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("show running-config", exception.Message, StringComparison.Ordinal);
		Assert.Null(exception.Output);
		Assert.Null(exception.Command);
		Assert.Null(exception.MatchedError);
		Assert.Contains("no configuration was captured", exception.Message, StringComparison.Ordinal);

		// The device answered everything that was sent, so the shell is at a prompt: the session may still log out gracefully.
		session.NoteOperationFailure(exception);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that rejection texts of the platforms are recognized in the first line of the reply, whatever the platform prints: the percent-prefixed
	/// IOS family texts, the bare TACACS+ denial of IOS and ASA (<c>Command authorization failed.</c>, which has no percent sign), the EOS wording, and the
	/// replies of a shell.
	/// </summary>
	/// <param name="firstLine">The first line of the reply.</param>
	[Theory]
	[InlineData("Command authorization failed.")]
	[InlineData("Command authorization failed")]
	[InlineData("COMMAND AUTHORIZATION FAILED.")]
	[InlineData("Authorization failed.")]
	[InlineData("% Command authorization failed.")]
	[InlineData("% Authorization denied for command 'show running-config'")]
	[InlineData("Authorization denied for command 'show running-config'")]
	[InlineData("Invalid input detected at '^' marker.")]
	[InlineData("% Ambiguous command:  \"show r\"")]
	[InlineData("Ambiguous command:  \"show r\"")]
	[InlineData("Incomplete command.")]
	[InlineData("syntax error, expecting <command>.")]
	[InlineData("Syntax error: unexpected token")]
	[InlineData("Access denied.")]
	[InlineData("No such file or directory")]
	[InlineData("command not found")]
	[InlineData("   % Invalid input detected at '^' marker.")]
	[InlineData("% Invalid input detected at '^' marker.")]
	[InlineData("% Incomplete command.")]
	[InlineData("% Authorization failed.")]
	[InlineData("ERROR: % Invalid input detected at '^' marker.")]
	[InlineData("Error: Unrecognized command found at '^' position.")]
	[InlineData("error: permission denied")]
	[InlineData("unknown command.")]
	[InlineData("Unknown action 0")]
	[InlineData("Command fail. Return code -3")]
	[InlineData("command parse error before 'show'")]
	[InlineData("Permission denied")]
	[InlineData("bash: show: command not found")]
	[InlineData("cat: /etc/shadow: Permission denied")]
	[InlineData("cat: /etc/missing: No such file or directory")]
	[InlineData("Invalid input")]
	[InlineData("invalid input.")]
	[InlineData("Invalid command.")]
	[InlineData("Invalid command at '^' marker.")]
	[InlineData("% Invalid input (at token 1: 'sohw')")]
	[InlineData("% Unknown command or computer name, or unable to find computer address")]
	[InlineData("Unknown command 'show config'")]
	[InlineData("Invalid command 'show config'")]
	[InlineData("Invalid input \"x\"")]
	[InlineData("invalid command name \"show\"")]
	[InlineData("Invalid input near token 3")]
	[InlineData("Invalid input -> sohw")]
	[InlineData("Command failed")]
	[InlineData("Command failed: permission")]
	[InlineData("syntax error at line 3")]
	[InlineData("command not found.")]
	[InlineData("command not found: show")]
	[InlineData("Permission denied, please try again.")]
	public async Task GetConfigAsync_WhenTheReplyStartsWithARejection_Throws(string firstLine)
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config"] = [firstLine];

		// Act and Assert
		await Assert.ThrowsAsync<DeviceConfigException>(() => session.GetConfigAsync(ConfigSource.Running, Ct));
	}

	/// <summary>
	/// Verifies that a first line that only resembles a rejection is not one: the keywords end at a boundary (a longer word, or a hyphen, continues them), and
	/// the forms without a percent sign that ordinary text can continue must be followed by what a device prints. Such a reply is a configuration, and is
	/// returned.
	/// </summary>
	/// <param name="firstLine">The first line of the reply.</param>
	[Theory]
	[InlineData("Command failover enable")]
	[InlineData("command fail-safe")]
	[InlineData("invalid command-line option")]
	[InlineData("unknown command-alias foo")]
	[InlineData("syntax errors 0")]
	[InlineData("access denied-list")]
	[InlineData("command not found handler")]
	[InlineData("invalid input filter")]
	[InlineData("Command failure-count 0")]
	[InlineData("permission denied-by-default")]
	[InlineData("no such file or directory-listing")]
	[InlineData("Ambiguous command-set")]
	[InlineData("Authorization denied-hosts 10.0.0.0/8")]
	[InlineData("% Unknown command-set")]
	public async Task GetConfigAsync_WhenTheFirstLineOnlyResemblesARejection_ReturnsTheReply(string firstLine)
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config"] = [firstLine, "hostname router", "end"];

		// Act
		string config = await session.GetConfigAsync(ConfigSource.Running, Ct);

		// Assert
		Assert.StartsWith(firstLine, config.TrimStart(), StringComparison.Ordinal);
		Assert.EndsWith("end", config, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an empty reply (or one of blank lines) is not a configuration.
	/// </summary>
	/// <param name="line">The only line the device prints.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public async Task GetConfigAsync_WhenTheReplyIsBlank_Throws(string line)
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config"] = [line];

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.GetConfigAsync(ConfigSource.Running, Ct));

		// Assert
		Assert.Contains("no text", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the caret marker line that IOS, ASA, Junos and Huawei print above the error, and blank lines, are skipped: the error is the first line
	/// of text.
	/// </summary>
	/// <param name="marker">The lines above the error.</param>
	[Theory]
	[InlineData("            ^")]
	[InlineData("   ^  ^")]
	[InlineData("")]
	[InlineData("   ")]
	public async Task GetConfigAsync_WhenTheErrorFollowsMarkerAndBlankLines_Throws(string marker)
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config"] = ["", marker, "Command authorization failed."];

		// Act and Assert
		await Assert.ThrowsAsync<DeviceConfigException>(() => session.GetConfigAsync(ConfigSource.Running, Ct));
	}

	/// <summary>
	/// Verifies that a reply of nothing but caret markers is not a configuration either, and is reported like an empty one.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WhenTheReplyHoldsOnlyCaretMarkers_ThrowsLikeAnEmptyReply()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config"] = ["            ^", "   ^"];

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.GetConfigAsync(ConfigSource.Running, Ct));

		// Assert
		Assert.Contains("no text", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a banner that says <c>access denied</c> (or anything else a rejection says) does not make a real configuration a rejection, also when the
	/// configuration is so small that the banner lies within the first kilobyte: only the first line of text is searched.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WhenTheBannerOfASmallConfigurationSaysAccessDenied_ReturnsTheConfiguration()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config"] =
		[
			"Building configuration...",
			"Current configuration : 250 bytes",
			"hostname router",
			"banner motd ^C",
			"Access denied to unauthorized users.",
			"Permission denied. Command authorization failed for guests.",
			"% Invalid input is logged.",
			"^C",
			"end",
		];

		// Act
		string config = await session.GetConfigAsync(ConfigSource.Running, Ct);

		// Assert
		Assert.Contains("Access denied to unauthorized users.", config, StringComparison.Ordinal);
		Assert.EndsWith("end", config, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the same for a banner on the second line: the words only count in the first line of text.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WhenTheSecondLineSaysAccessDenied_ReturnsTheConfiguration()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config"] = ["Building configuration...", "Access denied. Authorized users only.", "hostname router", "end"];

		// Act
		string config = await session.GetConfigAsync(ConfigSource.Running, Ct);

		// Assert
		Assert.Contains("hostname router", config, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the words deeper in a real configuration (a banner, a description) do not turn it into a rejection: only the first line of text is searched.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WhenARejectionTextAppearsDeepInARealConfiguration_ReturnsIt()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		string filler = new('x', 1200);
		device.ShowOutputs["show running-config"] = ["Building configuration...", "hostname router", $"description {filler}", "banner motd ^C", "% Invalid input", "Permission denied", "^C", "end"];

		// Act
		string config = await session.GetConfigAsync(ConfigSource.Running, Ct);

		// Assert
		Assert.Contains("% Invalid input", config, StringComparison.Ordinal);
		Assert.EndsWith("end", config, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an ordinary configuration whose lines merely resemble the markers (indented, mid-line) is returned.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithAnOrdinaryConfiguration_ReturnsIt()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config"] = ["Building configuration...", "!", "hostname router", "interface Gi0/1", " description no error: access is fine", "end"];

		// Act
		string config = await session.GetConfigAsync(ConfigSource.Running, Ct);

		// Assert
		Assert.Contains("hostname router", config, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the check also applies to an explicit retrieval command, and that the driver's default error pattern (when it defines one) is honoured.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithADriverErrorPattern_RefusesAReplyThatMatchesIt()
	{
		// Arrange
		DeviceDriverRegistry registry = new DeviceDriverRegistryBuilder().Add("custom_config", static () => new PatternDriver()).Build();
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show running-config"] = ["Sorry, the configuration is locked", "hostname router"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("custom_config", _time, driverRegistry: registry));

		// Act and Assert
		await Assert.ThrowsAsync<DeviceConfigException>(() => session.GetConfigAsync(ConfigSource.Running, Ct));
	}

	/// <summary>A driver whose <see cref="DeviceDriver.DefaultErrorPattern"/> flags a platform-specific rejection.</summary>
	private sealed class PatternDriver() : DeviceDriver(CiscoDescriptors.Ios)
	{
		/// <inheritdoc/>
		public override string DefaultErrorPattern => "^Sorry,";

		/// <inheritdoc/>
		public override string? GetConfigCommand(ConfigSource source) => CiscoDescriptors.ConfigCommand(source);
	}

	/// <summary>
	/// Verifies that a driver without a configuration command fails before anything is sent, with the unchanged message (the client adds the guidance about the option that supplies a command).
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_OnADriverWithoutACommand_ThrowsUnsupportedBeforeSendingAnything()
	{
		// Arrange
		ManualTimeProvider time = new();
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(time);
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, time);
		int writes = transport.Writes.Count;

		// Act
		Task<string> get = session.GetConfigAsync(ConfigSource.Running, TestSessions.Token);

		// Assert
		DeviceUnsupportedException exception = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => get);
		Assert.Equal("Device type 'generic' cannot display the Running configuration.", exception.Message);
		Assert.Equal(writes, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that an explicit command makes a driver without a configuration command work.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_OnADriverWithoutACommandButWithAnOverride_SendsIt()
	{
		// Arrange
		ManualTimeProvider time = new();
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show version"] = ["Cisco IOS Software"];
		ScriptedDeviceTransport transport = device.Attach(time);
		await using DeviceSession session = await TestSessions.OpenAsync("generic", transport, time);

		// Act
		string config = await session.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { Command = "show version" }, TestSessions.Token);

		// Assert
		Assert.Contains("Cisco IOS Software", config, StringComparison.Ordinal);
	}

	#endregion

	/// <summary>
	/// Verifies that lines from a lazy sequence (a file) are sent like a list.
	/// </summary>
	[Fact]
	public async Task SendConfigFromFileAsync_WithLazyLines_SendsThemInOrder()
	{
		// Arrange
		(DeviceSession session, _, CiscoIosScript device) = await OpenIosAsync();
		await using DeviceSession scope = session;
		IEnumerable<string> Lines()
		{
			yield return "hostname edge01\n";
			yield return "ntp server 10.0.0.1\n";
		}

		// Act
		await session.SendConfigAsync(Lines(), null, Ct);

		// Assert
		Assert.Equal(["hostname edge01", "ntp server 10.0.0.1"], device.AppliedConfig);
	}
}

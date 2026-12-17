// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Frr;

/// <summary>
/// Scripted-transcript tests of the <c>frr</c> driver (FRRouting <c>vtysh</c>) that read nothing of the internals of the core: the registration of the key, the session preparation, the login noise before the first prompt, the commands, the configuration sets and the rejections they
/// meet, the shell state a configuration set leaves, the save with its marker, the retrieval of a configuration and the cleanup.
/// </summary>
/// <remarks>
/// <para>
/// The transcripts are shaped by a capture of a real <c>vtysh</c> (FRR 10.7.1, image <c>quay.io/frrouting/frr:containerlab-10.7.1</c>, 2026-10-09; see <see cref="FrrScript"/>): a login banner with a complaint before the first prompt, the prompts <c>n1# </c>, <c>n1(config)# </c> and
/// <c>n1(config-if)# </c> (trailing space), <c>terminal width 511</c> rejected as an unknown command, and the harmless note printed when a configured interface is entered again. The config-set tests leave <see cref="ConfigOptions.ErrorPattern"/> unset on purpose, so they exercise the
/// default error pattern of the driver and not a pattern the test supplies. The tests that read the base prompt that the session found, the driver of the session, or the privileged, configuration-mode and save entry points of the session are in the test project of the core; the
/// configuration mode and the save are exercised here through the public entry points that use them, the sending of a configuration set and the entering and leaving of the mode. The package declares no read of its own: every read of the session (login, prompt, paging, version, mode
/// switches, save) is a read of the descriptor-driven flows of NetTiller.Core, and its limits and timeouts are pinned there.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class FrrSessionTests
{
	private static readonly TimeSpan _pause = TimeSpan.FromMilliseconds(600);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Commands

	/// <summary>
	/// Verifies that a show command returns its output without the echoed command and without the trailing prompt (which ends with a space).
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendCommandAsync_ShowInterface_ReturnsTheOutputWithoutEchoAndPrompt()
	{
		// Arrange
		FrrScript device = new("n1");
		device.ShowOutputs["show interface eth1"] = ["Interface eth1 is up, line protocol is up", "  vrf: default"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show interface eth1", null, Ct);

		// Assert
		Assert.Equal("Interface eth1 is up, line protocol is up\n  vrf: default", result.Output);
		Assert.Equal("n1#", result.Prompt);
		Assert.Equal(["\n", "show interface eth1\n"], transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that vtysh's answer to a command it does not know (the plural <c>show interfaces</c>) comes back as ordinary output.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendCommandAsync_WithAnUnknownCommand_ReturnsTheUnknownCommandText()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync("show interfaces eth1", null, Ct);

		// Assert
		Assert.Equal("% Unknown command: show interfaces eth1", result.Output);
	}

	#endregion

	#region Modes

	/// <summary>
	/// Verifies the exact writes of entering and leaving the configuration mode: <c>configure terminal</c> and <c>end</c>, each after the Enter that finds the prompt, and the device ends in the exec mode.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task EnterAndExitConfigModeAsync_RoundTrip_UsesConfigureTerminalAndEnd()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.EnterConfigModeAsync(null, Ct);
		bool inConfig = device.InConfig;
		await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.True(inConfig);
		Assert.False(device.InConfig);
		Assert.Equal(
			["\n", "configure terminal\n", "\n", "end\n"],
			transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that an interface sub-mode prompt (<c>n1(config-if)# </c>) still counts as configuration mode: the session that a configuration set left in the sub-mode leaves the mode with one <c>end</c>, and the device is in the exec mode afterwards.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task ExitConfigModeAsync_FromAnInterfaceSubMode_WritesEndAndLeavesTheMode()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		_ = await session.SendConfigAsync(["interface eth1"], new ConfigOptions { ExitConfigMode = false }, Ct);
		int writesAfterConfig = transport.Writes.Count;

		// Act
		await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Equal("n1# ", device.Prompt);
		Assert.False(device.InConfig);
		Assert.Contains("end\n", transport.Writes.Skip(writesAfterConfig));
	}

	/// <summary>
	/// Verifies that a configuration set that is told to stay in the mode leaves the device at the interface sub-mode prompt, which the session keeps as the configuration mode.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithoutLeavingTheMode_LeavesTheDeviceAtTheSubModePrompt()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);

		// Act
		_ = await session.SendConfigAsync(["interface eth1"], new ConfigOptions { ExitConfigMode = false }, Ct);

		// Assert
		Assert.Equal("n1(config-if)# ", device.Prompt);
		Assert.True(device.InConfig);
		Assert.DoesNotContain("end\n", transport.Writes);
	}

	#endregion

	#region Sending configuration lines

	/// <summary>
	/// Verifies the exact writes of a configuration set with the default error pattern: enter, each command, exit.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithCommands_EntersSendsAndExitsConfigMode()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.SendConfigAsync(["interface eth1", "shutdown"], null, Ct);

		// Assert
		Assert.Equal(
			["\n", "configure terminal\n", "\n", "interface eth1\n", "shutdown\n", "\n", "end\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(["interface eth1", "shutdown"], device.AppliedConfig);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that entering an interface that already holds configuration, which makes vtysh print <c>% Configuration applied with notes:</c> and <c>No changes found to be committed!</c>, is not an error under the default error pattern, and that the note comes back in the output.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenAConfiguredInterfaceIsEnteredAgain_IsNotAnError()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		await session.SendConfigAsync(["interface eth1", "shutdown"], null, Ct);

		// Act
		ConfigResult result = await session.SendConfigAsync(["interface eth1", "no shutdown"], null, Ct);

		// Assert
		Assert.Contains("% Configuration applied with notes:", result.Output, StringComparison.Ordinal);
		Assert.Contains("No changes found to be committed!", result.Output, StringComparison.Ordinal);
		Assert.Equal(["interface eth1", "shutdown", "interface eth1", "no shutdown"], device.AppliedConfig);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a line vtysh answers with <c>% Unknown command</c> stops the send under the default error pattern, names the offending line, and leaves configuration mode; the lines after it are not sent.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheDeviceReportsAnUnknownCommand_ThrowsDeviceConfigExceptionAndLeavesConfigMode()
	{
		// Arrange
		FrrScript device = new("n1");
		device.RejectedConfig.Add("bogus command");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["interface eth1", "bogus command", "description never sent"], null, Ct));

		// Assert
		Assert.Equal("bogus command", exception.Command);
		Assert.Contains("% Unknown command", exception.MatchedError, StringComparison.Ordinal);
		Assert.DoesNotContain("bogus command", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("description never sent\n", transport.Writes);
		Assert.False(device.InConfig);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
	}

	/// <summary>
	/// Verifies that each of vtysh's other rejection texts stops a configuration set under the default error pattern.
	/// </summary>
	/// <param name="rejection">The text vtysh prints for the rejected line.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("% Command incomplete: ip route")]
	[InlineData("% Ambiguous command: ip r")]
	[InlineData("% Can't find interface eth9")]
	public async Task SendConfigAsync_WhenTheDeviceRejectsALine_ThrowsDeviceConfigException(string rejection)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(rejection);
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On("odd line\n", "odd line\r\n" + rejection + "\r\nn1(config)# ");
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["odd line"], null, Ct));

		// Assert
		Assert.Equal("odd line", exception.Command);
		Assert.StartsWith("% ", exception.MatchedError, StringComparison.Ordinal);
		Assert.Contains(rejection[..rejection.IndexOf(' ', 2)], exception.MatchedError, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a reply that holds only notes and complaints that vtysh prints for a line it applied is not a rejection: the lines are applied and the set returns its output.
	/// </summary>
	/// <param name="note">The text vtysh prints for the applied line.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("% Configuration applied with notes:\r\nNo changes found to be committed!\r\n")]
	[InlineData("% Can't open configuration file /etc/frr/vtysh.conf due to 'No such file or directory'.\r\n")]
	[InlineData("Note: this version of vtysh never writes vtysh.conf\r\n")]
	[InlineData("Configuration file[/etc/frr/frr.conf] processing failure: 11\r\n")]
	public async Task SendConfigAsync_WhenTheDevicePrintsANote_IsNotAnError(string note)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(note);
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On("hostname edge1\n", "hostname edge1\r\n" + note + "n1(config)# ");
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["hostname edge1"], null, Ct);

		// Assert
		Assert.Contains(note.Trim().Split("\r\n")[0], result.Output, StringComparison.Ordinal);
		Assert.False(device.InConfig);
	}

	#endregion

	#region Default error pattern

	/// <summary>
	/// Verifies that the harmless lines vtysh prints are not rejections: the configured-interface note, the banner complaint about <c>vtysh.conf</c>, and the notes that <c>write memory</c> prints.
	/// </summary>
	/// <param name="line">A line vtysh prints that is not a rejection.</param>
	[Theory]
	[InlineData("% Configuration applied with notes:\r\nNo changes found to be committed!\r\n")]
	[InlineData("% Can't open configuration file /etc/frr/vtysh.conf due to 'No such file or directory'.\r\n")]
	[InlineData("Note: this version of vtysh never writes vtysh.conf\r\n")]
	[InlineData("Configuration file[/etc/frr/frr.conf] processing failure: 11\r\n")]
	public void DefaultErrorPattern_HarmlessVtyshLines_DoNotMatch(string line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		Regex pattern = new(TestRegistries.Build(static drivers => drivers.AddFrrDriver()).Resolve("frr").DefaultErrorPattern, RegexOptions.Multiline, TimeSpan.FromSeconds(1));

		// Act & Assert
		Assert.DoesNotMatch(pattern, line);
	}

	/// <summary>
	/// Verifies that the whole login banner of the captured image contains no rejection.
	/// </summary>
	[Fact]
	public void DefaultErrorPattern_TheWholeLoginBanner_DoesNotMatch()
	{
		// Arrange
		Regex pattern = new(TestRegistries.Build(static drivers => drivers.AddFrrDriver()).Resolve("frr").DefaultErrorPattern, RegexOptions.Multiline, TimeSpan.FromSeconds(1));

		// Act & Assert
		Assert.DoesNotMatch(pattern, FrrScript.BANNER);
	}

	#endregion

	#region Cleanup

	/// <summary>
	/// Verifies that disposing right after the open, whose last prompt still shows the exec mode, logs out with <c>exit</c> at once: the mode is known, so no Enter asks for it first.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task DisposeAsync_InExecMode_WritesExitAtOnce()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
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
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task DisposeAsync_InConfigMode_LeavesConfigModeThenLogsOut()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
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
}

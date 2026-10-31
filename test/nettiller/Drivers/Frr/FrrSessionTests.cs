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
public sealed class FrrSessionTests
{
	private static readonly TimeSpan _pause = TimeSpan.FromMilliseconds(600);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Registration

	/// <summary>
	/// Verifies that <c>frr</c> runs the FRR driver of this package, that its platform accepts the login of the transport only, and that there is no key with a protocol suffix.
	/// </summary>
	[Fact]
	public void Registry_FrrKey_ResolvesTheFrrDriverOverSshOnly()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.AddFrrDriver());

		// Act
		bool described = registry.TryGetPlatform("frr", out PlatformDescriptor? platform);

		// Assert
		Assert.IsType<FrrDriver>(registry.Resolve("frr"));
		Assert.IsType<FrrDriver>(registry.Resolve("  FRR "));
		Assert.True(described);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], platform!.AcceptedLogins);
		Assert.Contains("frr", registry.DeviceTypes);
		Assert.DoesNotContain("frr_ssh", registry.DeviceTypes);
		Assert.DoesNotContain("frr_telnet", registry.DeviceTypes);
		Assert.Throws<DeviceUnsupportedException>(() => registry.Resolve("frr_telnet"));
		Assert.Throws<DeviceUnsupportedException>(() => registry.Resolve("frr_ssh"));
	}

	/// <summary>
	/// Verifies that the registry of the default drivers of the test kit, which a host gets from the umbrella package, resolves the driver of this package for <c>frr</c>.
	/// </summary>
	[Fact]
	public void Registry_OfTheDefaultDrivers_ResolvesTheFrrDriverOfThisPackage()
	{
		// Act
		DeviceDriver driver = AllDrivers.Registry.Resolve("frr");

		// Assert
		Assert.IsType<FrrDriver>(driver);
		Assert.Equal("GoldBull.NetTiller.Drivers.Frr", driver.GetType().Assembly.GetName().Name);
	}

	/// <summary>
	/// Verifies the commands and capability flags of the platform that a driver reports: paging off, no terminal width command (vtysh rejects it), <c>write memory</c> as the save command, no commit model, no enable mode, and the Cisco-style configuration mode commands.
	/// </summary>
	[Fact]
	public void Driver_Profile_MatchesTheCapturedVtysh()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.AddFrrDriver());
		DeviceDriver driver = registry.Resolve("frr");
		Assert.True(registry.TryGetPlatform("frr", out PlatformDescriptor? platform));

		// Assert
		Assert.Equal(["terminal length 0"], platform.Setup.Select(static step => step.Command));
		Assert.DoesNotContain(platform.Setup, static step => step.Role == SetupStepRole.Width);
		Assert.Equal("write memory", platform.Save!.Command);
		Assert.False(driver.SupportsCommit);
		Assert.False(driver.RequiresCommitToPersist);
		Assert.False(driver.DiscardsUncommittedOnExit);
		Assert.False(driver.SupportsCandidateDiscard);
		Assert.False(driver.SupportsEnableMode);
		Assert.True(driver.SupportsConfigMode);
		Assert.Equal("configure terminal", platform.Config!.EnterCommand);
		Assert.Equal("end", platform.Config.ExitCommand);
		Assert.Equal(PlatformMode.Config, platform.Prompt.Modes.Single().Mode);
		Assert.Matches(platform.Prompt.Modes.Single().Pattern, "n1(config)# ");
		Assert.DoesNotMatch(platform.Prompt.Modes.Single().Pattern, "n1# ");
		Assert.Equal("exit", platform.Terminal.LogoutCommand);
		Assert.Equal(["#"], platform.Prompt.Terminators);
		Assert.Equal("\n", platform.Terminal.EnterSequence);
		Assert.Equal("show running-config", driver.GetConfigCommand(ConfigSource.Running));
		Assert.Null(driver.GetConfigCommand(ConfigSource.Startup));
	}

	/// <summary>
	/// Verifies that the parser platform of the device type is <c>frr</c> (there are no vendored templates for it, so parsing reports no template), and that the platform has no fallback platform of templates.
	/// </summary>
	[Fact]
	public void GetTemplatePlatform_WithTheFrrDeviceType_ReturnsFrrWithoutFallback()
	{
		// Arrange
		DeviceDriver driver = TestRegistries.Build(static drivers => drivers.AddFrrDriver()).Resolve("frr");

		// Act
		string platform = driver.GetTemplatePlatform("frr");
		IReadOnlyList<string> platforms = driver.GetTemplatePlatforms("frr");

		// Assert
		Assert.Equal("frr", platform);
		Assert.Equal(["frr"], platforms);
	}

	/// <summary>
	/// Verifies that the registry of a host that did not add the driver cannot open a session for the device type <c>frr</c>: the type is unknown there, and the transport is disposed.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_FrrOnAHostWithoutTheDriver_IsUnsupported()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.RemoveFrrDriver());
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync(transport, TestSessions.Options("frr", _time, driverRegistry: registry));

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => open);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that the FRR driver serves SSH only: a session over a protocol that logs in with a dialog in the session (Telnet) is refused as unsupported and the transport is disposed.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_FrrOverTelnet_IsUnsupported()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("frr", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => open);
		Assert.True(transport.Disposed);
	}

	#endregion

	#region Session preparation

	/// <summary>
	/// Verifies the exact writes of session preparation: the session's Enter, paging off, then prompt detection, and that no terminal width command is sent (the device would answer it with <c>% Unknown command</c>), and that the preparation leaves the session in the
	/// privileged mode of the device.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_Frr_WritesPagingAndNoTerminalWidth()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);

		// Assert
		Assert.Equal(["\n", "terminal length 0\n", "\n"], transport.Writes);
		Assert.DoesNotContain(transport.Writes, static write => write.Contains("terminal width", StringComparison.Ordinal));
		Assert.True(session.IsShellStateKnown);
		Assert.False(device.InConfig);
		Assert.False(device.LoggedOut);
	}

	/// <summary>
	/// Verifies that the login noise before the first prompt, which holds a <c>&gt;</c> (<c>ssh root@&lt;node&gt;</c>), is not taken for the prompt: the prompt that the first command reports is the host name and the terminator, not a line of the banner.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_FrrBannerWithAnAngleBracket_ReportsTheRealPromptWithTheFirstCommand()
	{
		// Arrange
		FrrScript device = new("n1");
		device.ShowOutputs["show test"] = ["line one"];
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		CommandResult result = await session.SendCommandAsync("show test", null, Ct);

		// Assert
		Assert.Contains("<node>", FrrScript.BANNER, StringComparison.Ordinal);
		Assert.Equal("n1#", result.Prompt);
		Assert.Equal("line one", result.Output);
	}

	/// <summary>
	/// Verifies that the prompt keeps a long host name whole: <c>vtysh</c> does not abbreviate its prompt, so (unlike IOS) there is nothing to cut, and the prompt that a command reports is the host name and the terminator.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_FrrWithLongHostname_ReportsTheFullPrompt()
	{
		// Arrange
		FrrScript device = new("spine-frankfurt-rack-12-leaf-03");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync("show nothing", null, Ct);

		// Assert
		Assert.Equal("spine-frankfurt-rack-12-leaf-03#", result.Prompt);
	}

	/// <summary>
	/// Verifies that a login whose banner stops after its <c>&gt;</c> for longer than the settle time is not taken for a prompt: nothing but the first Enter is written before the first <c>#</c>, the first command gets its own reply, and the prompt it reports is the host name that
	/// follows the rest of the login noise.
	/// </summary>
	/// <remarks>
	/// The device is the FRR script, whose transport is replaced by one that delivers the login text in two parts, split right after the <c>&gt;</c> of the banner and a pause longer than the settle time apart. The device is not up before the second part has arrived: a key press before it is
	/// lost. Session preparation nudges the device with one Enter at once, which is lost too; it writes nothing else before the first <c>#</c>.
	/// </remarks>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session takes ownership of the transport and disposes it.")]
	public async Task OpenAsync_WhenTheBannerStopsAfterItsAngleBracket_WaitsForTheFirstHash()
	{
		// Arrange
		FrrScript device = new("n1");
		device.ShowOutputs["show test"] = ["line one"];
		await using ScriptedDeviceTransport playing = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?>? inner = playing.Responder;
		DateTimeOffset up = _time.GetUtcNow() + _pause;
		List<string> lost = [];
		ScriptedDeviceTransport transport = new(_time, "n1# ")
		{
			Responder = data =>
			{
				if (_time.GetUtcNow() < up)
				{
					lost.Add(data);
					return [];
				}

				return inner?.Invoke(data);
			},
		};
		int cut = FrrScript.BANNER.IndexOf("<node>", StringComparison.Ordinal) + "<node>".Length;
		transport.Emit(FrrScript.BANNER[..cut]);
		transport.EmitAfter(_pause, FrrScript.BANNER[cut..] + device.Prompt);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		CommandResult result = await session.SendCommandAsync("show test", null, Ct);

		// Assert
		Assert.Equal(["\n"], lost);
		Assert.Equal("line one", result.Output.ReplaceLineEndings("\n").Trim());
		Assert.Equal("n1#", result.Prompt);
	}

	/// <summary>
	/// Verifies that the device is privileged from the first prompt: the session reports enable mode without writing anything.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task IsEnabledAsync_OnFrr_IsTrueAndSendsNothing()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		bool enabled = await session.IsEnabledAsync(Ct);

		// Assert
		Assert.True(enabled);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	#endregion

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

	#region Save and retrieval

	/// <summary>
	/// Verifies that <c>SaveAfter</c> saves once, from exec mode after the configuration mode was left, with <c>write memory</c> and no confirmation, and that the result says so.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithSaveAfter_SavesOnceAfterLeavingConfigMode()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["hostname edge1"], new ConfigOptions { SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Saved);
		Assert.False(result.Committed);
		Assert.Equal(1, device.SaveCount);
		List<string> writes = [.. transport.Writes.Skip(writesAfterOpen)];
		Assert.True(writes.IndexOf("end\n") < writes.IndexOf("write memory\n"));
		Assert.Equal(1, writes.Count(static write => write == "write memory\n"));
		Assert.DoesNotContain(writes, static write => write.StartsWith("copy ", StringComparison.Ordinal));
		Assert.Contains("Configuration saved to /etc/frr/zebra.conf", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a reply of <c>write memory</c> without the line that reports a saved file fails the save with a configuration exception that names the command and keeps the device text, and that the shell state of the session stays known.
	/// </summary>
	/// <param name="reply">What the device prints between the echo and the prompt.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("Warning: could not open /etc/frr/zebra.conf\r\n")]
	[InlineData("Building Configuration...\r\n")]
	[InlineData("CONFIGURATION SAVED TO /etc/frr/zebra.conf\r\n")]
	[InlineData("")]
	public async Task SendConfigAsync_WithSaveAfterAndAReplyWithoutTheSavedMarker_ThrowsAConfigException(string reply)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		transport.On("write memory\n", "write memory\r\n" + reply + "n1# ");

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["hostname edge1"], new ConfigOptions { SaveAfter = true }, Ct));

		// Assert
		Assert.Equal("Saving the configuration failed; the device did not report success.", failure.Message);
		Assert.Equal("write memory", failure.Command);
		Assert.Null(failure.MatchedError);
		Assert.Contains(reply.Trim().Replace("\r\n", "\n", StringComparison.Ordinal), failure.Output, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, failure.FailureKind);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the reply of the scripted device, which holds one saved line per daemon, is a success, and that the line of a single daemon is enough, with a capital or a small first letter.
	/// </summary>
	/// <param name="reply">What the device prints between the echo and the prompt.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(FrrScript.WRITE_MEMORY_OUTPUT)]
	[InlineData("Configuration saved to /etc/frr/zebra.conf\r\n")]
	[InlineData("configuration saved to /etc/frr/zebra.conf\r\n")]
	public async Task SendConfigAsync_WithSaveAfterAndTheSavedMarker_Succeeds(string reply)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		transport.On("write memory\n", "write memory\r\n" + reply + "n1# ");

		// Act
		ConfigResult result = await session.SendConfigAsync(["hostname edge1"], new ConfigOptions { SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Saved);
		Assert.Contains("saved to /etc/frr/zebra.conf", result.Output, StringComparison.Ordinal);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that FRR has no commit model.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task CommitAsync_OnFrr_ThrowsDeviceUnsupportedException()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		int writes = transport.Writes.Count;

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => commit);
		Assert.Equal(writes, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that only the running configuration can be retrieved (<c>show running-config</c>): vtysh has no startup configuration to read back, and the refusal of the startup configuration is made before anything is written.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task GetConfigAsync_WithRunningAndStartup_SupportsOnlyRunning()
	{
		// Arrange
		FrrScript device = new("n1");
		device.ShowOutputs["show running-config"] = ["Building configuration...", string.Empty, "Current configuration:", "!", "hostname n1", "!", "end"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);

		// Act
		string running = await session.GetConfigAsync(ConfigSource.Running, Ct);
		int writes = transport.Writes.Count;
		Task<string> startup = session.GetConfigAsync(ConfigSource.Startup, Ct);

		// Assert
		Assert.Contains("hostname n1", running, StringComparison.Ordinal);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => startup);
		Assert.Equal(writes, transport.Writes.Count);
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

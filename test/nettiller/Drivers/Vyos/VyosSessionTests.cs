// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

/// <summary>
/// Scripted-transcript tests of the <c>vyos</c> driver that read nothing of the internals of the core: the registration of the three keys, the session preparation, the commands, the configuration sets and the rejections they meet, the commit with its comment, the save, the
/// retrieval of a configuration, the cleanup, the waiting of the session and the shell state a configuration set leaves.
/// </summary>
/// <remarks>
/// <para>
/// Expected write sequences are the writes of the documented VyOS dialogue, played by a small simulator (see <c>VyosScript</c>): session preparation, the check of the configuration mode, entering and leaving the mode, commit, sending a configuration set, save, and the cleanup
/// that logs out. The tests that read the base prompt that the session found, the driver of the session, or the privileged, configuration-mode and save entry points of the session are in the test project of the core; the configuration mode and the save are exercised here through
/// the public entry points that use them, the sending of a configuration set and the entering and leaving of the mode. The package declares no read of its own: every read of the session (login, prompt, paging, mode switches, commit, save) is a read of the descriptor-driven flows
/// of NetTiller.Core, and its limits are pinned there; what the data of this package decides about them (the settle of the paging step, the late prompt of a commit, the commit timeout that the description leaves at the default) is pinned here with exact elapsed values on the fake
/// clock.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VyosSessionTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Registration and the preparation of the session

	/// <summary>
	/// Verifies that all three keys run the VyOS driver of this package and that its platform accepts the login of the transport only: the registry of a host that added the driver resolves the driver for the name and for both aliases (also with white space and another letter case
	/// around the key), lists the three keys and no key with a protocol suffix, and refuses a key with a protocol suffix.
	/// </summary>
	[Fact]
	public void Registry_VyosKeys_ResolveTheVyosDriverOverSshOnly()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.AddVyosDriver());

		// Act
		bool described = registry.TryGetPlatform("vyos", out PlatformDescriptor? platform);

		// Assert
		Assert.IsType<VyosDriver>(registry.Resolve("vyos"));
		Assert.IsType<VyosDriver>(registry.Resolve("vyatta_vyos"));
		Assert.IsType<VyosDriver>(registry.Resolve("brocade_vyos"));
		Assert.IsType<VyosDriver>(registry.Resolve("  Vyatta_VyOS "));
		Assert.True(described);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], platform!.AcceptedLogins);
		Assert.Contains("vyos", registry.DeviceTypes);
		Assert.Contains("vyatta_vyos", registry.DeviceTypes);
		Assert.Contains("brocade_vyos", registry.DeviceTypes);
		Assert.DoesNotContain("vyos_ssh", registry.DeviceTypes);
		Assert.DoesNotContain("vyos_telnet", registry.DeviceTypes);
		Assert.Throws<DeviceUnsupportedException>(() => registry.Resolve("vyos_telnet"));
		Assert.Throws<DeviceUnsupportedException>(() => registry.Resolve("vyos_ssh"));
	}

	/// <summary>
	/// Verifies that the registry of the default drivers of the test kit, which a host gets from the umbrella package, resolves the driver of this package for all three keys.
	/// </summary>
	/// <param name="key">The key that is resolved.</param>
	[Theory]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public void Registry_OfTheDefaultDrivers_ResolvesTheVyosDriverOfThisPackage(string key)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(key);

		// Act
		DeviceDriver driver = AllDrivers.Registry.Resolve(key);

		// Assert
		Assert.IsType<VyosDriver>(driver);
		Assert.Equal("GoldBull.NetTiller.Drivers.Vyos", driver.GetType().Assembly.GetName().Name);
	}

	/// <summary>
	/// Verifies the capability flags that a driver reports: a commit model that needs a commit to persist, the candidate that is dropped when the mode is left, the configuration mode, and no enable mode.
	/// </summary>
	[Fact]
	public void Driver_Flags_AreThoseOfACandidateModelWithoutEnableMode()
	{
		// Arrange
		DeviceDriver driver = TestRegistries.Build(static drivers => drivers.AddVyosDriver()).Resolve("vyos");

		// Assert
		Assert.True(driver.SupportsCommit);
		Assert.True(driver.RequiresCommitToPersist);
		Assert.True(driver.DiscardsUncommittedOnExit);
		Assert.True(driver.SupportsConfigMode);
		Assert.False(driver.SupportsEnableMode);
	}

	/// <summary>
	/// Verifies that a host that did not add the driver cannot open a session for any of the three device types: the type is unknown there, and the transport is disposed.
	/// </summary>
	/// <param name="deviceType">The device type that is opened.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public async Task OpenAsync_VyosOnAHostWithoutTheDriver_IsUnsupported(string deviceType)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(deviceType);
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.RemoveVyosDriver());
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync(transport, TestSessions.Options(deviceType, _time, driverRegistry: registry));

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => open);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that the VyOS driver serves SSH only: a session over a protocol that logs in with a dialog in the session (Telnet) is refused as unsupported and the transport is disposed.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_VyosOverTelnet_IsUnsupported()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("vyos", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => open);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies the exact writes of session preparation for every device type of the platform (Enter, prompt detection, terminal width, then terminal length), and that the prompt that the first command reports is the user, the host and the working directory of the device, whichever
	/// name the session was opened under.
	/// </summary>
	/// <param name="deviceType">The device type that is opened.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public async Task OpenAsync_VyosDeviceTypes_WriteThePreparationSequenceAndReportTheOperationalPrompt(string deviceType)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(deviceType);
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);
		CommandResult result = await session.SendCommandAsync("show nothing", null, Ct);

		// Assert
		Assert.Equal(["\n", "\n", "set terminal width 512\n", "set terminal length 0\n"], transport.Writes.Take(4));
		Assert.Equal("vyos@vyos:~$", result.Prompt);
		Assert.False(device.InConfig);
		Assert.False(device.LoggedOut);
	}

	/// <summary>
	/// Verifies that the prompt keeps the user and a long host name whole: the prompt that a command reports is <c>user@host:~$</c>.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_WithOtherUserAndHostname_ReportsUserAtHostnameInThePrompt()
	{
		// Arrange
		VyosScript device = new("edge-router-01", "admin");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync("show nothing", null, Ct);

		// Assert
		Assert.Equal("admin@edge-router-01:~$", result.Prompt);
	}

	/// <summary>
	/// Verifies that VyOS has no enable mode: the session is privileged from the first prompt, so the question whether it is writes nothing to the device.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task IsEnabledAsync_OnVyos_IsTrueAndWritesNothing()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		bool enabled = await session.IsEnabledAsync(Ct);

		// Assert
		Assert.True(enabled);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	#endregion

	#region Configuration mode, through the public entry points

	/// <summary>
	/// Verifies the configuration-mode round trip through the public entry points: the commands that are sent are <c>configure</c> and <c>exit</c> only (apart from bare Enter keys that probe the prompt), the device is in configuration mode after the first and not after the
	/// second, the output of the entering holds the context line, and nothing is discarded.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task EnterAndExitConfigModeAsync_RoundTrip_SendsConfigureAndExitOnly()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string enterOutput = await session.EnterConfigModeAsync(null, Ct);
		bool inConfigAfterEnter = device.InConfig;
		await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Contains("[edit]", enterOutput, StringComparison.Ordinal);
		Assert.True(inConfigAfterEnter);
		Assert.False(device.InConfig);
		Assert.Equal(["configure\n", "exit\n"], transport.Writes.Skip(writesAfterOpen).Where(static write => write != "\n"));
	}

	/// <summary>
	/// Verifies that the exit of a session that is in the operational mode writes no <c>exit</c>, which would log the session out, although a configuration prompt of an earlier command is still in the buffer and the device answers the probe of the prompt late (400 ms here, later
	/// than the short silence the check watches for): the buffer is cleared before the probe, so the answer of the device decides. Fails on a check that reads the stale prompt.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task ExitConfigModeAsync_InTheOperationalModeWithAStaleConfigurationPromptBuffered_WritesNoExit()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;
		transport.Emit("[edit]\r\nvyos@vyos# ");
		transport.On("\n", [new ScriptChunk("\r\nvyos@vyos:~$ ", TimeSpan.FromMilliseconds(400))]);

		// Act
		await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.DoesNotContain("exit\n", transport.Writes.Skip(writesAfterOpen));
		Assert.False(device.LoggedOut);
	}

	/// <summary>
	/// Verifies that the last prompt of the answer decides the mode when VyOS prints a configuration prompt before the operational one in the same answer: the session is in the operational mode, so the exit writes no <c>exit</c>.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheAnswerHoldsAConfigurationPromptThenTheOperationalOne_WritesNoExit()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;
		transport.On("\n", "\r\n[edit]\r\r\nvyos@vyos# \r\nvyos@vyos:~$ ");

		// Act
		await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.DoesNotContain("exit\n", transport.Writes.Skip(writesAfterOpen));
		Assert.False(device.LoggedOut);
	}

	/// <summary>
	/// Verifies that a prompt repainted a moment after the answer is part of it: the operational prompt, repainted 150 ms later behind a stale configuration prompt, is the last one and wins, so the exit writes no <c>exit</c>.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheLastPromptArrivesAfterAShortGap_WritesNoExit()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;
		transport.On("\n", [new ScriptChunk("\r\n[edit]\r\r\nvyos@vyos# "), new ScriptChunk("\r\nvyos@vyos:~$ ", TimeSpan.FromMilliseconds(150))]);

		// Act
		await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.DoesNotContain("exit\n", transport.Writes.Skip(writesAfterOpen));
		Assert.False(device.LoggedOut);
	}

	/// <summary>
	/// Verifies, as the other side of the three tests above, that the exit of a session that is in the configuration mode writes the <c>exit</c> and leaves the mode, and that the session is still open afterwards.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task ExitConfigModeAsync_InTheConfigurationMode_WritesExitAndKeepsTheSessionOpen()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);
		int writesBeforeExit = transport.Writes.Count;

		// Act
		await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Contains("exit\n", transport.Writes.Skip(writesBeforeExit));
		Assert.False(device.InConfig);
		Assert.False(device.LoggedOut);
	}

	#endregion

	#region Commit and save, through the public entry points

	/// <summary>
	/// Verifies that prompt-like text (<c>#</c>, the base prompt) inside the comment does not end the read at the command echo: the commit is made with the quoted comment, the output ends at the configuration prompt and the session stays in the configuration mode.
	/// </summary>
	/// <param name="comment">The comment.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("CHG #123")]
	[InlineData("moved to vyos@vyos")]
	public async Task CommitAsync_WithPromptLikeTextInComment_ReadsThroughToThePrompt(string comment)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(comment);
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		string output = await session.CommitAsync(comment, Ct);

		// Assert
		Assert.Equal([$"commit comment \"{comment}\""], device.Commits);
		Assert.EndsWith("vyos@vyos# ", output, StringComparison.Ordinal);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that a push that commits and saves works against both shapes of a successful save, the silent reply of VyOS 2026.03 (the platform accepts an empty reply) and the <c>Done</c> of older releases: both are committed and saved, the session is out of the configuration
	/// mode afterwards, and the commands that were sent are the lines and the commit, the exit that ends the push, and then the entering of the mode again for the save, the save and the exit, in that order.
	/// </summary>
	/// <param name="verbose"><see langword="true"/> for the <c>Saving configuration to ...</c> / <c>Done</c> reply of older releases, <see langword="false"/> for the silent reply of VyOS 2026.03.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendConfigAsync_WithCommitAfterAndSaveAfter_SavesWithBothShapesOfTheReply(bool verbose)
	{
		// Arrange
		VyosScript device = new() { SaveStyle = verbose ? VyosScript.SaveReplyStyle.Verbose : VyosScript.SaveReplyStyle.Silent };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["set system host-name edge"], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.True(result.Saved);
		Assert.Equal(["set system host-name edge"], device.Running);
		Assert.Equal(1, device.SaveCount);
		Assert.False(device.InConfig);
		Assert.Equal(["configure\n", "set system host-name edge\n", "commit\n", "exit\n", "configure\n", "save\n", "exit\n"], transport.Writes.Skip(writesAfterOpen).Where(static write => write != "\n"));
	}

	/// <summary>
	/// Verifies that a save the device answers with error text (the line a real VyOS printed when it could not write <c>config.boot</c>) after a commit that was confirmed is reported as a commit whose outcome is unknown in its second step: the change is on the device, the save is the
	/// inner failure, and the exception carries the device output but not in its message.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfterAndSaveAfterWhenTheSaveFails_ReportsTheCommittedChangeAndTheFailedSave()
	{
		// Arrange
		VyosScript device = new() { FailSave = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => session.SendConfigAsync(["set system host-name edge"], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct));

		// Assert
		Assert.True(failure.CommitConfirmed);
		DeviceConfigException inner = Assert.IsType<DeviceConfigException>(failure.InnerException);
		Assert.Equal("save", inner.Command);
		Assert.Contains("failed to write config file", inner.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("failed to write config file", failure.Message, StringComparison.Ordinal);
		Assert.Equal(["set system host-name edge"], device.Running);
		Assert.Equal(0, device.SaveCount);
	}

	/// <summary>
	/// Verifies that the bracketed-paste sequences a current rolling release wraps its replies in are not read as output: a commit that printed nothing and a silent save are both successes, and the output of a command in configuration mode carries no context line.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithCommitAndSaveRepliesInBracketedPasteSequences_CommitsAndSaves()
	{
		// Arrange
		const string WRAPPED_PROMPT = "\u001b[?2004l\r\u001b[?2004h[edit]\r\r\nvyos@vyos# ";
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		transport.On("commit\n", "commit\r\n" + WRAPPED_PROMPT);
		transport.On("save\n", "save\r\n" + WRAPPED_PROMPT);
		transport.On("compare\n", "compare\r\nNo changes.\r\n" + WRAPPED_PROMPT);

		// Act
		ConfigResult result = await session.SendConfigAsync(["set system host-name edge"], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct);

		await session.EnterConfigModeAsync(null, Ct);
		CommandResult compared = await session.SendCommandAsync("compare", null, Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.True(result.Saved);
		Assert.Equal("No changes.", compared.Output.Trim());
	}

	/// <summary>
	/// Verifies that the text of a commit refused by the lock of another commit fails the commit, alone and after a warning, which would otherwise mark the reply as a success.
	/// </summary>
	/// <param name="before">What the device prints in front of the text.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("")]
	[InlineData("WARNING: BGP neighbor \"192.0.2.9\" requires address-family!\r\n\r\n")]
	public async Task CommitAsync_WhenAnotherCommitHoldsTheConfiguration_ThrowsDeviceConfigException(string before)
	{
		// Arrange
		const string LOCKED = "Configuration system temporarily locked due to another commit in progress";
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);
		transport.On("commit\n", $"commit\r\n{before}{LOCKED}\r\n[edit]\r\r\nvyos@vyos# ");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("commit", exception.Command);
		Assert.Equal(LOCKED, exception.MatchedError);
	}

	/// <summary>
	/// Verifies that a warning of several lines, one of which says that something failed, is still a successful commit.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task CommitAsync_WithAWarningOfSeveralLines_Succeeds()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);
		transport.On("commit\n", "commit\r\n[ service ssh ]\r\n\r\nWARNING: the name lookup failed.\r\n         The service starts when the address\r\n         becomes reachable.\r\n\r\n[edit]\r\r\nvyos@vyos# ");

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Contains("becomes reachable.", output, StringComparison.Ordinal);
	}

	#endregion

	#region Waiting

	/// <summary>
	/// Verifies how long the open of a session takes on the fake clock when the device answers at once: exactly 900 ms, which is the settle of 300 ms that the paging step of the description waits for the channel to be quiet and the waits of the descriptor-driven open of the core.
	/// The figure is pinned so that a change of the settle of the description changes the open and fails the test.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_Vyos_TakesExactlyNineHundredMillisecondsWhenTheDeviceAnswersAtOnce()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		TimeSpan start = _time.Elapsed;

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		TimeSpan opened = _time.Elapsed - start;

		// Assert
		Assert.Equal(TimeSpan.FromMilliseconds(900), opened);
	}

	/// <summary>
	/// Verifies that the prompt of a commit that arrives long after the text is awaited: a configuration prompt that comes 30 s late, which is later than the default read timeout and well before the timeout of a commit, ends the commit, and the commit takes that long on the fake
	/// clock and not a moment longer than the late prompt needs.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task CommitAsync_WhenThePromptArrivesThirtySecondsLate_ReadsItAndTakesThatLong()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);
		transport.On("commit\n", [new ScriptChunk("commit\r\n"), new ScriptChunk("[edit]\r\nvyos@vyos# ", TimeSpan.FromSeconds(30))]);
		TimeSpan start = _time.Elapsed;

		// Act
		string output = await session.CommitAsync(null, Ct);
		TimeSpan elapsed = _time.Elapsed - start;

		// Assert
		Assert.EndsWith("vyos@vyos# ", output, StringComparison.Ordinal);
		Assert.Equal(TimeSpan.FromSeconds(30), elapsed);
	}

	/// <summary>
	/// Verifies that a commit whose prompt never arrives is given up at the commit timeout of the platform, which is the default of 120 s: the outcome of the commit is unknown (it was sent and nothing says it was applied), the cause is a read timeout and the fake clock has
	/// advanced by exactly that.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task CommitAsync_WhenThePromptNeverArrives_ReportsAnUnknownOutcomeAfterTheDefaultCommitTimeout()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);
		transport.On("commit\n", [new ScriptChunk("commit\r\n")]);
		TimeSpan start = _time.Elapsed;

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(null, Ct));
		TimeSpan elapsed = _time.Elapsed - start;

		// Assert
		Assert.False(failure.CommitConfirmed);
		Assert.IsType<DeviceReadTimeoutException>(failure.InnerException);
		Assert.Equal(TimeSpan.FromSeconds(120), elapsed);
	}

	#endregion

	#region The commands and the configuration sets

	/// <summary>
	/// Verifies that command output comes back without the trailing prompt.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendCommandAsync_ShowCommand_ReturnsOutputWithoutPrompt()
	{
		// Arrange
		VyosScript device = new();
		device.ShowOutputs["show version"] = ["Version:          VyOS 1.3.3", "Release train:    equuleus"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal(["\n", "show version\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("Version:          VyOS 1.3.3\nRelease train:    equuleus", result.Output);
		Assert.Equal("vyos@vyos:~$", result.Prompt);
	}

	/// <summary>
	/// Verifies that when VyOS refuses to exit with uncommitted changes the driver sends <c>exit discard</c>, which
	/// discards them.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task ExitConfigModeAsync_WithUncommittedChanges_SendsExitDiscard()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		await session.SendConfigAsync(["set system host-name edge"], new ConfigOptions { ExitConfigMode = false }, Ct);
		int writesBeforeExit = transport.Writes.Count;

		// Act
		string output = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Equal(["\n", "exit\n", "exit discard\n", "\n"], transport.Writes.Skip(writesBeforeExit));
		Assert.Contains("Cannot exit: configuration modified", output, StringComparison.Ordinal);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that leaving configuration mode without changes does not discard anything.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task ExitConfigModeAsync_WithoutChanges_DoesNotSendExitDiscard()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);

		// Act
		await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.DoesNotContain("exit discard\n", transport.Writes);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a configuration set without commit
	/// does not leave configuration mode (leaving would discard the candidate).
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithoutCommit_StaysInConfigModeWithTheCandidate()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["set system host-name edge", "set system time-zone UTC"], null, Ct);

		// Assert
		Assert.Equal(
			["\n", "configure\n", "\n", "set system host-name edge\n", "set system time-zone UTC\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.InConfig);
		Assert.Equal(["set system host-name edge", "set system time-zone UTC"], device.Candidate);
		Assert.Empty(device.Running);
		Assert.False(result.Committed);
	}

	/// <summary>
	/// Verifies the exact writes of a configuration set with commit: enter, lines, commit, then leave configuration mode
	/// (nothing is left to discard).
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfter_CommitsThenLeavesConfigMode()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["set system host-name edge", "set system time-zone UTC"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.Equal(
			["\n", "configure\n", "\n", "set system host-name edge\n", "set system time-zone UTC\n", "\n", "\n", "commit\n", "\n", "exit\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.True(result.Committed);
		Assert.Equal(["commit"], device.Commits);
		Assert.Equal(["set system host-name edge", "set system time-zone UTC"], device.Running);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that the commit comment of the configuration options becomes <c>commit comment "..."</c>.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithCommitComment_SendsQuotedCommitComment()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		await session.SendConfigAsync(["set system host-name edge"], new ConfigOptions { CommitAfter = true, CommitComment = "Nightly change" }, Ct);

		// Assert
		Assert.Contains("commit comment \"Nightly change\"\n", transport.Writes);
		Assert.Equal(["commit comment \"Nightly change\""], device.Commits);
	}

	/// <summary>
	/// Verifies that a rejected line with commit requested leaves configuration mode, which discards the partial candidate
	/// (through <c>exit discard</c>). The rejection is found by the driver's own default error pattern, against the text a
	/// real VyOS prints (<c>Configuration path: [node] is not valid</c>, <c>Set failed</c>).
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenErrorPatternMatchesWithCommit_DiscardsThePartialCandidate()
	{
		// Arrange
		VyosScript device = new();
		device.RejectedConfig.Add("set bogus");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		ConfigOptions options = new() { CommitAfter = true };

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["set system host-name edge", "set bogus", "set never sent"], options, Ct));

		// Assert
		Assert.Equal("set bogus", exception.Command);
		Assert.Equal("Configuration path:", exception.MatchedError?.Trim());
		Assert.Contains("Set failed", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("bogus", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("set never sent\n", transport.Writes);
		Assert.Empty(device.Commits);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that without commit a rejected line leaves the session in configuration mode, and that the
	/// driver's default error pattern finds the rejection.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenErrorPatternMatchesWithoutCommit_StaysInConfigMode()
	{
		// Arrange
		VyosScript device = new();
		device.RejectedConfig.Add("set bogus");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		ConfigOptions options = new();

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["set system host-name edge", "set bogus"], options, Ct));

		// Assert
		Assert.Equal("set bogus", exception.Command);
		Assert.True(device.InConfig);
		Assert.Equal(["set system host-name edge"], device.Candidate);
	}

	/// <summary>
	/// Verifies that the reply of the shell to a command it does not know, printed for an operational command run from the configuration mode, rejects the line.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithAnInvalidOperationalCommand_ThrowsDeviceConfigException()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		transport.On("run show interfaces ehternet\n", "run show interfaces ehternet\r\n\r\n  Invalid command: show interfaces [ehternet]\r\n\r\n[edit]\r\r\nvyos@vyos# ");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["run show interfaces ehternet"], new ConfigOptions(), Ct));

		// Assert
		Assert.Equal("run show interfaces ehternet", exception.Command);
		Assert.Equal("Invalid command:", exception.MatchedError?.Trim());
	}

	/// <summary>
	/// Verifies that committing from operational mode enters configuration mode first and sends a plain <c>commit</c>
	/// after detecting the prompt.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task CommitAsync_FromOperationalMode_EntersConfigModeThenCommits()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Equal(["\n", "configure\n", "\n", "\n", "commit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.EndsWith("vyos@vyos# ", output, StringComparison.Ordinal);
		Assert.Equal(["commit"], device.Commits);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that the comment of <see cref="DeviceSession.CommitAsync"/> is quoted.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task CommitAsync_WithComment_SendsQuotedComment()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		await session.CommitAsync("Nightly change", Ct);

		// Assert
		Assert.Equal(["commit comment \"Nightly change\""], device.Commits);
	}

	/// <summary>
	/// Verifies that both failure texts of a rejected commit raise a configuration exception that carries the device output but
	/// not in its message.
	/// </summary>
	/// <param name="failureText">The failure text that the device prints.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("Commit failed")]
	[InlineData("Failed to generate committed config")]
	public async Task CommitAsync_WhenTheDeviceReportsFailure_ThrowsDeviceConfigException(string failureText)
	{
		// Arrange
		VyosScript device = new() { FailCommits = true, CommitFailureText = failureText };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("commit", exception.Command);
		Assert.Equal(failureText, exception.MatchedError);
		Assert.Contains(failureText, exception.Output, StringComparison.Ordinal);
		Assert.Contains("does not exist!", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain(failureText, exception.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a comment with a forbidden character is rejected before anything is sent: a double quote, a backslash, a
	/// control character, and (defensively, because the VyOS CLI is a shell) <c>$</c>, a backtick, and <c>!</c>.
	/// </summary>
	/// <param name="comment">The comment.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("say \"hi\"")]
	[InlineData("trailing backslash\\")]
	[InlineData("line one\nline two")]
	[InlineData("bad\rcomment")]
	[InlineData("run $(reboot)")]
	[InlineData("run `reboot`")]
	[InlineData("hello!")]
	public async Task CommitAsync_WithInvalidComment_ThrowsArgumentExceptionWithoutWriting(string comment)
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => session.CommitAsync(comment, Ct));

		// Assert
		Assert.Equal("comment", exception.ParamName);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that the commit model is advertised, so the engine and callers can guard against uncommitted candidates.
	/// </summary>
	[Fact]
	public void Driver_CommitModel_RequiresCommitToPersist()
	{
		// Arrange
		DeviceDriver driver = TestRegistries.Build(static drivers => drivers.AddVyosDriver()).Resolve("vyos");

		// Act & Assert
		Assert.True(driver.RequiresCommitToPersist);
		Assert.True(driver.SupportsCommit);
		Assert.False(driver.SupportsEnableMode);
	}

	/// <summary>
	/// Verifies that commit and save requested together commit first and then save, and both are reported.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfterAndSaveAfter_CommitsThenSaves()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["set system host-name edge"], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.True(result.Saved);
		Assert.Equal(["set system host-name edge"], device.Running);
		Assert.Equal(1, device.SaveCount);
		Assert.False(device.InConfig);
		Assert.True(transport.Writes.ToList().IndexOf("commit\n") < transport.Writes.ToList().IndexOf("save\n"));
	}

	/// <summary>
	/// Verifies that only the running configuration can be retrieved.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task GetConfigAsync_WithRunningAndStartup_SupportsOnlyRunning()
	{
		// Arrange
		VyosScript device = new();
		device.ShowOutputs["show configuration"] = ["system {", "    host-name vyos", "}"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		string running = await session.GetConfigAsync(ConfigSource.Running, Ct);
		Task<string> startup = session.GetConfigAsync(ConfigSource.Startup, Ct);

		// Assert
		Assert.Equal("system {\n    host-name vyos\n}", running);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => startup);
	}

	/// <summary>
	/// Verifies that disposing in operational mode checks configuration mode and then logs out with <c>exit</c>.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task DisposeAsync_InOperationalMode_WritesEnterThenExit()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "exit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that disposing in configuration mode with uncommitted changes discards them (<c>exit discard</c>) and logs out.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task DisposeAsync_InConfigModeWithUncommittedChanges_DiscardsThemAndLogsOut()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		await session.SendConfigAsync(["set system host-name edge"], null, Ct);
		int writesBeforeDispose = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "\n", "exit\n", "exit discard\n", "\n", "exit\n"], transport.Writes.Skip(writesBeforeDispose));
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
		Assert.True(device.LoggedOut);
	}

	/// <summary>
	/// Verifies that opening and closing a session waits for no quiet period: a two-second quiet read would make a VyOS session spend most of its time waiting although the device answers in
	/// a fraction of a second, so the open takes exactly 900 ms and the close exactly 200 ms of fake time. Fails on the quiet-period reads.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAndDisposeAsync_Vyos_WaitForNoQuietPeriod()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		TimeSpan start = _time.Elapsed;

		// Act
		DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		TimeSpan opened = _time.Elapsed - start;
		await session.DisposeAsync();
		TimeSpan closed = _time.Elapsed - start - opened;

		// Assert
		Assert.Equal(TimeSpan.FromMilliseconds(900), opened);
		Assert.Equal(TimeSpan.FromMilliseconds(200), closed);
	}

	/// <summary>
	/// Verifies that a configuration push with commit (enter, lines, commit, leave, close) waits for no quiet period either: with the old reads it took more than ten seconds of fake time
	/// (five or six two-second waits), now it takes no fake time at all once the session is open.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfter_WaitsForNoQuietPeriod()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		TimeSpan start = _time.Elapsed;

		// Act
		await session.SendConfigAsync(["set system host-name edge"], new ConfigOptions { CommitAfter = true }, Ct);
		await session.DisposeAsync();
		TimeSpan elapsed = _time.Elapsed - start;

		// Assert
		Assert.Equal(["set system host-name edge"], device.Running);
		Assert.Equal(TimeSpan.Zero, elapsed);
	}

	/// <summary>
	/// Verifies that the refusal to exit is found when the stale configuration prompt VyOS prints first and the refusal text arrive in separate chunks: the first prompt does not end the read, so the
	/// driver still sends <c>exit discard</c> and ends in operational mode; the exit takes exactly 900 ms of fake time (the 300 ms of the gap and the waits of the descriptor-driven exit of the
	/// core). Fails on a read that stops at the first prompt.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheRefusalFollowsTheStalePromptByAGap_SendsExitDiscard()
	{
		// Arrange
		VyosScript device = new() { RefusalGap = TimeSpan.FromMilliseconds(300) };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		await session.SendConfigAsync(["set system host-name edge"], null, Ct);
		TimeSpan start = _time.Elapsed;

		// Act
		string output = await session.ExitConfigModeAsync(Ct);
		TimeSpan elapsed = _time.Elapsed - start;

		// Assert
		Assert.Contains("Cannot exit: configuration modified", output, StringComparison.Ordinal);
		Assert.Contains("exit discard\n", transport.Writes);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
		Assert.Equal(TimeSpan.FromMilliseconds(900), elapsed);
	}

	/// <summary>
	/// Verifies that the parser platform of every VyOS device type is the device type without the transport suffix (the
	/// template index matches <c>.*vyos.*</c>).
	/// </summary>
	/// <param name="deviceType">The device type that is opened.</param>
	/// <param name="expected">The template platform that is expected.</param>
	[Theory]
	[InlineData("vyos", "vyos")]
	[InlineData("vyatta_vyos", "vyatta_vyos")]
	[InlineData("brocade_vyos", "brocade_vyos")]
	public void GetTemplatePlatform_WithVyosDeviceType_ReturnsTheDeviceTypeWithoutTransportSuffix(string deviceType, string expected)
	{
		// Arrange
		DeviceDriver driver = TestRegistries.Build(static drivers => drivers.AddVyosDriver()).Resolve(deviceType);

		// Act
		string platform = driver.GetTemplatePlatform(deviceType);

		// Assert
		Assert.Equal(expected, platform);
	}

	#endregion
}

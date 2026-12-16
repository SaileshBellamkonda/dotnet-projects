// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

public sealed partial class VyosSessionTests
{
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
}

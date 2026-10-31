// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <summary>
/// Scripted-transcript tests of the Junos driver played through a session, and of its commit model: the exact writes of the session preparation over SSH and Telnet, entering and leaving the configuration mode, sending a configuration set, the commit
/// in each form, cleaning the output, the shell helpers and the cleanup that logs out.
/// </summary>
/// <remarks>
/// The expected write sequences are the commands of the Junos CLI. The tests that read the base prompt or the mode of the session through the internals of NetTiller.Core stay in the test project of the core, which can see them.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JunosSessionTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies that a session over Telnet ends every Enter and every setup command with a line feed, the Enter key of the platform, and writes the same three setup commands as the SSH form; the Telnet transport turns each line feed into a carriage return and a line feed on the wire.
	/// </summary>
	[Fact]
	public async Task OpenAsync_JuniperJunosTelnet_WritesTheSetupSequenceWithTheEnterOfThePlatform()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		string[] setup = ["set cli complete-on-space off\n", "set cli screen-length 0\n", "set cli screen-width 511\n"];
		Assert.Equal(setup, transport.Writes.Where(static write => write.StartsWith("set cli", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
		Assert.All(transport.Writes.Where(static write => !write.StartsWith("set cli", StringComparison.Ordinal)), static write => Assert.Equal("\n", write));
		Assert.DoesNotContain(transport.Writes, static write => write.Contains('\r', StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies the rule that only <c>root@</c> and a bare <c>%</c> shell prompts trigger <c>cli</c>: a named
	/// non-root shell prompt stays in the shell, where the CLI commands are not understood and preparation times out.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenLoginLandsInANonRootShell_DoesNotSendCliAndTimesOut()
	{
		// Arrange
		JunosScript device = new(startInShell: true, shellPrompt: "netops@junos1:~ % ");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Assert
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.DoesNotContain("cli\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that a login that lands in a shell whose prompt is the bare <c>%</c> or starts with the lower-case <c>root@</c> and ends in a shell terminator is sent <c>cli</c> once, before the setup commands, and that the device is in the CLI
	/// when the session is open.
	/// </summary>
	/// <param name="shellPrompt">The prompt of the shell that the login lands in.</param>
	[Theory]
	[InlineData("% ")]
	[InlineData("\t% ")]
	[InlineData("root@junos1:RE:0% ")]
	[InlineData("root@junos1 % ")]
	[InlineData("root@junos1:~ # ")]
	[InlineData("root@junos1:~$ ")]
	[InlineData("root@junos1# ")]
	public async Task OpenAsync_WhenTheShellPromptIsRootOrBare_SendsCliOnceBeforeTheSetupCommands(string shellPrompt)
	{
		// Arrange
		JunosScript device = new(startInShell: true, shellPrompt: shellPrompt);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Assert
		string[] writes = [.. transport.Writes];
		Assert.Equal(1, writes.Count(static write => write == "cli\n"));
		Assert.True(Array.IndexOf(writes, "cli\n") < Array.IndexOf(writes, "set cli screen-width 511\n"));
		Assert.False(device.InShell);
	}

	/// <summary>
	/// Verifies that an answer longer than the output limit of the session fails the read it belongs to with the limit, at each of the four reads that the platform judges: the first prompt of a login, the prompt line that the CLI step
	/// reads once more, the reply to <c>start shell sh</c> and the reply to <c>exit</c> of a shell. A flow never draws a conclusion from truncated text, so none of them takes the part that was read for the whole answer.
	/// </summary>
	/// <param name="site">The read that gets the long answer.</param>
	[Theory]
	[InlineData("FirstPrompt")]
	[InlineData("ReplyToStartShell")]
	[InlineData("ReplyToExitOfTheShell")]
	public async Task Reads_WhenTheAnswerExceedsTheOutputLimit_FailWithTheLimit(string site)
	{
		// Arrange
		const int LIMIT = 300;
		string longText = new('x', 2000);
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "juniper_junos",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = _time,
			MaxBufferedOutputLength = LIMIT,
		};

		// Act
		DeviceOutputLimitExceededException exception;
		if (site == "FirstPrompt")
		{
			_ = transport.Emit(longText + "\r\nnetops@junos1> ");
			exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => TestSessions.OpenAsync(transport, options));
		}
		else
		{
			await using DeviceSession session = await TestSessions.OpenAsync(transport, options);
			if (site == "ReplyToStartShell")
			{
				_ = transport.On("start shell sh\n", longText + "\r\n$ ");
				exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => JuniperJunosDriver.OpenShellAsync(session, Ct));
			}
			else
			{
				_ = transport.On("exit\n", longText + "\r\nnetops@junos1> ");
				exception = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => JuniperJunosDriver.CloseShellAsync(session, Ct));
			}
		}

		// Assert
		Assert.Equal(LIMIT, exception.Limit);
	}

	/// <summary>
	/// Verifies that the reply to <c>cli</c> is waited for as long as the preparation allows: a login shell echoes the command at once and shows the CLI prompt after 15 seconds on the clock of the test, between the 10 seconds of a read
	/// and the 20 seconds of the preparation, and the session opens in the CLI.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheReplyToCliComesAfterMoreThanTheReadTimeout_WaitsAsLongAsThePreparationAllows()
	{
		// Arrange
		TimeSpan late = TimeSpan.FromSeconds(15);
		JunosScript device = new(startInShell: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?>? answerOfTheDevice = transport.Responder;
		transport.Responder = write => write == "cli\n" ? LateAnswer(answerOfTheDevice!(write)!, late) : answerOfTheDevice?.Invoke(write);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Assert
		Assert.True(_time.Elapsed >= late);
		Assert.False(device.InShell);
		Assert.Equal(1, transport.Writes.Count(static write => write == "cli\n"));
	}

	/// <summary>
	/// Verifies that the reply to <c>start shell sh</c> is read up to a prompt that ends in any of the three terminators of a shell, <c>$</c>, <c>%</c> and <c>#</c>, as a shell of Junos can end in each of them.
	/// </summary>
	/// <param name="prompt">The prompt of the shell that follows the command.</param>
	[Theory]
	[InlineData("$ ")]
	[InlineData("% ")]
	[InlineData("# ")]
	public async Task OpenShellAsync_WhenThePromptOfTheShellEndsInAShellTerminator_ReadsUpToIt(string prompt)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		_ = transport.On("start shell sh\n", "start shell sh\r\nwelcome\r\n" + prompt);

		// Act
		string text = await JuniperJunosDriver.OpenShellAsync(session, Ct);

		// Assert
		Assert.EndsWith(prompt, text, StringComparison.Ordinal);
		Assert.Contains("welcome", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that command output comes back without the trailing prompt.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ShowCommand_ReturnsOutputWithoutPrompt()
	{
		// Arrange
		JunosScript device = new();
		device.ShowOutputs["show version"] = ["Hostname: junos1", "Junos: 21.4R3-S2.3"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal(["\n", "show version\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("Hostname: junos1\nJunos: 21.4R3-S2.3", result.Output);
		Assert.Equal("netops@junos1>", result.Prompt);
	}

	#endregion

	#region Configuration mode

	/// <summary>
	/// Verifies that entering configuration mode while another user edits the configuration still succeeds.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WhenAnotherUserIsEditing_EntersConfigMode()
	{
		// Arrange
		JunosScript device = new() { OtherUserEditing = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		string output = await session.EnterConfigModeAsync(null, Ct);

		// Assert
		Assert.Contains("Users currently editing the configuration", output, StringComparison.Ordinal);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that leaving configuration mode with uncommitted changes answers <c>yes</c> to the device's question,
	/// which leaves the candidate pending and inactive.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WithUncommittedChanges_AnswersYesAndLeavesTheCandidatePending()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		await session.SendConfigAsync(["set interfaces ge-0/0/0 description uplink"], new ConfigOptions { ExitConfigMode = false }, Ct);
		int writesBeforeExit = transport.Writes.Count;

		// Act
		string output = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Equal(["\n", "exit configuration-mode\n", "yes\n", "\n"], transport.Writes.Skip(writesBeforeExit));
		Assert.Contains("Exit with uncommitted changes", output, StringComparison.Ordinal);
		Assert.Contains("Exiting configuration mode", output, StringComparison.Ordinal);
		Assert.Equal(["set interfaces ge-0/0/0 description uplink"], device.Pending);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that leaving configuration mode without changes sends no confirmation.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WithoutChanges_DoesNotAnswerAQuestion()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);

		// Act
		await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.DoesNotContain("yes\n", transport.Writes);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that entering configuration mode with a command the device does not understand fails with a read
	/// timeout, because the read waits for the entering message.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WhenTheDeviceStaysInTheCli_ThrowsDeviceReadTimeoutException()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		Task<string> enter = session.EnterConfigModeAsync("configure bogus", Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => enter);
		Assert.False(device.InConfig);
	}

	#endregion

	#region Sending configuration lines

	/// <summary>
	/// Verifies the exact writes of a configuration set without commit: enter, lines, then leave configuration mode
	/// (answering the uncommitted-changes question).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithoutCommit_LeavesTheCandidatePending()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["set interfaces ge-0/0/0 description uplink", "set system ntp server 10.0.0.1"], null, Ct);

		// Assert
		Assert.Equal(
			["\n", "configure\n", "\n", "set interfaces ge-0/0/0 description uplink\n", "set system ntp server 10.0.0.1\n", "\n", "exit configuration-mode\n", "yes\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.False(result.Committed);
		Assert.Empty(device.Running);
		Assert.Equal(["set interfaces ge-0/0/0 description uplink", "set system ntp server 10.0.0.1"], device.Pending);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies the exact writes of a configuration set with commit: enter, lines, commit, then leave configuration mode
	/// without a confirmation question.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfter_CommitsThenLeavesConfigMode()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["set interfaces ge-0/0/0 description uplink", "set system ntp server 10.0.0.1"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.Equal(
			["\n", "configure\n", "\n", "\n", "show | compare\n", "set interfaces ge-0/0/0 description uplink\n", "set system ntp server 10.0.0.1\n", "\n", "commit\n", "\n", "exit configuration-mode\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.True(result.Committed);
		Assert.Equal(["commit"], device.Commits);
		Assert.Equal(["set interfaces ge-0/0/0 description uplink", "set system ntp server 10.0.0.1"], device.Running);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Pending);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that the commit comment of the configuration options becomes <c>commit comment "..."</c>.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommitComment_SendsQuotedCommitComment()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		await session.SendConfigAsync(["set system ntp server 10.0.0.1"], new ConfigOptions { CommitAfter = true, CommitComment = "Nightly change" }, Ct);

		// Assert
		Assert.Contains("commit comment \"Nightly change\"\n", transport.Writes);
		Assert.Equal(["commit comment \"Nightly change\""], device.Commits);
	}

	/// <summary>
	/// Verifies that a rejected line stops the send, leaves configuration mode, and reports the line without echoing it
	/// in the message.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenErrorPatternMatches_ThrowsAndLeavesConfigMode()
	{
		// Arrange
		JunosScript device = new();
		device.RejectedConfig.Add("set bogus statement");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		ConfigOptions options = new() { ErrorPattern = "syntax error" };

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["set system ntp server 10.0.0.1", "set bogus statement", "set never sent"], options, Ct));

		// Assert
		Assert.Equal("set bogus statement", exception.Command);
		Assert.Equal("syntax error", exception.MatchedError);
		Assert.DoesNotContain("bogus", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("set never sent\n", transport.Writes);
		Assert.False(device.InConfig);
		Assert.Empty(device.Running);
		Assert.Equal(["set system ntp server 10.0.0.1"], device.Pending);
	}

	/// <summary>
	/// Verifies that a send that asks to save is refused before anything is written, whether or not it also commits: the platform has no save command, because the commit is what persists, so the save could only fail after the lines.
	/// </summary>
	/// <param name="commit">Whether the send also commits.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendConfigAsync_WithSaveAfter_WritesNothing(bool commit)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["set system host-name edge01"], new ConfigOptions { SaveAfter = true, CommitAfter = commit }, Ct));

		// Assert
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.EndsWith("Remove SaveAfter and commit the change (CommitAfter).", refusal.Message, StringComparison.Ordinal);
		Assert.True(session.IsShellStateKnown);
	}

	#endregion

	#region Commit

	/// <summary>
	/// Verifies that committing from the CLI enters configuration mode first and sends a plain <c>commit</c>.
	/// </summary>
	[Fact]
	public async Task CommitAsync_FromCli_EntersConfigModeThenCommits()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Equal(["\n", "configure\n", "\n", "commit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("commit complete", output, StringComparison.Ordinal);
		Assert.EndsWith("netops@junos1# ", output, StringComparison.Ordinal);
		Assert.Equal(["commit"], device.Commits);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that the comment of <see cref="DeviceSession.CommitAsync"/> is quoted.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithComment_SendsQuotedComment()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		await session.CommitAsync("Nightly change", Ct);

		// Assert
		Assert.Equal(["commit comment \"Nightly change\""], device.Commits);
	}

	/// <summary>
	/// Verifies the commit line for every combination of options: the delay follows the confirmed word, then the comment, then the and-quit word.
	/// </summary>
	[Theory]
	[InlineData(false, false, null, null, false, "commit")]
	[InlineData(false, false, null, "c1", false, "commit comment \"c1\"")]
	[InlineData(false, true, null, null, false, "commit confirmed")]
	[InlineData(false, true, 5, null, false, "commit confirmed 5")]
	[InlineData(false, true, 5, "c1", false, "commit confirmed 5 comment \"c1\"")]
	[InlineData(true, false, null, null, false, "commit check")]
	[InlineData(false, false, null, null, true, "commit and-quit")]
	[InlineData(false, false, null, "c1", true, "commit comment \"c1\" and-quit")]
	public async Task CommitAsync_WithOptions_BuildsTheCommitLine(bool check, bool confirm, int? confirmDelay, string? comment, bool andQuit, string expected)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();
		JuniperJunosCommitOptions options = new() { Check = check, Confirm = confirm, ConfirmDelay = confirmDelay, Comment = comment, AndQuit = andQuit };

		// Act
		string output = await driver.CommitAsync(session, options, Ct);

		// Assert
		Assert.Contains(expected + "\n", transport.Writes);
		Assert.Equal(!andQuit, device.InConfig);
		Assert.Equal(!check, device.Commits.Contains(expected));
		Assert.Contains(check ? "configuration check succeeds" : "commit complete", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a confirmed commit is recognized by its own success marker, and that the <c>#</c> of the rollback
	/// message line is not mistaken for the configuration prompt.
	/// </summary>
	[Fact]
	public async Task CommitAsync_Confirmed_ReadsToThePromptPastTheRollbackMessage()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();

		// Act
		string output = await driver.CommitAsync(session, new JuniperJunosCommitOptions { Confirm = true, ConfirmDelay = 3 }, Ct);

		// Assert
		Assert.Contains("commit confirmed will be automatically rolled back in 3 minutes", output, StringComparison.Ordinal);
		Assert.EndsWith("netops@junos1# ", output, StringComparison.Ordinal);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that a commit that changes the host name still ends at the new prompt (the read ends at a trailing
	/// <c>#</c> as well as at the old base prompt).
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheHostNameChanges_EndsAtTheNewPrompt()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		await session.SendConfigAsync(["set system host-name renamed"], new ConfigOptions { ExitConfigMode = false }, Ct);
		TimeSpan before = _time.Elapsed;

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.EndsWith("netops@renamed# ", output, StringComparison.Ordinal);
		Assert.Equal("renamed", device.Hostname);
		Assert.True(_time.Elapsed - before < TimeSpan.FromSeconds(5));
	}

	/// <summary>
	/// Verifies that a <c>#</c>, a <c>&gt;</c>, and the base prompt inside the comment do not end the read at the echo.
	/// </summary>
	[Theory]
	[InlineData("CHG #123")]
	[InlineData("moved a > b")]
	[InlineData("upgrade netops@junos1")]
	public async Task CommitAsync_WithPromptLikeTextInComment_ReadsThroughToThePrompt(string comment)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		string output = await session.CommitAsync(comment, Ct);

		// Assert
		Assert.Equal([$"commit comment \"{comment}\""], device.Commits);
		Assert.EndsWith("netops@junos1# ", output, StringComparison.Ordinal);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that a failed commit raises a configuration exception that carries the device output but not in its message.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDeviceReportsFailure_ThrowsDeviceConfigException()
	{
		// Arrange
		JunosScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("commit", exception.Command);
		Assert.Contains("configuration check-out failed", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("check-out", exception.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that unsupported argument combinations, comments with a forbidden character, and control characters are
	/// rejected before anything is sent.
	/// </summary>
	[Theory]
	[InlineData(true, true, null, null)]
	[InlineData(true, false, null, "comment")]
	[InlineData(true, false, 5, null)]
	[InlineData(false, false, 5, null)]
	[InlineData(false, true, 0, null)]
	[InlineData(false, true, -3, null)]
	[InlineData(false, false, null, "say \"hi\"")]
	[InlineData(false, false, null, "trailing backslash\\")]
	[InlineData(false, false, null, "line one\nline two")]
	[InlineData(false, false, null, "bad\rcomment")]
	public async Task CommitAsync_WithInvalidOptions_ThrowsArgumentExceptionWithoutWriting(bool check, bool confirm, int? confirmDelay, string? comment)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		JuniperJunosDriver driver = new();
		JuniperJunosCommitOptions options = new() { Check = check, Confirm = confirm, ConfirmDelay = confirmDelay, Comment = comment };
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => driver.CommitAsync(session, options, Ct));

		// Assert
		Assert.Equal("options", exception.ParamName);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a comment with a line break cannot inject a second command through the standard commit API.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithLineBreakInComment_ThrowsArgumentException()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		Task<string> commit = session.CommitAsync("ok\nrollback 1", Ct);

		// Assert
		await Assert.ThrowsAsync<ArgumentException>(() => commit);
		Assert.DoesNotContain(transport.Writes, write => write.Contains("rollback", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the commit model is advertised, so the engine and callers can guard against uncommitted candidates.
	/// </summary>
	[Fact]
	public void Driver_CommitModel_RequiresCommitToPersist()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("juniper_junos");

		// Act & Assert
		Assert.True(driver.RequiresCommitToPersist);
		Assert.True(driver.SupportsCommit);
		Assert.False(driver.SupportsEnableMode);
	}

	#endregion

	#region Save and retrieval

	/// <summary>
	/// Verifies that only the running configuration can be retrieved.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithRunningAndStartup_SupportsOnlyRunning()
	{
		// Arrange
		JunosScript device = new();
		device.ShowOutputs["show configuration"] = ["version 21.4R3-S2.3;", "system {", "    host-name junos1;", "}"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		string running = await session.GetConfigAsync(ConfigSource.Running, Ct);
		Task<string> startup = session.GetConfigAsync(ConfigSource.Startup, Ct);

		// Assert
		Assert.Equal("version 21.4R3-S2.3;\nsystem {\n    host-name junos1;\n}", running);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => startup);
	}

	#endregion

	#region Prompt stripping

	/// <summary>
	/// Verifies that the trailing prompt and then the configuration or chassis context line above it are removed.
	/// </summary>
	[Theory]
	[InlineData("a\nb\n[edit interfaces]\nnetops@junos1#", "a\nb")]
	[InlineData("a\nb\n[edit]\nnetops@junos1#", "a\nb")]
	[InlineData("a\n{master:0}\nnetops@junos1>", "a")]
	[InlineData("a\n{MASTER:0}\nnetops@junos1>", "a")]
	[InlineData("a\n{backup:1}\nnetops@junos1>", "a")]
	[InlineData("a\n{primary:node0}\nnetops@junos1>", "a")]
	[InlineData("a\n{secondary:node1}\nnetops@junos1>", "a")]
	[InlineData("a\n{linecard}\nnetops@junos1>", "a")]
	[InlineData("a\nb\nnetops@junos1>", "a\nb")]
	[InlineData("[edit]\na\nnetops@junos1>", "[edit]\na")]
	[InlineData("a\nb", "a\nb")]
	[InlineData("a\n[EDIT]\nnetops@junos1#", "a")]
	[InlineData("a\n[Edit x]\nnetops@junos1#", "a")]
	[InlineData("a\n[edit ]\nnetops@junos1#", "a")]
	[InlineData("a\n  [edit]  \nnetops@junos1#", "a")]
	[InlineData("a\n[edit]\r\nnetops@junos1#", "a")]
	[InlineData("a\n{other:0}\nnetops@junos1>", "a")]
	[InlineData("a\n{master:0}   \nnetops@junos1>", "a")]
	[InlineData("a\n{master:member0-re0}\nnetops@junos1>", "a")]
	[InlineData("a\n{master}\nnetops@junos1>", "a")]
	[InlineData("a\n{}\nnetops@junos1>", "a")]
	[InlineData("a\n{ foo }\nnetops@junos1>", "a")]
	[InlineData("a\n{\"a\":1}\nnetops@junos1>", "a")]
	[InlineData("a\n{master:0}{backup:1}\nnetops@junos1>", "a\n{master:0}{backup:1}")]
	[InlineData("a\n{master:0}[edit]\nnetops@junos1#", "a\n{master:0}[edit]")]
	[InlineData("a\n{master:0}x\nnetops@junos1>", "a\n{master:0}x")]
	[InlineData("a\n[edit]x\nnetops@junos1#", "a\n[edit]x")]
	[InlineData("a\n[edit\nnetops@junos1#", "a\n[edit")]
	[InlineData("a\n{master:0}\n[edit]\nnetops@junos1#", "a\n{master:0}")]
	[InlineData("[edit]", "")]
	public async Task StripPrompt_WithContextLines_RemovesThePromptAndTheContextLine(string text, string expected)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		string stripped = session.StripPrompt(text);

		// Assert
		Assert.Equal(expected, stripped);
	}

	/// <summary>
	/// Verifies that a lone context line is removed completely.
	/// </summary>
	[Fact]
	public async Task StripPrompt_WithOnlyAContextLine_ReturnsEmpty()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		string stripped = session.StripPrompt("{master:0}");

		// Assert
		Assert.Equal(string.Empty, stripped);
	}

	#endregion

	#region Shell helpers

	/// <summary>
	/// Verifies that entering the shell sends <c>start shell sh</c> and returning sends <c>exit</c>, each read to its
	/// prompt pattern.
	/// </summary>
	[Fact]
	public async Task OpenShellAsync_ThenCloseShellAsync_RoundTripsThroughTheShell()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await JuniperJunosDriver.OpenShellAsync(session, Ct);
		bool inShell = device.InShell;
		await JuniperJunosDriver.CloseShellAsync(session, Ct);

		// Assert
		Assert.True(inShell);
		Assert.False(device.InShell);
		Assert.Equal(["start shell sh\n", "exit\n"], transport.Writes.Skip(writesAfterOpen));
	}

	#endregion

	#region Cleanup

	/// <summary>
	/// Verifies that disposing right after the open, whose last prompt still shows the operational mode of the CLI, logs out with <c>exit</c> at once: the mode is known, so no Enter
	/// asks for it first.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InCli_WritesExitAtOnce()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["exit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that disposing in configuration mode with uncommitted changes leaves configuration mode (answering yes)
	/// and logs out.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InConfigModeWithUncommittedChanges_LeavesConfigModeAndLogsOut()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		await session.SendConfigAsync(["set system ntp server 10.0.0.1"], new ConfigOptions { ExitConfigMode = false }, Ct);
		int writesBeforeDispose = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "\n", "exit configuration-mode\n", "yes\n", "\n", "exit\n"], transport.Writes.Skip(writesBeforeDispose));
		Assert.Empty(device.Running);
		Assert.True(device.LoggedOut);
	}

	#endregion

	#region Template platform

	/// <summary>
	/// Verifies that the parser platform of every Junos device type is <c>juniper_junos</c> (the <c>juniper</c> alias
	/// included).
	/// </summary>
	[Theory]
	[InlineData("juniper")]
	[InlineData("juniper_junos")]
	public void GetTemplatePlatform_WithJunosDeviceType_ReturnsJuniperJunos(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		string platform = driver.GetTemplatePlatform(deviceType);

		// Assert
		Assert.Equal("juniper_junos", platform);
	}

	#endregion

	// The answer of the device with its first line (the echo of the command) at once and the rest after the delay.
	private static ScriptChunk[] LateAnswer(IReadOnlyList<ScriptChunk> answer, TimeSpan delay)
	{
		string text = string.Concat(answer.Select(static chunk => chunk.Text));
		int echoEnd = text.IndexOf("\r\n", StringComparison.Ordinal) + 2;
		return [new ScriptChunk(text[..echoEnd]), new ScriptChunk(text[echoEnd..], delay)];
	}
}

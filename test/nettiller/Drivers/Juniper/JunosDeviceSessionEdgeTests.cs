// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <summary>
/// Tests of the edges of the Junos session: the login prompts that are not a login shell, the setup command the device does not answer, the question that leaves configuration mode, the shell helpers, the context line above a prompt, and the default error
/// pattern.
/// </summary>
/// <remarks>
/// The edges that read the base prompt of the session through the internals of NetTiller.Core are tested in the test project of the core, which can see them.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JunosDeviceSessionEdgeTests
{
	private const string CLI_PROMPT = "netops@junos1> ";

	private const string EXIT_QUESTION = "Exit with uncommitted changes? [yes,no] (yes) ";

	private static readonly TimeSpan _matchTimeout = TimeSpan.FromSeconds(1);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Login shell

	/// <summary>
	/// Verifies that a shell prompt of another form is not left with <c>cli</c>: the open then fails on the read timeout after the two waits of the setup.
	/// </summary>
	/// <param name="shellPrompt">The shell prompt.</param>
	[Theory]
	[InlineData("ROOT@junos1% ")]
	[InlineData("netops@junos1:~ $ ")]
	[InlineData("netops@junos1:~ % ")]
	[InlineData("junos1% ")]
	[InlineData("bash-4.4# ")]
	[InlineData("sh-5.1# ")]
	[InlineData("# ")]
	[InlineData("$ ")]
	[InlineData("50% done")]
	public async Task OpenAsync_WhenTheShellPromptIsAnyOtherForm_DoesNotSendCliAndThrowsDeviceReadTimeoutException(string shellPrompt)
	{
		// Arrange
		JunosScript device = new(startInShell: true, shellPrompt: shellPrompt);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Assert
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.Equal(NetTillerFailureKind.ReadTimeout, exception.FailureKind);
		Assert.True(exception.IsRetriable);
		Assert.DoesNotContain("cli\n", transport.Writes);
		Assert.True(device.InShell);
	}

	#endregion

	#region Setup commands

	/// <summary>
	/// Verifies that a setup command that the device does not answer fails the open on the read timeout after about twenty seconds.
	/// </summary>
	/// <param name="command">The setup command.</param>
	[Theory]
	[InlineData("set cli screen-length 0")]
	[InlineData("set cli complete-on-space off")]
	[InlineData("set cli screen-width 511")]
	public async Task OpenAsync_WhenASetupCommandGetsNoAnswer_ThrowsDeviceReadTimeoutException(string command)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On(command + "\n", string.Empty);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Assert
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => open);
		Assert.True(exception.IsRetriable);
		Assert.InRange(_time.Elapsed, TimeSpan.FromSeconds(19), TimeSpan.FromSeconds(23));
	}

	#endregion

	#region Leaving configuration mode

	/// <summary>
	/// Verifies that the question that asks about uncommitted changes is answered with <c>yes</c> when its words are found, whether or not the answer choices follow.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheQuestionHasNoAnswerChoices_AnswersYes()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		await session.SendConfigAsync(["set interfaces ge-0/0/0 description uplink"], new ConfigOptions { ExitConfigMode = false }, Ct);
		ReplaceInReplies(transport, EXIT_QUESTION, "Exit with uncommitted changes?");
		int writesBeforeExit = transport.Writes.Count;

		// Act
		await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Contains("yes\n", transport.Writes.Skip(writesBeforeExit));
		Assert.False(device.InConfig);
		Assert.Equal(["set interfaces ge-0/0/0 description uplink"], device.Pending);
	}

	/// <summary>
	/// Verifies that a question in other words, or with other letter case, is not answered: the exit fails on the read timeout of ten seconds.
	/// </summary>
	/// <param name="question">The question the device asks.</param>
	[Theory]
	[InlineData("exit with uncommitted changes? [yes,no] (yes) ")]
	[InlineData("EXIT WITH UNCOMMITTED CHANGES? [yes,no] (yes) ")]
	[InlineData("Discard the candidate configuration? [yes,no] (yes) ")]
	public async Task ExitConfigModeAsync_WhenTheQuestionIsInOtherWords_ThrowsDeviceReadTimeoutException(string question)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		await session.SendConfigAsync(["set interfaces ge-0/0/0 description uplink"], new ConfigOptions { ExitConfigMode = false }, Ct);
		ReplaceInReplies(transport, EXIT_QUESTION, question);
		int writesBeforeExit = transport.Writes.Count;
		TimeSpan before = _time.Elapsed;

		// Act
		Task<string> exit = session.ExitConfigModeAsync(Ct);

		// Assert
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => exit);
		Assert.True(exception.IsRetriable);
		Assert.DoesNotContain("yes\n", transport.Writes.Skip(writesBeforeExit));
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(9), TimeSpan.FromSeconds(12));
	}

	/// <summary>
	/// Verifies that a <c>configure</c> that the device does not accept (the configuration database is locked) fails on the read timeout of ten seconds and leaves the
	/// session in the CLI.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WhenTheDatabaseIsLocked_ThrowsDeviceReadTimeoutException()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		transport.On("configure\n", "configure\r\nerror: configuration database locked by another user\r\n" + CLI_PROMPT);
		TimeSpan before = _time.Elapsed;

		// Act
		Task<string> enter = session.EnterConfigModeAsync(null, Ct);

		// Assert
		DeviceReadTimeoutException exception = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => enter);
		Assert.Equal(NetTillerFailureKind.ReadTimeout, exception.FailureKind);
		Assert.True(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(9), TimeSpan.FromSeconds(12));
		Assert.False(device.InConfig);
	}

	#endregion

	#region Shell helpers

	/// <summary>
	/// Verifies that entering the shell is not guarded: a second call writes the command again.
	/// </summary>
	[Fact]
	public async Task OpenShellAsync_CalledTwice_WritesTheCommandTwice()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await JuniperJunosDriver.OpenShellAsync(session, Ct);
		await JuniperJunosDriver.OpenShellAsync(session, Ct);

		// Assert
		Assert.Equal(["start shell sh\n", "start shell sh\n"], transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that returning to the CLI while in the CLI logs the session out, so the wait for the CLI prompt fails as a read failure that is not retriable: the command was written.
	/// </summary>
	[Fact]
	public async Task CloseShellAsync_WhenAlreadyInTheCli_ThrowsDeviceReadException()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		Task<string> helper = JuniperJunosDriver.CloseShellAsync(session, Ct);

		// Assert
		DeviceReadException exception = await Assert.ThrowsAsync<DeviceReadException>(() => helper);
		Assert.Equal(NetTillerFailureKind.ReadFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
		Assert.Equal(["exit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.LoggedOut);
	}

	#endregion

	#region Context lines

	/// <summary>
	/// Verifies that a context line that is separated from the prompt by a blank line is not taken off with the prompt: only the prompt line goes, and the context line and the blank line after it stay in the text.
	/// </summary>
	[Fact]
	public async Task StripPrompt_WhenABlankLineSeparatesTheContextLineFromThePrompt_TakesOnlyThePromptOff()
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Act
		string stripped = session.StripPrompt("a\n{master:0}\n\nnetops@junos1>");

		// Assert
		Assert.Equal("a\n{master:0}\n", stripped);
	}

	#endregion

	#region Error pattern

	/// <summary>
	/// Verifies the lines the default error pattern of the Junos driver matches: the syntax and unknown-command texts and the lines that start with <c>error:</c>, at the start of a line after
	/// optional blanks, in lower case.
	/// </summary>
	/// <param name="text">The reply.</param>
	/// <param name="expected">Whether the pattern matches it.</param>
	[Theory]
	[InlineData("syntax error\r\n", true)]
	[InlineData("syntax error, expecting <command>.\r\n", true)]
	[InlineData("unknown command.\r\n", true)]
	[InlineData("error: configuration check-out failed\r\n", true)]
	[InlineData("  syntax error.\r\n", true)]
	[InlineData("set a b\r\nsyntax error.\r\n", true)]
	[InlineData("missing argument.\r\n", false)]
	[InlineData("warning: statement not found\r\n", false)]
	[InlineData("Syntax error.\r\n", false)]
	[InlineData("a syntax error in the middle of a line\r\n", false)]
	public void DefaultErrorPattern_WithAReply_MatchesOnlyTheJunosRejections(string text, bool expected)
	{
		// Arrange
		JuniperJunosDriver driver = new();
		Regex pattern = new(driver.DefaultErrorPattern, RegexOptions.Multiline, _matchTimeout);

		// Act
		bool matched = pattern.IsMatch(text);

		// Assert
		Assert.Equal(expected, matched);
	}

	#endregion

	#region Helpers

	/// <summary>Makes the device print different text in place of a text it would print.</summary>
	/// <param name="transport">The transport of the scripted device.</param>
	/// <param name="original">The text to replace.</param>
	/// <param name="replacement">The text to print instead.</param>
	private static void ReplaceInReplies(ScriptedDeviceTransport transport, string original, string replacement)
	{
		Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
		transport.Responder = data => scripted(data)?.Select(chunk => chunk with { Text = chunk.Text.Replace(original, replacement, StringComparison.Ordinal) }).ToList();
	}

	#endregion
}

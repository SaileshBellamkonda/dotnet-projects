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
public sealed partial class JunosSessionTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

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

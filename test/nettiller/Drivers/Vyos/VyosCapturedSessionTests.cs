// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

/// <summary>
/// Tests of the <c>vyos</c> driver against the byte streams a real VyOS 2026.03 printed (see <see cref="VyosTranscripts"/>) that read nothing of the internals of the core: the long login banner, the operational prompt <c>admin@n1:~$ </c> (the host name is the node name), the
/// configuration prompt <c>[edit]\r\r\nadmin@n1# </c>, the reply to a rejected <c>set</c>, a commit that fails or warns with its prompt arriving late, the refusal to exit with uncommitted changes, the silent save and the real brace-format configuration.
/// </summary>
/// <remarks>
/// The device here is a table of captured replies, not a simulator: <c>VyosScript</c> keeps the simplified framing of the older tests, and this class keeps the real one. The tests of the real device that read the base prompt of the session, the driver of the session, the
/// mode check or the save entry point of the session are in the test project of the core; the public entry points that use them are exercised here.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VyosCapturedSessionTests
{
	private const string ACCEPTED_AT_SET_LINE = "set interfaces ethernet eth9 description x";

	private const string COMMIT_WITH_COMMENT = "commit comment \"nt it\"";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that session preparation finds the prompt behind the real banner (including the <c>Last login</c> line that ends in <c>\r\r\n</c>): the first command of the session reports <c>admin@n1:~$</c> as its prompt, the host name being the node name, and the writes of the
	/// preparation are the ones of the platform. Pin.
	/// </summary>
	/// <param name="banner">The login output.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData(VyosTranscripts.INITIAL)]
	[InlineData(VyosTranscripts.INITIAL_RELOGIN)]
	public async Task OpenAsync_WithTheRealBanner_FindsTheOperationalPromptOfTheNode(string banner)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(banner);
		CapturedVyos device = new();
		ScriptedDeviceTransport transport = device.Attach(_time, banner);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal(["\n", "\n", "set terminal width 512\n", "set terminal length 0\n"], transport.Writes.Take(4));
		Assert.Equal("admin@n1:~$", result.Prompt);
	}

	/// <summary>
	/// Verifies that <c>configure</c> is recognized by the real <c>[edit]\r\r\nadmin@n1# </c> prompt (the <c>\r\r\n</c> after <c>[edit]</c> included) and that <c>exit</c> from a clean candidate returns to the operational prompt: the session ends in the operational mode, and
	/// the commands that were sent are <c>configure</c> and <c>exit</c>. Pin.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task EnterAndExitConfigModeAsync_WithTheRealEditPrompt_RoundTripsThroughTheCaptures()
	{
		// Arrange
		CapturedVyos device = new();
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
	/// Verifies that the first exit of a session that is in the operational mode writes no <c>exit</c> when the device answers the probe of the prompt 250 ms late (as in <see cref="CapturedVyos.LateRepaint"/>), and that it does write one when the session is in the configuration mode and
	/// the device answers late as well. Pin.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheDeviceAnswersTheEnterKeyLate_FollowsTheModeOfTheAnswer()
	{
		// Arrange
		CapturedVyos device = new() { LateRepaint = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.ExitConfigModeAsync(Ct);
		int writesAfterTheFirstExit = transport.Writes.Count;
		await session.EnterConfigModeAsync(null, Ct);
		await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.DoesNotContain("exit\n", transport.Writes.Skip(writesAfterOpen).Take(writesAfterTheFirstExit - writesAfterOpen));
		Assert.Contains("exit\n", transport.Writes.Skip(writesAfterTheFirstExit));
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a save is accepted when the device answers like a real VyOS 2026.03, nothing but the prompt (no <c>Done</c>), through a push that commits and saves: the save counts, the session is out of the configuration mode, and the commands that were sent end with the
	/// save and the exit. Pin.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfterAndSaveAfter_AcceptsTheRealSilentSaveReply()
	{
		// Arrange
		CapturedVyos device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["set interfaces loopback lo description nt"], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Saved);
		Assert.Equal(1, device.SaveCount);
		Assert.False(device.InConfig);
		Assert.Equal(["save\n", "exit\n"], transport.Writes.Skip(writesAfterOpen).Where(static write => write != "\n").TakeLast(2));
	}

	/// <summary>
	/// Verifies that the output of an operational command comes back without the echo and the real prompt, and that the prompt the result reports is the trimmed real one. Pin.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendCommandAsync_ShowVersion_ReturnsTheCapturedBodyAndTheRealPrompt()
	{
		// Arrange
		CapturedVyos device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal(VyosTranscripts.Body(VyosTranscripts.SHOW_VERSION), result.Output);
		Assert.Equal("admin@n1:~$", result.Prompt);
	}

	/// <summary>
	/// Verifies that the first command of a session finds the real prompt although the device repaints <c>admin@n1:~$ set terminal length 0</c> a moment after the echo that session preparation waited for
	/// (a real VyOS did, in about one session in eight on a busy host) and answers the prompt search slowly. The earlier driver settled for 30 ms, read the repaint as the prompt, waited for a prompt that
	/// never came and ended in a read timeout. Fails on it.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendCommandAsync_AsTheFirstCommandAfterALateRepaintOfTheTerminalCommand_FindsTheRealPrompt()
	{
		// Arrange
		CapturedVyos device = new() { LateRepaint = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal(VyosTranscripts.Body(VyosTranscripts.SHOW_VERSION), result.Output);
		Assert.Equal("admin@n1:~$", result.Prompt);
	}

	/// <summary>
	/// Verifies that the driver's default error pattern rejects the two real <c>set</c> failures (an unknown top node and an unknown node below a known one), names the line, carries the
	/// device output but not the path in the message, and leaves the session in configuration mode (no commit was asked for, so nothing is discarded). Fails on the invented
	/// <c>Invalid command</c> pattern.
	/// </summary>
	/// <param name="rejectedLine">The line that the device rejects.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("set bogus path")]
	[InlineData("set system snmp community SECRETCOMM authorization ro")]
	public async Task SendConfigAsync_WithARealRejectedLine_ThrowsThroughTheDefaultErrorPattern(string rejectedLine)
	{
		// Arrange
		CapturedVyos device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([rejectedLine], null, Ct));

		// Assert
		Assert.Equal(rejectedLine, exception.Command);
		Assert.Equal("Configuration path:", exception.MatchedError?.Trim());
		Assert.Equal(0, exception.LineIndex);
		Assert.Contains("Set failed", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("bogus", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("SECRETCOMM", exception.Message, StringComparison.Ordinal);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that a rejected line after an accepted one reports its index and that the accepted line counts as retained (the session stays in configuration mode with it staged).
	/// Fails on the invented <c>Invalid command</c> pattern.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithAnAcceptedLineThenARejectedOne_ReportsTheIndexOfTheRejectedLine()
	{
		// Arrange
		CapturedVyos device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([ACCEPTED_AT_SET_LINE, "set bogus path"], null, Ct));

		// Assert
		Assert.Equal(1, exception.LineIndex);
		Assert.Equal(1, exception.RetainedLineCount);
		Assert.Equal(["set interfaces ethernet eth9 description x"], device.Candidate);
	}

	/// <summary>
	/// Verifies that with commit requested a rejected line leaves configuration mode through <c>exit</c> and <c>exit discard</c> (the real refusal text), so the staged line is gone.
	/// Fails on the invented <c>Invalid command</c> pattern.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithARealRejectedLineAndCommitAfter_DiscardsTheStagedLines()
	{
		// Arrange
		CapturedVyos device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync([ACCEPTED_AT_SET_LINE, "set bogus path", "set never sent"], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal("set bogus path", exception.Command);
		Assert.DoesNotContain("set never sent\n", transport.Writes);
		Assert.Contains("exit discard\n", transport.Writes);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that the output a successful <c>set</c> leaves behind (the silent reply, and a line VyOS only rejects at commit time) is not read as a rejection by the default pattern. Pin.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithALineVyosAcceptsSilently_IsNotRejectedAtTheSetLine()
	{
		// Arrange
		CapturedVyos device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync([ACCEPTED_AT_SET_LINE], null, Ct);

		// Assert
		Assert.False(result.Committed);
		Assert.Equal(["set interfaces ethernet eth9 description x"], device.Candidate);
	}

	/// <summary>
	/// Verifies that a line VyOS accepts silently and rejects at commit time fails the commit with <c>Commit failed</c>, although the prompt arrives long after the failure text (in a later
	/// chunk): the reply is read through to the prompt, and the validation report is carried in the exception output. Pin.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithALineInvalidOnlyAtCommit_FailsTheCommitAndWaitsForTheLatePrompt()
	{
		// Arrange
		CapturedVyos device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync([ACCEPTED_AT_SET_LINE], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal("commit", exception.Command);
		Assert.Equal("Commit failed", exception.MatchedError);
		Assert.Null(exception.LineIndex);
		Assert.Contains("Interface \"eth9\" does not exist!", exception.Output, StringComparison.Ordinal);
		Assert.Contains("BGP system-as number must be defined!", exception.Output, StringComparison.Ordinal);
		Assert.EndsWith("admin@n1# ", exception.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the warning a successful commit prints (<c>WARNING: BGP neighbor ... requires address-family!</c>) is not an error: the commit returns its output, and the late prompt is
	/// awaited, so the commit takes exactly the 3 s that the prompt is late on the fake clock. Pin.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task CommitAsync_WhenTheCommitSucceedsWithAWarning_ReturnsTheOutput()
	{
		// Arrange
		CapturedVyos device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		await session.SendConfigAsync(["set protocols bgp neighbor 192.0.2.9 remote-as 65002"], null, Ct);
		TimeSpan start = _time.Elapsed;

		// Act
		string output = await session.CommitAsync("nt it", Ct);
		TimeSpan elapsed = _time.Elapsed - start;

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(3), elapsed);
		Assert.Contains("WARNING: BGP neighbor \"192.0.2.9\" requires address-family!", output, StringComparison.Ordinal);
		Assert.EndsWith("admin@n1# ", output, StringComparison.Ordinal);
		Assert.Equal([COMMIT_WITH_COMMENT], device.Commits);
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies that <c>exit</c> with uncommitted changes meets the real refusal (which follows the stale prompt of the previous command) and that the driver answers with
	/// <c>exit discard</c> and ends in operational mode. Pin.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task ExitConfigModeAsync_WithTheRealRefusal_SendsExitDiscardAndLeavesConfigMode()
	{
		// Arrange
		CapturedVyos device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		await session.SendConfigAsync([ACCEPTED_AT_SET_LINE], null, Ct);

		// Act
		string output = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Contains("Cannot exit: configuration modified", output, StringComparison.Ordinal);
		Assert.Contains("exit discard\n", transport.Writes);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that the real refusal is found although it arrives 400 ms after the stale configuration prompt that precedes it in the capture: the first prompt must not end the read, or the
	/// driver would never send <c>exit discard</c> and the check of the mode would find the session still in configuration mode; the exit takes exactly 1 s of fake time (the 400 ms
	/// of the gap and the waits of the descriptor-driven exit of the core). Fails on a read that stops at the first prompt.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task ExitConfigModeAsync_WithTheRealRefusalArrivingAfterAGap_SendsExitDiscardAndLeavesConfigMode()
	{
		// Arrange
		CapturedVyos device = new() { RefusalGap = TimeSpan.FromMilliseconds(400) };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		await session.SendConfigAsync([ACCEPTED_AT_SET_LINE], null, Ct);
		TimeSpan start = _time.Elapsed;

		// Act
		string output = await session.ExitConfigModeAsync(Ct);
		TimeSpan elapsed = _time.Elapsed - start;

		// Assert
		Assert.Contains("Cannot exit: configuration modified", output, StringComparison.Ordinal);
		Assert.Contains("exit discard\n", transport.Writes);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
		Assert.Equal(TimeSpan.FromSeconds(1), elapsed);
	}

	/// <summary>
	/// Verifies that a push that commits and saves in one session works against the real silent save: committed, saved, and out of configuration mode, with no unsaved-changes warning left
	/// behind. Fails on the earlier driver, which reported the commit as done but the save as failed (<see cref="DeviceCommitOutcomeUnknownException"/>).
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfterAndSaveAfterOnTheRealDevice_CommitsAndSaves()
	{
		// Arrange
		CapturedVyos device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["set interfaces loopback lo description nt"], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.True(result.Saved);
		Assert.Equal(["commit"], device.Commits);
		Assert.Equal(1, device.SaveCount);
		Assert.False(device.Unsaved);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that the save that really failed on a node (the file could not be written) is reported, after the commit it follows was confirmed: the change is on the device, the save is
	/// the inner failure, and the exception carries the real error text in its output and not in its message. Also pins that the real device prints no unsaved-changes warning on the <c>exit</c>
	/// after a failed save (the warning cannot be what tells a good save from a bad one).
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfterAndSaveAfterWhenTheRealSaveFails_ReportsTheCommittedChangeAndTheFailedSave()
	{
		// Arrange
		CapturedVyos device = new() { SaveReply = VyosTranscripts.SAVE_FAILED };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		DeviceCommitOutcomeUnknownException failure = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => session.SendConfigAsync(["set interfaces loopback lo description nt"], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct));

		// Assert
		Assert.True(failure.CommitConfirmed);
		DeviceConfigException inner = Assert.IsType<DeviceConfigException>(failure.InnerException);
		Assert.Contains("failed to write config file", inner.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("failed to write config file", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("have not been saved", inner.Output, StringComparison.Ordinal);
		Assert.Equal(["commit"], device.Commits);
		Assert.Equal(0, device.SaveCount);
	}

	/// <summary>
	/// Verifies that the real brace-format configuration (what <c>show configuration</c> prints, device-masked <c>****************</c> lines included) is returned whole and is not refused
	/// by the default error pattern, which also guards the first line of a retrieved configuration. Pin.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task GetConfigAsync_WithTheRealBraceConfiguration_ReturnsItUnrefused()
	{
		// Arrange
		CapturedVyos device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		string config = await session.GetConfigAsync(ConfigSource.Running, Ct);

		// Assert
		Assert.Equal(string.Join('\n', VyosTranscripts.ShowConfigurationLines), config);
		Assert.StartsWith("interfaces {", config, StringComparison.Ordinal);
	}

	/// <summary>A device that answers with the captured replies of a real VyOS, keeping a candidate and the configuration mode.</summary>
	private sealed class CapturedVyos
	{
		private readonly List<string> _candidate = [];

		private readonly List<string> _commits = [];

		/// <summary>Gets whether the session is in configuration mode.</summary>
		public bool InConfig { get; private set; }

		/// <summary>Gets the lines staged and not yet committed.</summary>
		public IReadOnlyList<string> Candidate => _candidate;

		/// <summary>Gets the commit commands that succeeded.</summary>
		public IReadOnlyList<string> Commits => _commits;

		/// <summary>Gets or sets whether the device repaints its prompt and the typed line after the echo of <c>set terminal length 0</c> (150 ms later, no prompt behind it yet) and answers a bare Enter 250 ms late.</summary>
		public bool LateRepaint { get; set; }

		/// <summary>Gets or sets how long after the stale configuration prompt the rest of the captured refusal to exit arrives; zero delivers the capture as one chunk.</summary>
		public TimeSpan RefusalGap { get; set; }

		/// <summary>Gets or sets the reply to <c>save</c>; the default is the silent one a real VyOS 2026.03 gives.</summary>
		public string SaveReply { get; set; } = VyosTranscripts.SAVE;

		/// <summary>Gets how many saves succeeded (the reply was not the captured failure).</summary>
		public int SaveCount { get; private set; }

		/// <summary>Gets whether a commit is not saved yet; any <c>save</c>, a failed one included, clears it (as the real device does), which is what the <c>exit</c> warning reports.</summary>
		public bool Unsaved { get; private set; }

		private string Prompt => InConfig ? VyosTranscripts.CONFIG_PROMPT : VyosTranscripts.OPERATIONAL_PROMPT;

		/// <summary>Creates a transport positioned at the banner and the first prompt.</summary>
		/// <param name="time">The fake clock.</param>
		/// <param name="banner">The login output up to and including the first prompt.</param>
		/// <returns>The transport.</returns>
		public ScriptedDeviceTransport Attach(ManualTimeProvider time, string banner = VyosTranscripts.INITIAL)
		{
			ScriptedDeviceTransport transport = new(time, VyosTranscripts.OPERATIONAL_PROMPT)
			{
				Responder = Respond,
			};
			transport.Emit(banner);
			return transport;
		}

		private static IReadOnlyList<ScriptChunk> Say(string text) => [new ScriptChunk(text)];

		private IReadOnlyList<ScriptChunk> Respond(string data)
		{
			string line = data.TrimEnd('\r', '\n');
			string echo = line + "\r\n";

			switch (line)
			{
				case "":
					return LateRepaint ? [new ScriptChunk("\r\n" + Prompt, TimeSpan.FromMilliseconds(250))] : Say("\r\n" + Prompt);

				case "set terminal width 512":
					return Say(VyosTranscripts.SET_TERMINAL_WIDTH);

				case "set terminal length 0":
					return LateRepaint
						? [new ScriptChunk("set terminal length 0\r\n"), new ScriptChunk(VyosTranscripts.BASE_PROMPT + ":~$ set terminal length 0", TimeSpan.FromMilliseconds(150))]
						: Say(VyosTranscripts.SET_TERMINAL_LENGTH);

				case "show version":
					return Say(VyosTranscripts.SHOW_VERSION);

				case "show configuration":
					return Say(echo + string.Concat(VyosTranscripts.ShowConfigurationLines.Select(static text => text + "\r\n")) + Prompt);

				case "configure":
					InConfig = true;
					return Say(VyosTranscripts.CONFIGURE);

				case "set bogus path":
					return Say(VyosTranscripts.SET_BOGUS_PATH);

				case "set system snmp community SECRETCOMM authorization ro":
					return Say(VyosTranscripts.SET_SNMP_UNDER_SYSTEM);

				case "commit":
					return Commit(echo, line);

				case COMMIT_WITH_COMMENT:
					return Commit(VyosTranscripts.COMMIT_WITH_WARNING, line);

				case "save":
					Unsaved = false;
					if (!string.Equals(SaveReply, VyosTranscripts.SAVE_FAILED, StringComparison.Ordinal))
					{
						SaveCount++;
					}

					return Say(SaveReply);

				case "exit":
					return Exit(echo);

				case "exit discard":
					_candidate.Clear();
					InConfig = false;
					return Say(VyosTranscripts.EXIT_DISCARD);
			}

			if (InConfig && line.StartsWith("set ", StringComparison.Ordinal))
			{
				_candidate.Add(line);
				return Say(echo + Prompt);
			}

			return Say(echo + Prompt);
		}

		private IReadOnlyList<ScriptChunk> Commit(string reply, string line)
		{
			// VyOS validates the whole candidate; the eth9 line is the one that does not exist.
			bool fails = _candidate.Any(static candidate => candidate.Contains("eth9", StringComparison.Ordinal));
			if (!fails)
			{
				_commits.Add(line);
				_candidate.Clear();
				Unsaved = true;
			}

			string body = fails ? VyosTranscripts.COMMIT_FAILED : reply;

			// The prompt of a commit arrives more than 2.5 s after the text (a later chunk).
			return [new ScriptChunk(body), new ScriptChunk(VyosTranscripts.CONFIG_PROMPT, TimeSpan.FromSeconds(3))];
		}

		private IReadOnlyList<ScriptChunk> Exit(string echo)
		{
			if (!InConfig)
			{
				return Say(echo);
			}

			if (_candidate.Count > 0)
			{
				if (RefusalGap <= TimeSpan.Zero)
				{
					return Say(VyosTranscripts.EXIT_REFUSED);
				}

				// The capture is the stale prompt of the previous command followed by the refusal; here they arrive RefusalGap apart.
				string stale = "exit\r\n" + VyosTranscripts.CONFIG_PROMPT;
				return [new ScriptChunk(stale), new ScriptChunk(VyosTranscripts.EXIT_REFUSED[stale.Length..], RefusalGap)];
			}

			InConfig = false;
			return Say(Unsaved ? VyosTranscripts.EXIT_AFTER_COMMIT : echo + "exit\r\n" + VyosTranscripts.OPERATIONAL_PROMPT);
		}
	}
}

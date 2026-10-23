// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Scripted-transcript tests of the <c>nokia_srl</c> driver, written against a real SR Linux, and its commit model.
/// </summary>
/// <remarks>
/// <para>
/// The device is <see cref="NokiaSrlScript"/>, whose replies are the captures in <see cref="NokiaSrlCaptures"/> (image <c>ghcr.io/nokia/srlinux:26.7.2</c>, 2026-10-09).
/// Tests that pin text handling replay the captures themselves, byte for byte, through the driver.
/// </para>
/// <para>
/// The behaviour that matters most is the one the device does not provide: a private candidate <b>survives the SSH session</b>, so the driver discards
/// uncommitted lines when it leaves the candidate and when it enters it from running mode. The tests below pin both directions (a stale candidate is never committed; staged lines of
/// the same session are).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NokiaSrlDriverTests
{
	private const string BASE_PROMPT = "A:admin@n1";

	private const string STALE_LINE = "set / system information location \"stale\"";

	private const string LINE_ONE = "set / interface ethernet-1/1 admin-state disable";

	private const string LINE_TWO = "set / system information location \"nt-it\"";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies the exact writes of SR Linux session preparation: Enter, the two environment commands, then the Enter key of prompt detection. There is no paging command.
	/// </summary>
	[Fact]
	public async Task OpenAsync_NokiaSrl_WritesThePreparationSequence()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Assert
		Assert.Equal("NokiaSrlDriver", session.Driver.GetType().Name);
		Assert.Equal(["\n", "environment complete-on-space false\n", "environment cli-engine type basic\n", "\n"], transport.Writes);
		Assert.Equal(BASE_PROMPT, session.BasePrompt);
	}

	/// <summary>
	/// Verifies that both device types of the family run the SR Linux driver and that there is no Telnet variant.
	/// </summary>
	[Theory]
	[InlineData("nokia_srl")]
	public async Task OpenAsync_NokiaSrlDeviceTypes_UseTheNokiaSrlDriver(string deviceType)
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// Assert
		Assert.Equal("NokiaSrlDriver", session.Driver.GetType().Name);
		Assert.Equal(BASE_PROMPT, session.BasePrompt);
		Assert.Throws<DeviceUnsupportedException>(() => AllDrivers.Registry.Resolve("nokia_srl_telnet"));
	}

	/// <summary>
	/// Verifies that the base prompt is the second line of the prompt without its terminator, whatever the user and host name.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithOtherUserAndHostname_SetsTheSecondPromptLineAsTheBasePrompt()
	{
		// Arrange
		NokiaSrlScript device = new("leaf-01", "netops");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Assert
		Assert.Equal("A:netops@leaf-01", session.BasePrompt);
	}

	/// <summary>
	/// Verifies, with the login banner and both preparation replies exactly as the device sent them (escape characters included), that the redraw phase is stripped and
	/// waited out, and that a command sent afterwards gets a clean reply.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithTheVerbatimCapturedLogin_PreparesTheSessionAndReadsCleanReplies()
	{
		// Arrange
		bool plainEngine = false;
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "A:admin@n1# ");
		transport.Responder = data =>
		{
			string line = data.TrimEnd('\r', '\n');
			switch (line)
			{
				case "environment complete-on-space false":
					return [new ScriptChunk(NokiaSrlCaptures.CompleteOnSpaceReply)];
				case "environment cli-engine type basic":
					plainEngine = true;
					return [new ScriptChunk(NokiaSrlCaptures.BasicEngineReply)];
				default:
					return [new ScriptChunk(plainEngine ? "\r\n\r\n--{ running }--[  ]--\r\nA:admin@n1# " : "\r\r\n\u001b[0m--{ running }--[  ]--\u001b[0m\r\r\n\u001b[0mA:admin@n1#\u001b[11D\u001b[12C\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h")];
			}
		};
		transport.Emit(NokiaSrlCaptures.Initial);
		transport.On("show version\n", NokiaSrlCaptures.ShowVersion);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal(BASE_PROMPT, session.BasePrompt);
		Assert.Equal(NokiaSrlCaptures.Body(NokiaSrlCaptures.ShowVersion), result.Output);
		Assert.DoesNotContain('\u001b', result.Output);
	}

	#endregion

	#region Commands and prompt stripping

	/// <summary>
	/// Verifies that command output comes back without the command echo, the blank line, the context line, and the prompt line.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ShowCommand_ReturnsOutputWithoutContextLineAndPrompt()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		transport.On("show version\n", NokiaSrlCaptures.ShowVersion);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal(["\n", "show version\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(NokiaSrlCaptures.Body(NokiaSrlCaptures.ShowVersion), result.Output);
		Assert.Contains("Software Version     : v26.7.2", result.Output, StringComparison.Ordinal);
		Assert.Equal("A:admin@n1#", result.Prompt);
	}

	/// <summary>
	/// Verifies that the output of each captured command is reduced to the lines the device printed for it, from the captures themselves.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="capture">The name of the capture in <see cref="NokiaSrlCaptures"/>.</param>
	[Theory]
	[InlineData("show interface ethernet-1/1", nameof(NokiaSrlCaptures.ShowInterfaceUp))]
	[InlineData("show interface ethernet-1/9", nameof(NokiaSrlCaptures.ShowInterfaceAdminDown))]
	[InlineData("show interface mgmt0", nameof(NokiaSrlCaptures.ShowInterfaceMgmt0))]
	[InlineData("show interface ethernet-1/99", nameof(NokiaSrlCaptures.ShowInterfaceMissing))]
	[InlineData("show interface ethernet-1/1.0", nameof(NokiaSrlCaptures.ShowInterfaceSubinterfaceName))]
	[InlineData("show system lldp neighbor", nameof(NokiaSrlCaptures.LldpNeighborEmpty))]
	[InlineData("set / interface ethernet-1/1 admin-state disable", nameof(NokiaSrlCaptures.SetOk))]
	[InlineData("set / bogus-path foo", nameof(NokiaSrlCaptures.SetParsingError))]
	[InlineData("frobnicate", nameof(NokiaSrlCaptures.Frobnicate))]
	[InlineData("save startup", nameof(NokiaSrlCaptures.SaveStartup))]
	[InlineData("info from running / system information", nameof(NokiaSrlCaptures.InfoRunningSystemInformation))]
	public async Task SendCommandAsync_CapturedCommand_ReturnsTheCapturedBodyOnly(string command, string capture)
	{
		// Arrange
		string transcript = (string)typeof(NokiaSrlCaptures).GetProperty(capture)!.GetValue(null)!;
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		transport.On(command + "\n", transcript);

		// Act
		CommandResult result = await session.SendCommandAsync(command, null, Ct);

		// Assert
		Assert.Equal(NokiaSrlCaptures.Body(transcript), result.Output);
	}

	/// <summary>
	/// Verifies that the sanitized reply of a port that does not exist is exactly two rule lines: this is the text the port-down classifier recognizes as "not found".
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ShowInterfaceOfAMissingPort_ReturnsTwoRuleLinesOnly()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		transport.On("show interface ethernet-1/99\n", NokiaSrlCaptures.ShowInterfaceMissing);

		// Act
		CommandResult result = await session.SendCommandAsync("show interface ethernet-1/99", null, Ct);

		// Assert
		Assert.Equal(new string('=', 511) + "\n" + new string('=', 511), result.Output);
	}

	/// <summary>
	/// Verifies that a parse error whose options list contains <c>'#'</c> does not end a prompt read early, so the next mode check reads its own reply.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAParseErrorThatListsAHash_KeepsTheModeChecksInSync()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.RejectedConfig.Add("set / bogus-path foo");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["set / bogus-path foo"], new ConfigOptions { ErrorPattern = string.Empty }, Ct);
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.Contains("Parsing error: Unknown token 'bogus-path'", result.Output, StringComparison.Ordinal);
		Assert.True(inConfig);
		Assert.Empty(device.Candidate);
	}

	#endregion

	#region Enable mode (none)

	/// <summary>
	/// Verifies that SR Linux has no enable mode: the session is always privileged and enable never touches the device.
	/// </summary>
	[Fact]
	public async Task EnableModeMethods_OnNokiaSrl_NeverTouchTheDevice()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		bool enabled = await session.IsEnabledAsync(Ct);
		string enableOutput = await session.EnableAsync(Ct);
		string exitOutput = await session.ExitEnableModeAsync(Ct);

		// Assert
		Assert.True(enabled);
		Assert.Equal(string.Empty, enableOutput);
		Assert.Equal(string.Empty, exitOutput);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that SR Linux has no paging step: <c>terminal length 0</c> is a parse error on it, so the platform declares none and the session never sends it.
	/// </summary>
	[Fact]
	public async Task TurnPagingOffAsync_OnNokiaSrl_NeverTouchesTheDevice()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		IEnumerable<SetupStep> paging = session.Driver.Platform.Setup.Where(static step => step.Role == SetupStepRole.Paging);

		// Assert
		Assert.Empty(paging);
		Assert.DoesNotContain(transport.Writes, static write => write.StartsWith("terminal ", StringComparison.Ordinal));
	}

	#endregion

	#region Configuration mode

	/// <summary>
	/// Verifies the configuration-mode round trip and the exact commands sent: <c>enter candidate private</c>, then <c>enter running</c> (nothing is uncommitted).
	/// </summary>
	[Fact]
	public async Task EnterAndExitConfigModeAsync_RoundTrip_UsesEnterCandidatePrivateAndEnterRunning()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string enterOutput = await session.EnterConfigModeAsync(null, Ct);
		bool inConfig = await session.IsInConfigModeAsync(Ct);
		await session.ExitConfigModeAsync(Ct);
		bool stillInConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.True(inConfig);
		Assert.False(stillInConfig);
		Assert.Matches(@"--\{ candidate private nettiller-[0-9a-f]{12} \}--\[  \]--", enterOutput);
		Assert.Equal(["\n", "enter candidate private\n", "\n", "\n", "enter running\n", "\n"], NokiaSrlScript.WithoutCandidateNames(transport.Writes.Skip(writesAfterOpen)));
		Assert.Equal(0, device.DiscardCount);
	}

	/// <summary>
	/// Verifies, for every form of the context line, whether the session counts as being in configuration mode: only a candidate does, with or without flags.
	/// </summary>
	/// <param name="context">The context line.</param>
	/// <param name="expected">Whether it is configuration mode.</param>
	[Theory]
	[InlineData("--{ running }--[  ]--", false)]
	[InlineData("--{ + running }--[  ]--", false)]
	[InlineData("--{ * running }--[  ]--", false)]
	[InlineData("--{ candidate private private-admin }--[  ]--", true)]
	[InlineData("--{ + candidate private private-admin }--[  ]--", true)]
	[InlineData("--{ * candidate private private-admin }--[  ]--", true)]
	[InlineData("--{ +* candidate private private-admin }--[  ]--", true)]
	[InlineData("--{ !+* candidate shared default }--[ interface ethernet-1/1 ]--", true)]
	[InlineData("--{ candidate private nettiller-0123456789ab }--[  ]--", true)]
	[InlineData("--{ [FACTORY] + running }--[  ]--", false)]
	[InlineData("--{ [FACTORY] + candidate private nettiller-0123456789ab }--[  ]--", true)]
	[InlineData("--{ [FACTORY] +* candidate private nettiller-0123456789ab }--[  ]--", true)]
	public async Task IsInConfigModeAsync_WithTheContextLine_ReadsTheDatastore(string context, bool expected)
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		transport.On("\n", "\r\n\r\n" + context + "\r\nA:admin@n1# ");

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.Equal(expected, inConfig);
	}

	/// <summary>
	/// Verifies which context lines make the driver discard before it leaves the candidate: the <c>*</c> flag of uncommitted changes does, the <c>+</c> of an unsaved running
	/// configuration does not.
	/// </summary>
	/// <param name="context">The context line of the candidate.</param>
	/// <param name="discards">Whether <c>discard stay</c> is sent before <c>enter running</c>.</param>
	[Theory]
	[InlineData("--{ candidate private private-admin }--[  ]--", false)]
	[InlineData("--{ + candidate private private-admin }--[  ]--", false)]
	[InlineData("--{ * candidate private private-admin }--[  ]--", true)]
	[InlineData("--{ +* candidate private private-admin }--[  ]--", true)]
	public async Task ExitConfigModeAsync_WithTheContextLine_DiscardsOnlyForTheUncommittedFlag(string context, bool discards)
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		transport.On("\n", "\r\n\r\n" + context + "\r\nA:admin@n1# ");
		transport.On("discard stay\n", "discard stay\r\nAll changes have been discarded. Starting new transaction.\r\n\r\n--{ + candidate private private-admin }--[  ]--\r\nA:admin@n1# ");
		transport.On("enter running\n", "enter running\r\n\r\n--{ running }--[  ]--\r\nA:admin@n1# ");
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.ExitConfigModeAsync(Ct);

		// Assert
		string[] expectedWrites = discards ? ["\n", "discard stay\n", "enter running\n"] : ["\n", "enter running\n"];
		Assert.Equal(expectedWrites, transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that leaving configuration mode with uncommitted lines discards them first: the device keeps a private candidate across sessions, and
	/// <c>exit</c> with changes does nothing.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WithUncommittedChanges_SendsDiscardStayThenEnterRunning()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.SendConfigAsync([LINE_ONE], new ConfigOptions { ExitConfigMode = false }, Ct);
		int writesBeforeExit = transport.Writes.Count;

		// Act
		string output = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Equal(["\n", "discard stay\n", "enter running\n"], transport.Writes.Skip(writesBeforeExit));
		Assert.Contains("All changes have been discarded.", output, StringComparison.Ordinal);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that leaving configuration mode without changes (nothing was staged, or it was committed) does not send <c>discard stay</c>.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_AfterACommit_DoesNotDiscard()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.SendConfigAsync([LINE_ONE], new ConfigOptions { ExitConfigMode = false, CommitAfter = true }, Ct);

		// Act
		await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.DoesNotContain("discard stay\n", transport.Writes);
		Assert.Equal(0, device.DiscardCount);
		Assert.Equal([LINE_ONE], device.Running);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that leaving configuration mode outside it does not touch anything but the Enter key of the mode check.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_FromRunningMode_OnlyChecksTheMode()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Equal(string.Empty, output);
		Assert.Equal(["\n"], transport.Writes.Skip(writesAfterOpen));
	}

	/// <summary>
	/// Verifies that a discard the device does not carry out (the <c>*</c> flag stays) is an error, not a silent exit that would leave lines in the candidate.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WhenTheDiscardDoesNotClearTheFlag_ThrowsDeviceModeException()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.SendConfigAsync([LINE_ONE], new ConfigOptions { ExitConfigMode = false }, Ct);
		transport.On("discard stay\n", "discard stay\r\nError: nothing was discarded\r\n\r\n--{ * candidate private private-admin }--[  ]--\r\nA:admin@n1# ");

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.ExitConfigModeAsync(Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
		Assert.DoesNotContain("enter running\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that entering a candidate that holds lines of an earlier visit discards them before any line is written, so a push with commit
	/// commits only its own lines.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_IntoAStaleCandidate_DiscardsTheStaleLinesBeforeTheFirstLine()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.SeedCandidate(STALE_LINE);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync([LINE_TWO], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		List<string> writes = [.. transport.Writes];
		List<string> unnamed = [.. NokiaSrlScript.WithoutCandidateNames(writes)];
		Assert.True(writes.IndexOf("discard stay\n") > unnamed.IndexOf("enter candidate private\n"));
		Assert.True(writes.IndexOf("discard stay\n") < writes.IndexOf(LINE_TWO + "\n"));
		Assert.Equal([LINE_TWO], device.Running);
		Assert.DoesNotContain(STALE_LINE, device.Running);
		Assert.Empty(device.Candidate);
		Assert.Equal(1, device.DiscardCount);
		Assert.True(result.Committed);
		Assert.Contains("is not empty", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a stale candidate that cannot be discarded stops the push before any line is written, instead of committing someone else's lines with it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheStaleCandidateCannotBeDiscarded_ThrowsBeforeWritingALine()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.SeedCandidate(STALE_LINE);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		transport.On("discard stay\n", "discard stay\r\nError: nothing was discarded\r\n\r\n--{ +* candidate private private-admin }--[  ]--\r\nA:admin@n1# ");

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync([LINE_TWO], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
		Assert.DoesNotContain(LINE_TWO + "\n", transport.Writes);
		Assert.Empty(device.Running);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that lines staged in the session are not discarded by the commit that follows in the same session: entering the candidate discards only on the way in from running mode.
	/// </summary>
	[Fact]
	public async Task CommitAsync_AfterStagingInTheSameSession_CommitsTheStagedLinesWithoutDiscarding()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.SendConfigAsync([LINE_ONE, LINE_TWO], new ConfigOptions { ExitConfigMode = false }, Ct);

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.DoesNotContain("discard stay\n", transport.Writes);
		Assert.Equal([LINE_ONE, LINE_TWO], device.Running);
		Assert.Equal(["commit stay"], device.Commits);
		Assert.Empty(device.Candidate);
		Assert.Contains("All changes have been committed.", output, StringComparison.Ordinal);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that a commit-only call in a new session commits nothing when another client left lines behind (the premise of
	/// <see cref="DeviceDriver.DiscardsUncommittedOnExit"/>), leaves those lines where they are, and that the device's <c>Nothing to commit.</c> is a success.
	/// </summary>
	[Fact]
	public async Task CommitAsync_InANewSessionAfterAnEarlierOneLeftLines_CommitsNothing()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.LeaveCandidate("private-admin", STALE_LINE);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Contains("Nothing to commit.", output, StringComparison.Ordinal);
		Assert.Empty(device.Running);
		Assert.Equal([STALE_LINE], device.LinesOf("private-admin"));
		Assert.Equal(["commit stay"], device.Commits);
	}

	/// <summary>
	/// Verifies that a session that ends in the candidate with uncommitted lines does not leave them for the next session.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterStagingWithoutCommit_LeavesNothingForTheNextSession()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport first = device.Attach(_time);
		DeviceSession firstSession = await TestSessions.OpenAsync("nokia_srl", first, _time);
		await firstSession.SendConfigAsync([STALE_LINE], new ConfigOptions { ExitConfigMode = false }, Ct);

		// Act
		await firstSession.DisposeAsync();
		ScriptedDeviceTransport second = device.Attach(_time);
		await using DeviceSession secondSession = await TestSessions.OpenAsync("nokia_srl", second, _time);
		string entered = await secondSession.EnterConfigModeAsync(null, Ct);

		// Assert
		Assert.DoesNotContain("is not empty", entered, StringComparison.Ordinal);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
		Assert.DoesNotContain("discard stay\n", second.Writes);
	}

	#endregion

	#region Sending configuration lines

	/// <summary>
	/// Verifies that, like the other private-candidate drivers, a configuration set without commit does not leave configuration mode (leaving would discard the lines).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithoutCommit_StaysInConfigModeWithTheCandidate()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync([LINE_ONE, LINE_TWO], null, Ct);

		// Assert
		Assert.Equal(["\n", "enter candidate private\n", LINE_ONE + "\n", LINE_TWO + "\n"], NokiaSrlScript.WithoutCandidateNames(transport.Writes.Skip(writesAfterOpen)));
		Assert.True(device.InConfig);
		Assert.Equal([LINE_ONE, LINE_TWO], device.Candidate);
		Assert.Empty(device.Running);
		Assert.False(result.Committed);
	}

	/// <summary>
	/// Verifies the exact writes of a configuration set with commit: enter, lines, the mode check of the commit, <c>commit stay</c>, then leave configuration mode without a
	/// discard (nothing is left to discard).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfter_CommitsThenLeavesConfigMode()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync([LINE_ONE, LINE_TWO], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.Equal(
			["\n", "enter candidate private\n", LINE_ONE + "\n", LINE_TWO + "\n", "\n", "commit stay\n", "\n", "enter running\n"],
			NokiaSrlScript.WithoutCandidateNames(transport.Writes.Skip(writesAfterOpen)));
		Assert.True(result.Committed);
		Assert.Equal(["commit stay"], device.Commits);
		Assert.Equal([LINE_ONE, LINE_TWO], device.Running);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that a rejected line (found with the driver's default error pattern) with commit requested leaves configuration mode, which discards the partial candidate.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheDefaultErrorPatternMatchesWithCommit_DiscardsThePartialCandidate()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.RejectedConfig.Add("set / bogus-path foo");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync([LINE_ONE, "set / bogus-path foo", "set / never sent"], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal("set / bogus-path foo", exception.Command);
		Assert.Equal("Parsing error:", exception.MatchedError);
		Assert.DoesNotContain("bogus", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("set / never sent\n", transport.Writes);
		Assert.Empty(device.Commits);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that without commit a rejected line leaves the session in configuration mode with the earlier lines pending (the session discards them when it ends).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheDefaultErrorPatternMatchesWithoutCommit_StaysInConfigMode()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.RejectedConfig.Add("set / bogus-path foo");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync([LINE_ONE, "set / bogus-path foo"], null, Ct));

		// Assert
		Assert.Equal("set / bogus-path foo", exception.Command);
		Assert.True(device.InConfig);
		Assert.Equal([LINE_ONE], device.Candidate);
	}

	#endregion

	#region Commit

	/// <summary>
	/// Verifies that committing from running mode enters configuration mode first and sends <c>commit stay</c>.
	/// </summary>
	[Fact]
	public async Task CommitAsync_FromRunningMode_EntersConfigModeThenCommitsStay()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Equal(["\n", "enter candidate private\n", "commit stay\n"], NokiaSrlScript.WithoutCandidateNames(transport.Writes.Skip(writesAfterOpen)));
		Assert.EndsWith("A:admin@n1# ", output, StringComparison.Ordinal);
		Assert.Equal(["commit stay"], device.Commits);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that the captured success texts of <c>commit stay</c> (applied, and nothing to commit) are the markers the driver accepts.
	/// </summary>
	/// <param name="capture">The name of the capture in <see cref="NokiaSrlCaptures"/>.</param>
	[Theory]
	[InlineData(nameof(NokiaSrlCaptures.CommitOk))]
	[InlineData(nameof(NokiaSrlCaptures.CommitNothing))]
	public async Task CommitAsync_WithTheCapturedSuccessReply_Succeeds(string capture)
	{
		// Arrange
		string transcript = (string)typeof(NokiaSrlCaptures).GetProperty(capture)!.GetValue(null)!;
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);
		transport.On("commit stay\n", transcript.Replace("--{ + candidate private private-admin }--", "--{ candidate private private-admin }--", StringComparison.Ordinal));

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Contains("Starting new transaction.", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the failure of a commit (the device rejects a line at commit time, text from the capture) raises a configuration exception that carries the device output but
	/// not in its message, and that the candidate is discarded so the rejected lines do not stay on the device.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDeviceRejectsTheCommit_ThrowsDeviceConfigExceptionAndDiscards()
	{
		// Arrange
		NokiaSrlScript device = new() { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.SendConfigAsync(["set / network-instance default interface ethernet-1/1.0"], new ConfigOptions { ExitConfigMode = false }, Ct);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("commit stay", exception.Command);
		Assert.Equal("Commit failed", exception.MatchedError);
		Assert.Contains("subinterface ethernet-1/1.0 not found", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("subinterface", exception.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
		Assert.Empty(device.Running);
		Assert.Empty(device.Candidate);
		Assert.Equal(1, device.DiscardCount);
	}

	/// <summary>
	/// Verifies that a reply that is neither of the success texts is a failure, never a silent success.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheReplyHasNoSuccessMarker_ThrowsDeviceConfigException()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);
		transport.On("commit stay\n", "commit stay\r\nsomething else happened\r\n\r\n--{ * candidate private private-admin }--[  ]--\r\nA:admin@n1# ");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("commit stay", exception.Command);
		Assert.Null(exception.MatchedError);
		Assert.Contains("something else happened", exception.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a commit whose reply never arrives is an unknown outcome, not a read timeout: the commit may still complete on the device.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDeviceStopsAnswering_ThrowsDeviceCommitOutcomeUnknownException()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);
		transport.On("commit stay\n", "commit stay\r\n");

		// Act
		DeviceCommitOutcomeUnknownException exception = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(() => session.CommitAsync(null, TimeSpan.FromSeconds(5), Ct));

		// Assert
		Assert.False(exception.CommitConfirmed);
		Assert.IsAssignableFrom<DeviceReadTimeoutException>(exception.InnerException);
	}

	/// <summary>
	/// Verifies that a commit comment is refused before anything is written, whatever it says: the comment syntax of the commit is not verified against a device.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAComment_ThrowsArgumentExceptionWithoutWriting()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => session.CommitAsync("Nightly change", Ct));

		// Assert
		Assert.Equal("comment", exception.ParamName);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a commit comment of the configuration options is refused before the lines are staged.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommitComment_ThrowsDeviceUnsupportedExceptionBeforeWriting()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => session.SendConfigAsync([LINE_ONE], new ConfigOptions { CommitAfter = true, CommitComment = "Nightly change" }, Ct));

		// Assert
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies the commit model the driver advertises, and why it is advertised: the candidate is the device's private one, kept across sessions, which the driver itself discards.
	/// </summary>
	[Fact]
	public void Driver_CommitModel_IsAPrivateCandidateTheDriverDiscards()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("nokia_srl");

		// Act & Assert
		Assert.True(driver.SupportsCommit);
		Assert.True(driver.RequiresCommitToPersist);
		Assert.True(driver.DiscardsUncommittedOnExit);
		Assert.False(driver.SupportsCandidateDiscard);
		Assert.False(driver.SupportsEnableMode);
		Assert.Equal("save startup", driver.Platform.Save!.Command);
		Assert.Equal("quit", driver.Platform.Terminal.LogoutCommand);
	}

	/// <summary>
	/// Verifies that a one-shot send without a commit, and a commit-only call, are refused by the persistence rule: both would lose the lines, or commit nothing.
	/// </summary>
	[Fact]
	public void ThrowIfConfigWouldNotPersist_WithoutCommitAndCommitOnly_AreRefused()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("nokia_srl");

		// Act & Assert
		DeviceConfigException lost = Assert.Throws<DeviceConfigException>(() => driver.ThrowIfConfigWouldNotPersist("nokia_srl", [LINE_ONE], new ConfigOptions()));
		Assert.Contains("CommitAfter", lost.Message, StringComparison.Ordinal);
		Assert.Throws<DeviceUnsupportedException>(() => driver.ThrowIfConfigWouldNotPersist("nokia_srl", [], new ConfigOptions { CommitAfter = true }));
		driver.ThrowIfConfigWouldNotPersist("nokia_srl", [LINE_ONE], new ConfigOptions { CommitAfter = true });
		driver.ThrowIfConfigWouldNotPersist("nokia_srl", [LINE_ONE], new ConfigOptions { CommitAfter = true, SaveAfter = true });
	}

	#endregion

	#region Save and retrieval

	/// <summary>
	/// Verifies that saving sends <c>save startup</c> from running mode, reads the device's confirmation, and does not change the mode.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_FromRunningMode_SendsSaveStartup()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Equal(["\n", "save startup\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("Saved current running configuration", output, StringComparison.Ordinal);
		Assert.Equal(1, device.SaveCount);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that the captured reply of <c>save startup</c> is accepted as it is.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithTheCapturedReply_Succeeds()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		transport.On("save startup\n", NokiaSrlCaptures.SaveStartup);

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Contains("/etc/opt/srlinux/config.json", output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a save whose output lacks the device's confirmation raises a configuration exception that carries the device output but not in its message.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WhenTheDeviceDoesNotConfirm_ThrowsDeviceConfigException()
	{
		// Arrange
		NokiaSrlScript device = new() { FailSave = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal("save startup", exception.Command);
		Assert.Contains("Failed to write", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("Failed to write", exception.Message, StringComparison.Ordinal);
		Assert.Equal(0, device.SaveCount);
	}

	/// <summary>
	/// Verifies that commit and save requested together commit first, leave the candidate, and then save.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfterAndSaveAfter_CommitsThenSaves()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync([LINE_ONE], new ConfigOptions { CommitAfter = true, SaveAfter = true }, Ct);

		// Assert
		List<string> writes = [.. transport.Writes];
		Assert.True(result.Committed);
		Assert.True(result.Saved);
		Assert.Equal([LINE_ONE], device.Running);
		Assert.Equal(1, device.SaveCount);
		Assert.False(device.InConfig);
		Assert.True(writes.IndexOf("commit stay\n") < writes.IndexOf("enter running\n"));
		Assert.True(writes.IndexOf("enter running\n") < writes.IndexOf("save startup\n"));
	}

	/// <summary>
	/// Verifies that only the running configuration can be retrieved, with <c>info from running /</c>, and that its leading comment line is not mistaken for an error.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithRunningAndStartup_SupportsOnlyRunning()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.ShowOutputs["info from running /"] = [.. NokiaSrlCaptures.InfoRunningSecretShapes];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		string running = await session.GetConfigAsync(ConfigSource.Running, Ct);
		Task<string> startup = session.GetConfigAsync(ConfigSource.Startup, Ct);

		// Assert
		Assert.Equal(string.Join('\n', NokiaSrlCaptures.InfoRunningSecretShapes), running);
		Assert.StartsWith("    !!! ACL rules", running, StringComparison.Ordinal);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => startup);
	}

	/// <summary>
	/// Verifies that a parse error is refused as a configuration instead of being stored as one.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WhenTheDeviceReportsAParseError_ThrowsDeviceConfigException()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		transport.On("info from running /\n", NokiaSrlCaptures.SetParsingError.Replace("set / bogus-path foo", "info from running /", StringComparison.Ordinal));

		// Act & Assert
		await Assert.ThrowsAsync<DeviceConfigException>(() => session.GetConfigAsync(ConfigSource.Running, Ct));
	}

	#endregion

	#region Error pattern

	/// <summary>
	/// Verifies that the default error pattern matches the error texts captured from the device, and no success text.
	/// </summary>
	/// <param name="text">The line of device output.</param>
	/// <param name="matches">Whether the pattern matches it.</param>
	[Theory]
	[InlineData("Parsing error: Unknown token 'bogus-path'. Options are ['!!', '!!!', '#', '>']", true)]
	[InlineData("Parsing error: Unknown token 'frobnicate'. Options are ['!', '#', '..', '/']", true)]
	[InlineData("Error: Commit failed", true)]
	[InlineData("Error in /network-instance[name=default]/interface[name=ethernet-1/1.0]:", true)]
	[InlineData("  Parsing error: Unknown token 'x'", true)]
	[InlineData("All changes have been committed. Starting new transaction.", false)]
	[InlineData("Nothing to commit. Starting new transaction.", false)]
	[InlineData("All changes have been discarded. Starting new transaction.", false)]
	[InlineData("Candidate 'private-admin' is not empty", false)]
	[InlineData("    description \"Parsing error: shown in a description\"", false)]
	[InlineData("ethernet-1/1 is down, reason port-admin-disabled", false)]
	public void DefaultErrorPattern_WithCapturedText_MatchesOnlyErrors(string text, bool matches)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("nokia_srl");

		// Act
		bool matched = Regex.IsMatch(text, driver.DefaultErrorPattern, RegexOptions.Multiline | RegexOptions.CultureInvariant);

		// Assert
		Assert.Equal(matches, matched);
	}

	#endregion

	#region Cleanup

	/// <summary>
	/// Verifies that disposing right after the open, whose last prompt still shows the running mode, logs out with <c>quit</c> at once: the mode is known, so no Enter
	/// asks for it first.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InRunningMode_WritesQuitAtOnce()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["quit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that disposing in configuration mode with uncommitted changes discards them (<c>discard stay</c>), leaves the candidate, and logs out.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InConfigModeWithUncommittedChanges_DiscardsThemAndLogsOut()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		await session.SendConfigAsync([LINE_ONE], null, Ct);
		int writesBeforeDispose = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "discard stay\n", "enter running\n", "quit\n"], transport.Writes.Skip(writesBeforeDispose));
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
		Assert.True(device.LoggedOut);
	}

	#endregion

	#region Template platform

	/// <summary>
	/// Verifies that the parser platform of every SR Linux device type is the device type without the transport suffix (no template exists, so parsing reports it).
	/// </summary>
	[Theory]
	[InlineData("nokia_srl", "nokia_srl")]
	public void GetTemplatePlatform_WithNokiaSrlDeviceType_ReturnsTheDeviceTypeWithoutTransportSuffix(string deviceType, string expected)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		string platform = driver.GetTemplatePlatform(deviceType);

		// Assert
		Assert.Equal(expected, platform);
	}

	#endregion
}

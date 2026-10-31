// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Scripted-transcript tests of the <c>cisco_xr</c> driver and its commit model.
/// </summary>
/// <remarks>
/// The expected write sequences are the product's own requirements for session setup, configuration, commit, and logout; the vendor documents name the commands, not their order.
/// The tests that read the driver, the base prompt, the mode check or the save entry point of the session are in the test project of the core.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoXrSessionTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies that a session over Telnet writes the Enter key of the platform, a line feed, like the SSH form; the Telnet transport turns it into a carriage return and a line feed on the wire.
	/// </summary>
	[Fact]
	public async Task OpenAsync_CiscoXrTelnet_WritesTheEnterOfThePlatform()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		Assert.Equal(["\n", "terminal width 511\n", "terminal length 0\n", "\n"], transport.Writes);
	}

	/// <summary>
	/// Verifies that command output comes back without the trailing prompt.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ShowCommand_ReturnsOutputWithoutPrompt()
	{
		// Arrange
		XrScript device = new("router");
		device.ShowOutputs["show version"] = ["Cisco IOS XR Software, Version 7.5.2", "router uptime is 3 days"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal(["\n", "show version\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("Cisco IOS XR Software, Version 7.5.2\nrouter uptime is 3 days", result.Output);
		Assert.Equal("RP/0/RP0/CPU0:router#", result.Prompt);
	}

	#endregion

	#region Configuration mode

	/// <summary>
	/// Verifies that leaving configuration mode with uncommitted changes answers <c>no</c> and discards them.
	/// </summary>
	[Fact]
	public async Task ExitConfigModeAsync_WithUncommittedChanges_AnswersNoAndDiscardsThem()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		await session.SendConfigAsync(["interface GigabitEthernet0/0/0/0", "description uplink"], new ConfigOptions { ExitConfigMode = false }, Ct);
		int writesBeforeExit = transport.Writes.Count;

		// Act
		string output = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.Equal(["\n", "end\n", "no\n", "\n"], transport.Writes.Skip(writesBeforeExit));
		Assert.False(string.IsNullOrWhiteSpace(output));
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that entering configuration mode fails with a mode exception when the device rejects the command.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WhenTheDeviceStaysInExecMode_ThrowsDeviceModeException()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => session.EnterConfigModeAsync("configure bogus", Ct));

		// Assert
		Assert.Equal(DeviceModeKind.Config, exception.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
	}

	#endregion

	#region Sending configuration lines

	/// <summary>
	/// Verifies that, unlike the generic default, a configuration set does not leave configuration mode when nothing was
	/// committed (leaving would discard the candidate).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithoutCommit_StaysInConfigModeWithTheCandidate()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["interface GigabitEthernet0/0/0/0", "description uplink"], null, Ct);

		// Assert
		Assert.Equal(
			["\n", "configure terminal\n", "\n", "interface GigabitEthernet0/0/0/0\n", "description uplink\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.InConfig);
		Assert.Equal(["interface GigabitEthernet0/0/0/0", "description uplink"], device.Candidate);
		Assert.Empty(device.Running);
		Assert.False(result.Committed);
	}

	/// <summary>
	/// Verifies the exact writes of a configuration set with commit: enter, lines, commit, then leave configuration mode.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommitAfter_CommitsThenLeavesConfigMode()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["interface GigabitEthernet0/0/0/0", "description uplink"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.Equal(
			["\n", "configure terminal\n", "\n", "interface GigabitEthernet0/0/0/0\n", "description uplink\n", "\n", "commit\n", "\n", "end\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.True(result.Committed);
		Assert.Equal(["commit"], device.Commits);
		Assert.Equal(["interface GigabitEthernet0/0/0/0", "description uplink"], device.Running);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that the commit comment of the configuration options becomes <c>commit comment</c>.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithCommitComment_SendsCommitComment()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		await session.SendConfigAsync(["description uplink"], new ConfigOptions { CommitAfter = true, CommitComment = "Nightly change" }, Ct);

		// Assert
		Assert.Contains("commit comment Nightly change\n", transport.Writes);
		Assert.Equal(["commit comment Nightly change"], device.Commits);
	}

	/// <summary>
	/// Verifies that a rejected line with commit requested leaves configuration mode, which discards the partial candidate.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenErrorPatternMatchesWithCommit_DiscardsThePartialCandidate()
	{
		// Arrange
		XrScript device = new("router");
		device.RejectedConfig.Add("bogus command");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		ConfigOptions options = new() { CommitAfter = true, ErrorPattern = "% Invalid input" };

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["interface GigabitEthernet0/0/0/0", "bogus command", "description never sent"], options, Ct));

		// Assert
		Assert.Equal("bogus command", exception.Command);
		Assert.Equal("% Invalid input", exception.MatchedError);
		Assert.DoesNotContain("bogus command", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("description never sent\n", transport.Writes);
		Assert.Empty(device.Commits);
		Assert.Empty(device.Candidate);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that without commit a rejected line leaves the session in configuration mode, because leaving it would
	/// discard the candidate.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenErrorPatternMatchesWithoutCommit_StaysInConfigMode()
	{
		// Arrange
		XrScript device = new("router");
		device.RejectedConfig.Add("bogus command");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		ConfigOptions options = new() { ErrorPattern = "% Invalid input" };

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["description before", "bogus command"], options, Ct));

		// Assert
		Assert.Equal("bogus command", exception.Command);
		Assert.True(device.InConfig);
		Assert.Equal(["description before"], device.Candidate);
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
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["hostname edge01"], new ConfigOptions { SaveAfter = true, CommitAfter = commit }, Ct));

		// Assert
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.EndsWith("Remove SaveAfter and commit the change (CommitAfter).", refusal.Message, StringComparison.Ordinal);
		Assert.True(session.IsShellStateKnown);
	}

	#endregion

	#region Commit

	/// <summary>
	/// Verifies that committing from exec mode enters configuration mode first and sends a plain <c>commit</c>.
	/// </summary>
	[Fact]
	public async Task CommitAsync_FromExecMode_EntersConfigModeThenCommits()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Equal(["\n", "configure terminal\n", "\n", "commit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.EndsWith("(config)#", output, StringComparison.Ordinal);
		Assert.Equal(["commit"], device.Commits);
		Assert.True(device.InConfig);
	}

	/// <summary>
	/// Verifies that the comment of <see cref="DeviceSession.CommitAsync"/> becomes <c>commit comment</c>.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithComment_SendsCommitComment()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		await session.CommitAsync("Nightly change", Ct);

		// Assert
		Assert.Equal(["commit comment Nightly change"], device.Commits);
	}

	/// <summary>
	/// Verifies every command combination the commit builds, and that replace is answered with <c>yes</c>.
	/// </summary>
	[Theory]
	[InlineData(null, null, null, false, "commit")]
	[InlineData(null, "c1", null, false, "commit comment c1")]
	[InlineData("nightly", null, null, false, "commit label nightly")]
	[InlineData(null, null, 60, false, "commit confirmed 60")]
	[InlineData("nightly", "c1", null, false, "commit label nightly comment c1")]
	[InlineData("nightly", null, 60, false, "commit label nightly confirmed 60")]
	[InlineData(null, null, null, true, "commit replace")]
	[InlineData("nightly", null, null, true, "commit replace label nightly")]
	[InlineData(null, "c1", null, true, "commit replace comment c1")]
	[InlineData(null, null, 60, true, "commit replace confirmed 60")]
	[InlineData("nightly", "c1", null, true, "commit replace label nightly comment c1")]
	[InlineData("nightly", null, 60, true, "commit replace label nightly confirmed 60")]
	[InlineData(null, "c1", 60, false, "commit confirmed 60 comment c1")]
	[InlineData("nightly", "c1", 60, true, "commit replace label nightly confirmed 60 comment c1")]
	public async Task CommitAsync_WithOptions_BuildsTheCommitLine(string? label, string? comment, int? confirmDelay, bool replace, string expected)
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));
		CiscoXrCommitOptions options = new() { Label = label, Comment = comment, ConfirmDelay = confirmDelay, Replace = replace };

		// Act
		await driver.CommitAsync(session, options, Ct);

		// Assert
		Assert.Equal([expected], device.Commits);
		Assert.Equal(replace, transport.Writes.Contains("yes\n"));
		Assert.DoesNotContain("y\n", transport.Writes);
	}

	/// <summary>
	/// Verifies that the confirmation for a large configuration is answered with <c>y</c>.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDeviceAsksForConfirmation_AnswersY()
	{
		// Arrange
		XrScript device = new("router") { RequireLargeConfigConfirmation = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		string output = await session.CommitAsync(null, Ct);

		// Assert
		Assert.Equal(["\n", "configure terminal\n", "\n", "commit\n", "y\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("This could be a few minutes", output, StringComparison.Ordinal);
		Assert.Equal(["commit"], device.Commits);
	}

	/// <summary>
	/// Verifies that commits from other sessions abort the commit with <c>n</c> and raise a configuration exception.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenOtherSessionsCommitted_AbortsWithNAndThrows()
	{
		// Arrange
		XrScript device = new("router") { OtherCommitsOccurred = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		await session.SendConfigAsync(["description uplink"], null, Ct);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Contains("n\n", transport.Writes);
		Assert.Equal("commit", exception.Command);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.False(string.IsNullOrWhiteSpace(exception.Output));
		AssertMessageHoldsNoLineOf(exception.Message, exception.Output);
		Assert.Empty(device.Commits);
		Assert.Equal(["description uplink"], device.Candidate);
	}

	/// <summary>
	/// Verifies that a failed commit raises a configuration exception that carries the device output but not in its message.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDeviceReportsFailure_ThrowsDeviceConfigException()
	{
		// Arrange
		XrScript device = new("router") { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal("Failed to", exception.MatchedError);
		Assert.False(string.IsNullOrWhiteSpace(exception.Output));
		AssertMessageHoldsNoLineOf(exception.Message, exception.Output);
	}

	/// <summary>
	/// Verifies that a commit line the device answers with the parser's invalid-input error is a failed commit, not a success: nothing is committed, and
	/// the exception carries a fixed marker (not device text) and the output.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheDeviceAnswersInvalidInput_ThrowsDeviceConfigException()
	{
		// Arrange
		XrScript device = new("router") { RejectCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("% Invalid input", exception.MatchedError);
		Assert.Equal("commit", exception.Command);
		Assert.Contains("Invalid input detected", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("Invalid input", exception.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a send with <see cref="ConfigOptions.CommitAfter"/> does not report <see cref="ConfigResult.Committed"/> for a commit line the device
	/// refused: the send throws.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheCommitLineIsRefusedAsInvalidInput_Throws()
	{
		// Arrange
		XrScript device = new("router") { RejectCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["description uplink"], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal("% Invalid input", exception.MatchedError);
		Assert.Empty(device.Commits);
		Assert.Empty(device.Running);
	}

	/// <summary>
	/// Verifies that the error replies of the commit dialog that start with an error word are failures too, keyed on the start of a reply line.
	/// </summary>
	/// <param name="reply">The device's reply to the commit line, before the prompt.</param>
	/// <param name="expectedMarker">The fixed marker of the exception.</param>
	[Theory]
	[InlineData("ERROR: the commit could not be processed\r\n", "ERROR")]
	[InlineData("  ERROR the configuration is locked\r\n", "ERROR")]
	[InlineData("% Invalid input detected at '^' marker.\r\n", "% Invalid input")]
	public async Task CommitAsync_WhenTheReplyReadsAsAnError_ThrowsWithAFixedMarker(string reply, string expectedMarker)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		transport.On("commit\n", "commit\r\n" + reply + "RP/0/RP0/CPU0:router(config)#");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal(expectedMarker, exception.MatchedError);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.DoesNotContain(reply.Trim(), exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a reply that says a part of the commit failed is a rejected commit that names a marker: the failure kind is the rejection, it is not retriable, and the message holds no device text.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WhenTheReplyReportsAFailedItem_IsAConfigRejectionWithAMarker()
	{
		// Arrange
		const string REPLY = "% Failed to commit one or more configuration items\r\n";
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		transport.On("commit\n", "commit\r\n" + REPLY + "RP/0/RP0/CPU0:router(config)#");

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("Failed to", exception.MatchedError);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.DoesNotContain(REPLY.Trim(), exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that only the device's replies are searched: a comment that contains the error words (echoed with the commit line) is not a failure.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithErrorWordsInTheComment_IsNotAFailure()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		await session.CommitAsync("ERROR Failed to fix % Invalid input", Ct);

		// Assert
		Assert.Equal(["commit comment ERROR Failed to fix % Invalid input"], device.Commits);
	}

	/// <summary>
	/// Verifies that a label with a second word is refused before anything is sent: XR reads the label as one word, so the rest of the line would be parsed
	/// as another keyword.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithAMultiWordLabel_ThrowsArgumentExceptionWithoutWriting()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => driver.CommitAsync(session, new CiscoXrCommitOptions { Label = "nightly run" }, Ct));

		// Assert
		Assert.Equal("options", exception.ParamName);
		Assert.DoesNotContain("nightly", exception.Message, StringComparison.Ordinal);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a one-word label is sent.
	/// </summary>
	[Fact]
	public async Task CommitAsync_WithASingleWordLabel_SendsIt()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));

		// Act
		await driver.CommitAsync(session, new CiscoXrCommitOptions { Label = "nightly-run" }, Ct);

		// Assert
		Assert.Equal(["commit label nightly-run"], device.Commits);
	}

	/// <summary>
	/// Verifies that unsupported delays, question marks and control characters are rejected before anything is sent.
	/// </summary>
	[Theory]
	[InlineData(null, "why?", null)]
	[InlineData(null, "why?", 60)]
	[InlineData("nt?", null, null)]
	[InlineData(null, null, 0)]
	[InlineData(null, null, -5)]
	[InlineData(null, "line one\nline two", null)]
	[InlineData("bad\rlabel", null, null)]
	[InlineData("two words", null, null)]
	public async Task CommitAsync_WithInvalidOptions_ThrowsArgumentExceptionWithoutWriting(string? label, string? comment, int? confirmDelay)
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		CiscoXrDriver driver = Assert.IsType<CiscoXrDriver>(AllDrivers.Registry.Resolve("cisco_xr"));
		CiscoXrCommitOptions options = new() { Label = label, Comment = comment, ConfirmDelay = confirmDelay };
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
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		Task<string> commit = session.CommitAsync("ok\nno commit", Ct);

		// Assert
		await Assert.ThrowsAsync<ArgumentException>(() => commit);
		Assert.DoesNotContain(transport.Writes, write => write.Contains("no commit", StringComparison.Ordinal));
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
		XrScript device = new("router");
		device.ShowOutputs["show running-config"] = ["hostname router"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);

		// Act
		string running = await session.GetConfigAsync(ConfigSource.Running, Ct);
		Task<string> startup = session.GetConfigAsync(ConfigSource.Startup, Ct);

		// Assert
		Assert.Equal("hostname router", running);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => startup);
	}

	#endregion

	#region Cleanup

	/// <summary>
	/// Verifies that disposing right after the open, whose last prompt still shows the exec mode, logs out with <c>exit</c> at once: the mode is known, so no Enter
	/// asks for it first.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InExecMode_WritesExitAtOnce()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["exit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that disposing in configuration mode with uncommitted changes discards them and logs out.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InConfigModeWithUncommittedChanges_DiscardsThemAndLogsOut()
	{
		// Arrange
		XrScript device = new("router");
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_xr", transport, _time);
		await session.SendConfigAsync(["description uplink"], null, Ct);
		int writesBeforeDispose = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "\n", "end\n", "no\n", "\n", "exit\n"], transport.Writes.Skip(writesBeforeDispose));
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
		Assert.True(device.LoggedOut);
	}

	#endregion

	#region Commit model

	/// <summary>
	/// Verifies that the commit model is advertised, so the engine and callers can guard against uncommitted candidates.
	/// </summary>
	[Fact]
	public void Driver_CommitModel_RequiresCommitToPersist()
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("cisco_xr");

		// Act & Assert
		Assert.True(driver.RequiresCommitToPersist);
		Assert.True(driver.SupportsCommit);
	}

	#endregion

	#region Template platform

	/// <summary>
	/// Verifies that the parser platform of every IOS XR device type is <c>cisco_xr</c>.
	/// </summary>
	[Theory]
	[InlineData("cisco_xr")]
	public void GetTemplatePlatform_WithXrDeviceType_ReturnsCiscoXr(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		string platform = driver.GetTemplatePlatform(deviceType);

		// Assert
		Assert.Equal("cisco_xr", platform);
	}

	#endregion

	// The text the device printed, line by line, never reaches the fixed message of the exception. Short lines (the echo of a command, a prompt) are skipped: a fixed sentence may share a word with them.
	private static void AssertMessageHoldsNoLineOf(string message, string deviceText)
	{
		string[] lines = deviceText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		Assert.Contains(lines, static line => line.Length >= 12);
		foreach (string line in lines.Where(static line => line.Length >= 12))
		{
			Assert.DoesNotContain(line, message, StringComparison.Ordinal);
		}
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// Scripted-transcript tests of the Huawei VRP drivers over SSH and Telnet (<c>huawei</c>, <c>huawei_vrp</c>, and <c>huawei_vrpv8</c>) that read nothing of the internals of the core: the session preparation, the user and system view, the
/// sending of configuration lines, the save, the VRPv8 commit, the cleanup, and the template platform.
/// </summary>
/// <remarks>
/// The expected write sequences are the commands of the Huawei CLI for session preparation, the base prompt, configuration mode, mode checks, save, and cleanup, the answers to the login questions over
/// SSH, the VRPv8 commit, and a configuration set. The login over Telnet is tested in the Telnet login test classes. The tests that read the driver or the base prompt that the session found, or the privileged,
/// configuration-mode and save entry points of the session, are in the test project of the core.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class HuaweiSessionTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies that command output comes back without the trailing prompt.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_DisplayCommand_ReturnsOutputWithoutPrompt()
	{
		// Arrange
		HuaweiScript device = new();
		device.ShowOutputs["display version"] = ["Huawei Versatile Routing Platform Software", "VRP (R) software, Version 5.170"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("display version", null, Ct);

		// Assert
		Assert.Equal(["\n", "display version\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("Huawei Versatile Routing Platform Software\nVRP (R) software, Version 5.170", result.Output);
		Assert.Equal("<HUAWEI>", result.Prompt);
	}

	#endregion

	#region Sending configuration lines

	/// <summary>
	/// Verifies the exact writes of a configuration set: enter system view, lines, then <c>return</c>.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithLines_EntersSystemViewAndReturns()
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["interface GigabitEthernet0/0/1", "description uplink"], null, Ct);

		// Assert
		Assert.Equal(
			["\n", "system-view\n", "\n", "interface GigabitEthernet0/0/1\n", "description uplink\n", "\n", "return\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(["interface GigabitEthernet0/0/1", "description uplink"], device.AppliedConfig);
		Assert.False(result.Committed);
		Assert.False(device.InSystemView);
	}

	/// <summary>
	/// Verifies that a rejected line stops the send, leaves system view, and reports the line without echoing it in the
	/// message.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenErrorPatternMatches_ThrowsAndLeavesSystemView()
	{
		// Arrange
		HuaweiScript device = new();
		device.RejectedConfig.Add("bogus command");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		ConfigOptions options = new() { ErrorPattern = "Unrecognized command" };

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["description before", "bogus command", "description never sent"], options, Ct));

		// Assert
		Assert.Equal("bogus command", exception.Command);
		Assert.Equal("Unrecognized command", exception.MatchedError);
		Assert.DoesNotContain("bogus", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("description never sent\n", transport.Writes);
		Assert.False(device.InSystemView);
	}

	#endregion

	#region Save

	/// <summary>
	/// Verifies that the save after a configuration set is done by the engine (<c>SaveAfter</c>) once, after leaving system view.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithSaveAfter_SavesOnceAfterLeavingSystemView()
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["description uplink"], new ConfigOptions { SaveAfter = true }, Ct);

		// Assert
		Assert.Equal(
			["\n", "system-view\n", "\n", "description uplink\n", "\n", "return\n", "\n", "save\n", "y\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.True(result.Saved);
		Assert.Equal(1, device.SaveCount);
	}

	/// <summary>
	/// Verifies that both configurations can be retrieved with the VRP display commands.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithRunningAndStartup_UsesTheDisplayCommands()
	{
		// Arrange
		HuaweiScript device = new();
		device.ShowOutputs["display current-configuration"] = ["!Software Version V200R010C00", "#", "sysname HUAWEI", "#", "return"];
		device.ShowOutputs["display saved-configuration"] = ["#", "sysname SAVED", "#", "return"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);

		// Act
		string running = await session.GetConfigAsync(ConfigSource.Running, Ct);
		string startup = await session.GetConfigAsync(ConfigSource.Startup, Ct);

		// Assert
		Assert.Equal("!Software Version V200R010C00\n#\nsysname HUAWEI\n#\nreturn", running);
		Assert.Equal("#\nsysname SAVED\n#\nreturn", startup);
	}

	#endregion

	#region Pager erase

	/// <summary>
	/// Verifies that the bytes with which VRP rubs out its pager line, cursor left, blanks and cursor left again, leave no escape sequence behind; the blanks stay in front of the text that follows.
	/// </summary>
	/// <param name="width">The columns the erase moves and blanks: 16 on VRP 8, 42 on VRP 5.</param>
	[Theory]
	[InlineData(16)]
	[InlineData(42)]
	public async Task SendCommandAsync_WithThePagerEraseBytes_RemovesTheEscapeSequences(int width)
	{
		// Arrange
		string erase = string.Create(CultureInfo.InvariantCulture, $"\u001b[{width}D{new string(' ', width)}\u001b[{width}D");
		HuaweiScript device = new();
		device.ShowOutputs["display clock"] = ["first line", "  ---- More ----" + erase + "second line"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync("display clock", null, Ct);

		// Assert
		Assert.Equal("first line\n  ---- More ----" + new string(' ', width) + "second line", result.Output);
	}

	#endregion

	#region VRPv8 commit

	/// <summary>
	/// Verifies that the VRPv8 driver does not leave system view after a configuration set without commit (the candidate
	/// would be lost), even though the configuration options ask to exit.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnVrpv8WithoutCommit_StaysInSystemViewWithTheCandidate()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["interface GigabitEthernet0/0/1", "description uplink"], null, Ct);

		// Assert
		Assert.Equal(
			["\n", "system-view\n", "\n", "interface GigabitEthernet0/0/1\n", "description uplink\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.InSystemView);
		Assert.Equal(["interface GigabitEthernet0/0/1", "description uplink"], device.Candidate);
		Assert.Empty(device.Running);
		Assert.False(result.Committed);
	}

	/// <summary>
	/// Verifies the exact writes of a VRPv8 configuration set with commit: enter, lines, commit, leave system view.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnVrpv8WithCommitAfter_CommitsThenReturns()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ConfigResult result = await session.SendConfigAsync(["interface GigabitEthernet0/0/1", "description uplink"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.Equal(
			["\n", "system-view\n", "\n", "interface GigabitEthernet0/0/1\n", "description uplink\n", "\n", "commit\n", "\n", "return\n", "\n", "\n"],
			transport.Writes.Skip(writesAfterOpen));
		Assert.True(result.Committed);
		Assert.Equal(["commit"], device.Commits);
		Assert.Equal(["interface GigabitEthernet0/0/1", "description uplink"], device.Running);
		Assert.Empty(device.Candidate);
		Assert.False(device.InSystemView);
	}

	/// <summary>
	/// Verifies that the commit comment is quoted.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnVrpv8WithComment_SendsQuotedComment()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.CommitAsync("Nightly change", Ct);

		// Assert
		Assert.Equal(["\n", "system-view\n", "\n", "commit description \"Nightly change\"\n", "\n", "return\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(["commit description \"Nightly change\""], device.Commits);
	}

	/// <summary>
	/// Verifies that a <c>]</c> inside the comment (a ticket reference) does not end the read at the command echo.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnVrpv8WithBracketInComment_ReadsThroughToThePrompt()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		await session.SendConfigAsync(["description uplink"], null, Ct);

		// Act
		await session.CommitAsync("[JIRA-1] upgrade", Ct);

		// Assert
		Assert.Equal(["commit description \"[JIRA-1] upgrade\""], device.Commits);
		Assert.Equal(["description uplink"], device.Running);
		Assert.False(device.InSystemView);
	}

	/// <summary>
	/// Verifies that a failed commit raises a configuration exception that carries the device output but not in its
	/// message.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnVrpv8WhenTheDeviceReportsFailure_ThrowsDeviceConfigException()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true) { FailCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("commit", exception.Command);
		Assert.Equal(NetTillerFailureKind.ConfigRejected, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
		Assert.False(string.IsNullOrEmpty(exception.MatchedError));
		Assert.Contains(exception.MatchedError, exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain(exception.MatchedError, exception.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that leaving the system view with uncommitted lines, here after a rejected line, answers the question of <c>return</c> with <c>N</c> in either wording: the user view comes back and nothing is committed.
	/// </summary>
	/// <param name="shortQuestion">Whether the device asks in the wording of the NE series.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task SendConfigAsync_OnVrpv8WhenALineIsRejected_DeclinesTheExitQuestion(bool shortQuestion)
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true) { ShortExitQuestion = shortQuestion };
		_ = device.RejectedConfig.Add("bogus");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["description uplink", "bogus"], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal(["return\n", "N\n"], transport.Writes.Skip(writesAfterOpen).SkipWhile(static write => write != "return\n").Take(2));
		Assert.False(device.InSystemView);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Running);
	}

	/// <summary>
	/// Verifies that closing a session with uncommitted lines answers the question of <c>return</c> with <c>N</c> and then logs out.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_OnVrpv8WithUncommittedLines_DeclinesTheExitQuestionAndLogsOut()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		_ = await session.SendConfigAsync(["description uplink"], null, Ct);

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Contains("N\n", transport.Writes);
		Assert.True(device.LoggedOut);
		Assert.Empty(device.Running);
	}

	/// <summary>
	/// Verifies that a commit line the device takes without committing fails the commit, because <c>return</c> still asks about the lines, and that they are dropped.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnVrpv8WhenTheLinesStayUncommitted_ThrowsDeviceConfigException()
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true) { IgnoreCommits = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		_ = await session.SendConfigAsync(["description uplink"], null, Ct);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => session.CommitAsync(null, Ct));

		// Assert
		Assert.Equal("Uncommitted configurations found", exception.MatchedError);
		Assert.False(device.InSystemView);
		Assert.Empty(device.Running);
	}

	/// <summary>
	/// Verifies that a comment with a forbidden character is rejected before anything is sent.
	/// </summary>
	[Theory]
	[InlineData("say \"hi\"")]
	[InlineData("trailing backslash\\")]
	[InlineData("line one\nline two")]
	[InlineData("bad\rcomment")]
	public async Task CommitAsync_OnVrpv8WithInvalidComment_ThrowsArgumentExceptionWithoutWriting(string comment)
	{
		// Arrange
		HuaweiScript device = new(vrpv8: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("huawei_vrpv8", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => session.CommitAsync(comment, Ct));

		// Assert
		Assert.Equal("comment", exception.ParamName);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that the VRPv8 commit model is advertised and the plain driver has none.
	/// </summary>
	[Theory]
	[InlineData("huawei_vrpv8", true)]
	[InlineData("huawei", false)]
	[InlineData("huawei_vrp", false)]
	public void Driver_CommitModel_MatchesTheVrpGeneration(string deviceType, bool commitModel)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act & Assert
		Assert.Equal(commitModel, driver.RequiresCommitToPersist);
		Assert.Equal(commitModel, driver.SupportsCommit);
		Assert.False(driver.SupportsEnableMode);
	}

	#endregion

	#region Cleanup

	/// <summary>
	/// Verifies that disposing right after the open, whose last prompt still shows the user view, logs out with <c>quit</c> at once: the mode is known, so no Enter
	/// asks for it first.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InUserView_WritesQuitAtOnce()
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["quit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that disposing in system view returns to user view and then logs out with <c>quit</c>.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_InSystemView_ReturnsThenQuits()
	{
		// Arrange
		HuaweiScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time);
		await session.EnterConfigModeAsync(null, Ct);
		int writesBeforeDispose = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["\n", "return\n", "quit\n"], transport.Writes.Skip(writesBeforeDispose));
		Assert.True(device.LoggedOut);
	}

	#endregion

	#region Template platform

	/// <summary>
	/// Verifies that the parser platform of every Huawei VRP device type is <c>huawei_vrp</c> (the plain <c>huawei</c> types
	/// included), which the index matches by prefix for <c>huawei_vrpv8</c> as well.
	/// </summary>
	[Theory]
	[InlineData("huawei", "huawei_vrp")]
	[InlineData("huawei_vrp", "huawei_vrp")]
	[InlineData("huawei_vrpv8", "huawei_vrpv8")]
	public void GetTemplatePlatform_WithHuaweiDeviceType_ReturnsTheVrpPlatform(string deviceType, string expected)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		string platform = driver.GetTemplatePlatform(deviceType);

		// Assert
		Assert.Equal(expected, platform);
	}

	#endregion

	/// <summary>
	/// Verifies that a Telnet session writes the Enter key of the platform, a line feed, where the SSH form does; the Telnet transport turns it into a carriage return and a line feed on the wire.
	/// </summary>
	[Fact]
	public async Task OpenAsync_HuaweiTelnet_WritesTheEnterOfThePlatform()
	{
		// Arrange
		HuaweiScript device = new(telnetLogin: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert: the user name, the password, the nudge that follows the password and the prompt search all use the Enter key of the platform.
		Assert.Equal(["netops\n", TestSessions.PASSWORD + "\n", "\n", "\n", "screen-length 0 temporary\n"], transport.Writes);
	}

	/// <summary>
	/// Verifies that a Telnet session does not run the SSH login handler of the driver: the Telnet login is the dialogue the description gives.
	/// </summary>
	[Fact]
	public async Task OpenAsync_HuaweiTelnet_DoesNotRunTheSshLoginHandler()
	{
		// Arrange
		HuaweiScript device = new(telnetLogin: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		ManualTimeProvider startTime = _time;
		TimeSpan before = startTime.Elapsed;

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("huawei", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		Assert.DoesNotContain(transport.Writes, write => write.StartsWith('N') || write.StartsWith('Y'));
		Assert.True(_time.Elapsed - before < TimeSpan.FromSeconds(5));
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// Scripted-transcript tests of the <c>fortinet</c> driver: virtual domain handling, the console output mode, and the absence of
/// enable and configuration modes.
/// </summary>
/// <remarks>
/// The expected write sequences are those of the session preparation (the banner, the base prompt, the virtual domain and version probes,
/// the output mode, <c>config global</c> and the switch to standard output), of the cleanup, and of a configuration send on a platform that has
/// neither an enable mode nor a configuration mode.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class FortinetSessionTests
{
	private const string BASE_PROMPT = "FGT-01 ";

	private const string CONSOLE_AT_MORE = "show full-configuration system console\r\nconfig system console\r\n    set output more\r\nend\r\nFGT-01 # ";

	private const string VDOM_PROBE = "get system status | grep Virtual\n";

	private const string VERSION_PROBE = "get system status | grep Version\n";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies that a device that already uses standard output is left alone.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenOutputIsAlreadyStandard_DoesNotTouchTheConsoleSettings()
	{
		// Arrange
		FortinetScript device = new(outputMode: "standard");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		Assert.Equal(
			["\n", "\n", "get system status | grep Virtual\n", "get system status | grep Version\n", "show full-configuration system console\n"],
			transport.Writes);
		Assert.Equal("standard", device.OutputMode);
	}

	/// <summary>
	/// Verifies that every supported release reads the output mode from the console configuration (with a detected prompt),
	/// and never sends <c>get system console</c>.
	/// </summary>
	[Theory]
	[InlineData("v6.0.0")]
	[InlineData("v6.4.9")]
	[InlineData("v7.2.0")]
	[InlineData("v7.6.0")]
	[InlineData("v8.0.0")]
	public async Task OpenAsync_OfASupportedRelease_ReadsTheOutputModeFromTheConsoleConfiguration(string version)
	{
		// Arrange
		FortinetScript device = new(version: version);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		string[] commands = CommandsOf(transport.Writes);
		AssertProbesCome(commands);
		Assert.Equal(["show full-configuration system console\n", "config system console\n", "set output standard\n", "end\n"], commands[2..]);
		Assert.DoesNotContain("get system console\n", transport.Writes);
		Assert.Equal("standard", device.OutputMode);
	}

	/// <summary>
	/// Verifies that with virtual domains every console command runs inside a <c>config global</c> scope that is left again with <c>end</c>: the read
	/// comes first and the switch to standard output follows, and no scope or console block stays open.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithVirtualDomains_WrapsTheConsoleCommandsInConfigGlobal()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		string[] commands = CommandsOf(transport.Writes);
		AssertProbesCome(commands);
		AssertConsoleCommandsAreInsideTheGlobalScope(commands[2..]);
		AssertInOrder(commands, "show full-configuration system console\n", "config system console\n", "set output standard\n");
		Assert.Equal("standard", device.OutputMode);
		Assert.Equal("FGT-01 # ", device.Prompt);
	}

	/// <summary>
	/// Verifies that a release other than 6, 7 or 8 fails session preparation as unsupported, after the two probes and before anything is changed.
	/// </summary>
	[Theory]
	[InlineData("v4.0.1")]
	[InlineData("v5.6.13")]
	[InlineData("v9.1.0")]
	public async Task OpenAsync_WithAnUnsupportedRelease_ThrowsDeviceUnsupportedException(string version)
	{
		// Arrange
		FortinetScript device = new(version: version);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => open);
		Assert.Equal(["get system status | grep Virtual\n", "get system status | grep Version\n"], CommandsOf(transport.Writes).Where(static command => command != "exit\n"));
		Assert.Equal("more", device.OutputMode);
	}

	/// <summary>
	/// Verifies that an output mode other than <c>more</c> or <c>standard</c> fails session preparation as a failed mode change that carries no inner
	/// exception and no text of the device.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithUnknownOutputMode_ThrowsDeviceModeException()
	{
		// Arrange
		FortinetScript device = new(outputMode: "brief");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => open);
		Assert.Equal(DeviceModeKind.Unknown, exception.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Null(exception.InnerException);
		Assert.False(string.IsNullOrWhiteSpace(exception.Message));
		Assert.DoesNotContain("brief", exception.Message, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain(BASE_PROMPT, exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a device that does not answer <c>config global</c> fails with a mode exception that wraps the read timeout and carries no text of
	/// the device.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenConfigGlobalIsNotAnswered_ThrowsDeviceModeException()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On("config global\n", string.Empty);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => open);
		Assert.Equal(DeviceModeKind.Unknown, exception.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.IsType<DeviceReadTimeoutException>(exception.InnerException);
		Assert.False(string.IsNullOrWhiteSpace(exception.Message));
		Assert.DoesNotContain(BASE_PROMPT, exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that disabling paging again once the driver has read a device at standard output does nothing: the driver remembers what it read, so the second call writes nothing and returns no text, and a driver that changed nothing owes the device no
	/// restore. The call runs through the context of an open session, with a driver of its own, because the driver that the session holds is only visible to the test project of the core.
	/// </summary>
	[Fact]
	public async Task TurnPagingOffAsync_WhenOutputIsStandard_DoesNothing()
	{
		// Arrange
		FortinetScript device = new(outputMode: "standard");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		FortinetDriver driver = new();
		string first = await SessionContextBridge.RunAsync(session, (context, token) => driver.TurnPagingOffAsync(context, token), Ct);
		int writesAfterTheRead = transport.Writes.Count;

		// Act
		string output = await SessionContextBridge.RunAsync(session, (context, token) => driver.TurnPagingOffAsync(context, token), Ct);

		// Assert
		Assert.Equal(string.Empty, first);
		Assert.Equal(string.Empty, output);
		Assert.Equal(writesAfterTheRead, transport.Writes.Count);
		Assert.Equal("show full-configuration system console\n", transport.Writes[^1]);
		Assert.Equal("standard", device.OutputMode);
		Assert.False(driver.CleanupRestoresDeviceSettings);
	}

	/// <summary>
	/// Verifies that disabling paging on a device at <c>more</c> switches it to standard output with the three lines of the console block, that the driver then owes the device the restore, and that a second call does nothing: the driver remembers that
	/// its own switch left the device at standard output, so it neither reads the mode again nor writes a line. The device reports <c>more</c> to the driver of the test after the session itself already switched it, so the switch is the driver's own.
	/// </summary>
	[Fact]
	public async Task TurnPagingOffAsync_AfterItSwitchedTheOutputToStandard_DoesNothingTheSecondTime()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		_ = transport.On("show full-configuration system console\n", CONSOLE_AT_MORE);
		FortinetDriver driver = new();
		bool owedBefore = driver.CleanupRestoresDeviceSettings;
		int writesBefore = transport.Writes.Count;

		// Act
		string first = await SessionContextBridge.RunAsync(session, (context, token) => driver.TurnPagingOffAsync(context, token), Ct);
		string[] firstWrites = CommandsOf(transport.Writes.Skip(writesBefore));
		int writesAfterTheSwitch = transport.Writes.Count;
		string second = await SessionContextBridge.RunAsync(session, (context, token) => driver.TurnPagingOffAsync(context, token), Ct);

		// Assert
		Assert.False(owedBefore);
		Assert.Equal(string.Empty, first);
		Assert.Equal(["show full-configuration system console\n", "config system console\n", "set output standard\n", "end\n"], firstWrites);
		Assert.True(driver.CleanupRestoresDeviceSettings);
		Assert.Equal(string.Empty, second);
		Assert.Equal(writesAfterTheSwitch, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a device that refuses a line of the console block ends the switch with a failed mode change instead of going on as if paging were off, and that the driver does not
	/// owe the restore of a setting that was never applied: the three lines of the block are each answered with a rejection in turn.
	/// </summary>
	/// <param name="rejectedLine">The line of the block that the device rejects.</param>
	/// <param name="rejection">The text the device prints.</param>
	[Theory]
	[InlineData("config system console", "command parse error before 'console'")]
	[InlineData("set output standard", "command parse error before 'standard'")]
	[InlineData("set output standard", "Command fail. Return code -61")]
	[InlineData("end", "Command fail. Return code 1")]
	public async Task TurnPagingOffAsync_WhenTheDeviceRejectsALineOfTheConsoleBlock_ThrowsDeviceModeExceptionAndOwesNoRestore(string rejectedLine, string rejection)
	{
		// Arrange
		FortinetScript device = new(outputMode: "standard");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		_ = transport.On("show full-configuration system console\n", CONSOLE_AT_MORE);
		_ = transport.On(rejectedLine + "\n", rejectedLine + "\r\n" + rejection + "\r\nFGT-01 # ");
		FortinetDriver driver = new();

		// Act
		DeviceModeException exception = await Assert.ThrowsAsync<DeviceModeException>(() => SessionContextBridge.RunAsync(session, (context, token) => driver.TurnPagingOffAsync(context, token), Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, exception.FailureKind);
		Assert.Contains(rejectedLine, exception.Message, StringComparison.Ordinal);
		Assert.False(driver.CleanupRestoresDeviceSettings);
	}

	/// <summary>
	/// Verifies that command output comes back without the trailing prompt.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_GetCommand_ReturnsOutputWithoutPrompt()
	{
		// Arrange
		FortinetScript device = new();
		device.ShowOutputs["get system status"] = ["Version: FortiGate-VM64 v7.0.5", "Hostname: FGT-01"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("get system status", null, Ct);

		// Assert
		Assert.Equal(["\n", "get system status\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("Version: FortiGate-VM64 v7.0.5\nHostname: FGT-01", result.Output);
		Assert.Equal("FGT-01 #", result.Prompt);
	}

	#endregion

	#region Sending configuration lines

	/// <summary>
	/// Verifies that a configuration set sends the lines as ordinary commands (no enter or exit of a mode), reading each
	/// reply up to the changing prompt.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithConfigBlock_SendsOnlyTheLines()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesAfterOpen = transport.Writes.Count;
		int appliedAfterOpen = device.AppliedConfig.Count;
		string[] lines = ["config system interface", "edit port1", "set alias uplink", "next", "end"];

		// Act
		ConfigResult result = await session.SendConfigAsync(lines, null, Ct);

		// Assert
		Assert.Equal(lines.Select(static line => line + "\n"), transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(lines, device.AppliedConfig.Skip(appliedAfterOpen));
		Assert.Equal("FGT-01 # ", device.Prompt);
		Assert.False(result.Committed);
		Assert.False(result.Saved);
	}

	/// <summary>
	/// Verifies that a rejected line stops the send and reports the line without echoing it in the message, and that the block that held the line is left
	/// with <c>abort</c> (FortiOS has no configuration mode to leave), so the session is at the top-level prompt and the half-entered block is not applied.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenErrorPatternMatches_ThrowsAndAbortsTheBlock()
	{
		// Arrange
		FortinetScript device = new();
		device.RejectedConfig.Add("set bogus 1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		ConfigOptions options = new() { ErrorPattern = "command parse error" };
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["config system interface", "set bogus 1", "set never sent"], options, Ct));

		// Assert
		Assert.Equal("set bogus 1", exception.Command);
		Assert.Equal("command parse error", exception.MatchedError);
		Assert.DoesNotContain("bogus", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("set never sent\n", transport.Writes);
		Assert.Contains("abort\n", transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("FGT-01 # ", device.Prompt);
		Assert.Equal(1, device.AbortCount);
		Assert.Empty(device.PendingConfig);

		// The client reports the exception to the session (NoteOperationFailure): the abort left the shell at a prompt, so the state stays known.
		session.NoteOperationFailure(exception);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies the behaviour that stays available: with <see cref="ConfigOptions.ExitConfigMode"/> off, a rejected line leaves the session in its
	/// block, because the caller asked to stay where it is.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenErrorPatternMatchesWithExitDisabled_StaysInTheBlock()
	{
		// Arrange
		FortinetScript device = new();
		device.RejectedConfig.Add("set bogus 1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		ConfigOptions options = new() { ErrorPattern = "command parse error", ExitConfigMode = false };

		// Act
		await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["config system interface", "set bogus 1"], options, Ct));

		// Assert
		Assert.DoesNotContain("abort\n", transport.Writes);
		Assert.Equal("FGT-01 (interface) # ", device.Prompt);
		Assert.Equal(0, device.AbortCount);
	}

	/// <summary>
	/// Verifies the scenario of the finding: a rejected line inside <c>edit port1</c>. The block is aborted at once, so what was typed before the rejected
	/// line (<c>set alias x</c>) is discarded and the block is left at the top-level prompt for whatever the session does next.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenALineIsRejectedInsideAnEdit_DiscardsTheHalfEnteredEdit()
	{
		// Arrange
		FortinetScript device = new();
		device.RejectedConfig.Add("set bogus 1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		ConfigOptions options = new() { ErrorPattern = "command parse error" };
		int appliedAfterOpen = device.AppliedConfig.Count;

		// Act
		await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["config system interface", "edit port1", "set alias x", "set bogus 1"], options, Ct));

		// Assert
		Assert.False(device.InBlock);
		Assert.Empty(device.PendingConfig);
		Assert.Equal(appliedAfterOpen, device.AppliedConfig.Count);
		Assert.DoesNotContain("set alias x", device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that a rejected line at the top level (no block open) writes no <c>abort</c>: the prompt is looked at and shows nothing to leave.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheRejectedLineIsAtTheTopLevel_SendsNoAbort()
	{
		// Arrange
		FortinetScript device = new();
		device.RejectedConfig.Add("set bogus 1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Act
		await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["set bogus 1"], new ConfigOptions { ErrorPattern = "command parse error" }, Ct));

		// Assert
		Assert.DoesNotContain("abort\n", transport.Writes);
		Assert.Equal(0, device.AbortCount);
	}

	/// <summary>
	/// Verifies that when the device does not answer the abort, the rejection still reaches the caller (it is the failure that matters) but the session no
	/// longer claims to know where the shell is (its disposal then skips the ordinary cleanup; see the next test for the session that changed the console
	/// output mode).
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheAbortGetsNoAnswer_StillThrowsTheRejectionAndMarksTheShellUnknown()
	{
		// Arrange
		FortinetScript device = new();
		device.RejectedConfig.Add("set bogus 1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		transport.On("abort\n", string.Empty);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["config system interface", "edit port1", "set bogus 1"], new ConfigOptions { ErrorPattern = "command parse error" }, Ct));
		session.NoteOperationFailure(exception);

		// Assert
		Assert.Equal("set bogus 1", exception.Command);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that after a rejected line inside a block, disposing the session restores the original output mode from the top level: the abort comes
	/// first, and the restore commands are not typed into the half-entered edit (where they fail and the closing <c>end</c> applies the edit). Without the
	/// abort the output mode stays <c>standard</c> and <c>set alias x</c> is applied.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterALineWasRejectedInsideAnEdit_AbortsBeforeRestoringTheOutputMode()
	{
		// Arrange
		FortinetScript device = new();
		device.RejectedConfig.Add("set bogus 1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["config system interface", "edit port1", "set alias x", "set bogus 1"], new ConfigOptions { ErrorPattern = "command parse error" }, Ct));
		int writesBeforeDispose = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["config system console\n", "set output more\n", "end\n", "exit\n"], transport.Writes.Skip(writesBeforeDispose).SkipWhile(static write => write == "\n"));
		Assert.Equal("more", device.OutputMode);
		Assert.DoesNotContain("set alias x", device.AppliedConfig);
		Assert.True(device.LoggedOut);
	}

	/// <summary>
	/// Verifies that a push that leaves a block open without an error (a missing <c>end</c>) is noticed at disposal: the block is aborted before the
	/// output mode is restored, and its lines are not applied by a stray <c>end</c>.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterAPushThatLeftABlockOpen_AbortsItBeforeRestoringTheOutputMode()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		await session.SendConfigAsync(["config system interface", "edit port1", "set alias x"], null, Ct);
		bool blockWasOpen = device.InBlock;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.True(blockWasOpen);
		Assert.Equal(1, device.AbortCount);
		Assert.Equal("more", device.OutputMode);
		Assert.DoesNotContain("set alias x", device.AppliedConfig);
		Assert.True(device.LoggedOut);
	}

	/// <summary>
	/// Verifies the in-session rollback case: a push that dies in the middle of an edit (the device never answers a line) leaves the block open, and the
	/// inverse lines that the caller then sends on the same session start with an <c>abort</c>, so they run at the top level. Without it they were typed
	/// into the open edit, where the closing <c>end</c> applies the half-entered edit as well.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterAReadTimeoutInsideAnEdit_AbortsTheOpenBlockBeforeTheNextLines()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int appliedAfterOpen = device.AppliedConfig.Count;
		transport.On("set alias x\n", string.Empty);
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(
			() => session.SendConfigAsync(["config system interface", "edit port1", "set alias x"], null, Ct));
		int writesBeforeRollback = transport.Writes.Count;
		string[] rollback = ["config system interface", "edit port1", "unset alias", "next", "end"];

		// Act
		await session.SendConfigAsync(rollback, null, Ct);

		// Assert
		string[] rollbackWrites = [.. transport.Writes.Skip(writesBeforeRollback)];
		Assert.Equal(["\n", "abort\n", "\n"], rollbackWrites.Take(3));
		Assert.Equal(rollback.Select(static line => line + "\n"), rollbackWrites.Skip(3));
		Assert.Equal(1, device.AbortCount);
		Assert.Equal(rollback, device.AppliedConfig.Skip(appliedAfterOpen));
		Assert.False(device.InBlock);
	}

	/// <summary>
	/// Verifies that a rejection with <see cref="ConfigOptions.ExitConfigMode"/> off leaves its block open on purpose (no abort now), but marks it as left
	/// open: the next send, which is what an in-session rollback is (it runs with the default options), starts with an <c>abort</c> so its lines run at the
	/// top level. Without the mark they were typed into the open edit, where the closing <c>end</c> applies the half-entered edit too.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterARejectionWithExitDisabled_AbortsTheOpenBlockBeforeTheNextLines()
	{
		// Arrange
		FortinetScript device = new();
		device.RejectedConfig.Add("set bogus 1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int appliedAfterOpen = device.AppliedConfig.Count;
		await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["config system interface", "edit port1", "set alias x", "set bogus 1"], new ConfigOptions { ErrorPattern = "command parse error", ExitConfigMode = false }, Ct));
		bool blockStillOpen = device.InBlock;
		int writesBeforeRollback = transport.Writes.Count;
		string[] rollback = ["config system interface", "edit port1", "unset alias", "next", "end"];

		// Act
		await session.SendConfigAsync(rollback, null, Ct);

		// Assert
		string[] rollbackWrites = [.. transport.Writes.Skip(writesBeforeRollback)];
		Assert.True(blockStillOpen);
		Assert.Equal(["\n", "abort\n", "\n"], rollbackWrites.Take(3));
		Assert.Equal(rollback.Select(static line => line + "\n"), rollbackWrites.Skip(3));
		Assert.Equal(1, device.AbortCount);
		Assert.Equal(rollback, device.AppliedConfig.Skip(appliedAfterOpen));
		Assert.DoesNotContain("set alias x", device.AppliedConfig);
		Assert.False(device.InBlock);
	}

	/// <summary>
	/// Verifies that a send that closed every block it opened leaves nothing marked as open: the next send starts with no look at the prompt.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterACleanSend_DoesNotAbortBeforeTheNextLines()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		await session.SendConfigAsync(["config system interface", "edit port1", "set alias uplink", "next", "end"], null, Ct);
		int writesBefore = transport.Writes.Count;

		// Act
		await session.SendConfigAsync(["config system interface", "edit port1", "unset alias", "next", "end"], null, Ct);

		// Assert
		Assert.DoesNotContain("abort\n", transport.Writes.Skip(writesBefore));
		Assert.Equal("config system interface\n", transport.Writes[writesBefore]);
		Assert.Equal(0, device.AbortCount);
	}

	/// <summary>
	/// Verifies that a send that is refused before its first line is written (a bad line, an unsupported option) leaves nothing marked as open, so the
	/// next send does not start with a look at the prompt.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterARefusalBeforeTheFirstLine_DoesNotAbortBeforeTheNextLines()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendConfigAsync(["config system interface", "end"], new ConfigOptions { CommitAfter = true }, Ct));
		int writesBefore = transport.Writes.Count;

		// Act
		await session.SendConfigAsync(["config system interface", "edit port1", "next", "end"], null, Ct);

		// Assert
		Assert.Equal("config system interface\n", transport.Writes[writesBefore]);
		Assert.Equal(0, device.AbortCount);
	}

	/// <summary>
	/// Verifies that a push that closed every block leaves the cleanup exactly as it was: no probe of the prompt, no abort.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterAPushThatClosedEveryBlock_WritesOnlyTheRestoreAndTheLogout()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		await session.SendConfigAsync(["config system interface", "edit port1", "set alias uplink", "next", "end"], null, Ct);
		int writesBeforeDispose = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["config system console\n", "set output more\n", "end\n", "exit\n"], transport.Writes.Skip(writesBeforeDispose));
		Assert.Equal(0, device.AbortCount);
		Assert.Equal("more", device.OutputMode);
		Assert.Contains("set alias uplink", device.AppliedConfig);
	}

	/// <summary>
	/// Verifies that a block still open after several aborts (the device keeps showing a context) skips the restore instead of typing it into the block.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheBlockCannotBeLeft_DoesNotTypeTheRestoreIntoIt()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		await session.SendConfigAsync(["config system interface", "edit port1"], null, Ct);
		transport.On("abort\n", "abort\r\nFGT-01 (port1) # ");
		int writesBeforeDispose = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.DoesNotContain("config system console\n", transport.Writes.Skip(writesBeforeDispose));
		Assert.Equal(4, transport.Writes.Skip(writesBeforeDispose).Count(static write => write == "abort\n"));
		Assert.Equal("standard", device.OutputMode);
		Assert.Equal("exit\n", transport.Writes[^1]);
		Assert.True(device.LoggedOut);
	}

	/// <summary>
	/// Verifies that the effect of the last abort is looked at: a device that needs all four aborts to leave the block ends at the top level, so the cleanup
	/// restores the console output mode. Without the look after the fourth abort the block was reported as still open, and the restore was skipped.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheFourthAbortLeavesTheBlock_RestoresTheOutputMode()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		await session.SendConfigAsync(["config system interface", "edit port1"], null, Ct);
		int swallowed = 0;
		SwallowAborts(transport, () => swallowed++ < 3);
		int writesBeforeDispose = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		string[] disposeWrites = [.. transport.Writes.Skip(writesBeforeDispose)];
		Assert.Equal(4, disposeWrites.Count(static write => write == "abort\n"));
		Assert.Equal(1, device.AbortCount);
		Assert.Contains("config system console\n", disposeWrites);
		Assert.Equal("more", device.OutputMode);
		Assert.True(device.LoggedOut);
	}

	/// <summary>
	/// Verifies that a block that survives every abort, which fails nothing (the device answers each abort with a prompt that still shows the block), is not
	/// reported as harmless: after the rejection reaches the caller and is reported to the session, as the client does, the shell state is unknown. Without the
	/// mark the result of the abort was dropped, and the session claimed to know where the shell was.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheRejectedLinesBlockSurvivesEveryAbort_MarksTheShellUnknown()
	{
		// Arrange
		FortinetScript device = new();
		device.RejectedConfig.Add("set bogus 1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		SwallowAborts(transport, static () => true);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["config system interface", "edit port1", "set bogus 1"], new ConfigOptions { ErrorPattern = "command parse error" }, Ct));
		session.NoteOperationFailure(exception);

		// Assert
		Assert.Equal("set bogus 1", exception.Command);
		Assert.Equal(4, transport.Writes.Count(static write => write == "abort\n"));
		Assert.Equal(0, device.AbortCount);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies the in-session rollback after such a rejection: the block that could not be left is remembered, so the inverse lines are refused before a
	/// single one is written (they would be typed into the open edit, and the closing <c>end</c> would apply it), <see cref="DeviceSession.ConfigLinesSent"/> stays
	/// zero so that a caller that only undoes lines the device accepted sends nothing, and once the device lets go, the next send aborts the block and runs at the
	/// top level.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterABlockThatCouldNotBeLeft_RefusesTheLinesUntilTheBlockIsLeft()
	{
		// Arrange
		FortinetScript device = new();
		device.RejectedConfig.Add("set bogus 1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int appliedAfterOpen = device.AppliedConfig.Count;
		bool stuck = true;
		SwallowAborts(transport, () => stuck);
		await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["config system interface", "edit port1", "set alias x", "set bogus 1"], new ConfigOptions { ErrorPattern = "command parse error" }, Ct));
		int writesBeforeRollback = transport.Writes.Count;
		string[] rollback = ["config system interface", "edit port1", "unset alias", "next", "end"];

		// Act
		DeviceModeException refused = await Assert.ThrowsAsync<DeviceModeException>(() => session.SendConfigAsync(rollback, null, Ct));

		// Assert: refused, nothing typed into the block, the state unknown
		string[] refusedWrites = [.. transport.Writes.Skip(writesBeforeRollback)];
		Assert.All(refusedWrites, static write => Assert.True(write is "\n" or "abort\n", $"Unexpected write: {write}"));
		Assert.Equal(0, session.ConfigLinesSent);
		Assert.Contains("No configuration line was written", refused.Message, StringComparison.Ordinal);
		Assert.False(session.IsShellStateKnown);
		Assert.Equal(appliedAfterOpen, device.AppliedConfig.Count);

		// Act: the device lets go
		stuck = false;
		int writesBeforeRetry = transport.Writes.Count;
		await session.SendConfigAsync(rollback, null, Ct);

		// Assert: the next send aborts first and runs at the top level
		string[] retryWrites = [.. transport.Writes.Skip(writesBeforeRetry)];
		Assert.Equal(["\n", "abort\n", "\n"], retryWrites.Take(3));
		Assert.Equal(rollback.Select(static line => line + "\n"), retryWrites.Skip(3));
		Assert.Equal(rollback, device.AppliedConfig.Skip(appliedAfterOpen));
		Assert.False(device.InBlock);
	}

	/// <summary>
	/// Verifies that a cancellation in the middle of the abort that follows a rejected line does not lose the open block: the next send (the inverse lines of a
	/// rollback, run after the caller lifted the cancellation) looks at the prompt and aborts before it types anything. Without the flag set before the abort,
	/// the cancellation left the driver believing the block was closed, and the lines were typed into it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheAbortAfterARejectionIsCancelled_AbortsTheBlockBeforeTheNextSend()
	{
		// Arrange
		FortinetScript device = new();
		device.RejectedConfig.Add("set bogus 1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int appliedAfterOpen = device.AppliedConfig.Count;
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
		bool cancelOnAbort = true;
		transport.Responder = data =>
		{
			if (cancelOnAbort && data == "abort\n")
			{
				cancelOnAbort = false;
				cancellation.Cancel();
				return [new ScriptChunk("abort\r\nFGT-01 (port1) # ")];
			}

			return scripted(data);
		};

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => session.SendConfigAsync(["config system interface", "edit port1", "set alias x", "set bogus 1"], new ConfigOptions { ErrorPattern = "command parse error" }, cancellation.Token));
		int writesBeforeRollback = transport.Writes.Count;
		string[] rollback = ["config system interface", "edit port1", "unset alias", "next", "end"];
		await session.SendConfigAsync(rollback, null, Ct);

		// Assert
		string[] rollbackWrites = [.. transport.Writes.Skip(writesBeforeRollback)];
		Assert.Contains("abort\n", rollbackWrites.Take(3));
		Assert.Equal(rollback.Select(static line => line + "\n"), rollbackWrites.Skip(rollbackWrites.Length - rollback.Length));
		Assert.Equal(rollback, device.AppliedConfig.Skip(appliedAfterOpen));
		Assert.False(device.InBlock);
	}

	/// <summary>Makes the device swallow the aborts for as long as <paramref name="swallow"/> says so: it answers each with a prompt that still shows the block and does not act.</summary>
	/// <param name="transport">The transport of the scripted device.</param>
	/// <param name="swallow">Called once per abort; <see langword="true"/> swallows it, <see langword="false"/> lets it reach the device.</param>
	private static void SwallowAborts(ScriptedDeviceTransport transport, Func<bool> swallow)
	{
		Func<string, IReadOnlyList<ScriptChunk>?> device = transport.Responder!;
		transport.Responder = data => data == "abort\n" && swallow()
			? [new ScriptChunk("abort\r\nFGT-01 (port1) # ")]
			: device(data);
	}

	#endregion

	#region Save, commit, retrieval

	/// <summary>
	/// Verifies that only the running configuration can be retrieved.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithRunningAndStartup_SupportsOnlyRunning()
	{
		// Arrange
		FortinetScript device = new();
		device.ShowOutputs["show full-configuration"] = ["#config-version=FGVM64-7.0.5", "config system global", "    set hostname \"FGT-01\"", "end"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Act
		string running = await session.GetConfigAsync(ConfigSource.Running, Ct);
		Task<string> startup = session.GetConfigAsync(ConfigSource.Startup, Ct);

		// Assert
		Assert.Equal("#config-version=FGVM64-7.0.5\nconfig system global\n    set hostname \"FGT-01\"\nend", running);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => startup);
	}

	#endregion

	#region Cleanup

	/// <summary>
	/// Verifies that disposing restores the original <c>more</c> output mode and then logs out with <c>exit</c>.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheOriginalOutputModeWasMore_RestoresItThenLogsOut()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["config system console\n", "set output more\n", "end\n", "exit\n"], CommandsOf(transport.Writes.Skip(writesAfterOpen)));
		Assert.Equal("more", device.OutputMode);
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that with virtual domains the original output mode is restored inside <c>config global</c>.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WithVirtualDomains_RestoresTheOutputModeInsideConfigGlobal()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["config global\n", "config system console\n", "set output more\n", "end\n", "end\n", "exit\n"], CommandsOf(transport.Writes.Skip(writesAfterOpen)));
		Assert.Equal("more", device.OutputMode);
	}

	/// <summary>
	/// Verifies that a device whose output mode was already standard is only logged out.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheOriginalOutputModeWasStandard_OnlyLogsOut()
	{
		// Arrange
		FortinetScript device = new(outputMode: "standard");
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["exit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.LoggedOut);
	}

	/// <summary>
	/// Verifies that a failure to restore the output mode does not prevent the logout.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenRestoringTheOutputModeFails_StillLogsOut()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		transport.On("set output more\n", string.Empty);

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal("exit\n", transport.Writes[^1]);
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	#endregion

	#region Template platform

	/// <summary>
	/// Verifies that the parser platform of every Fortinet device type is <c>fortinet</c>.
	/// </summary>
	[Theory]
	[InlineData("fortinet")]
	public void GetTemplatePlatform_WithFortinetDeviceType_ReturnsFortinet(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		string platform = driver.GetTemplatePlatform(deviceType);

		// Assert
		Assert.Equal("fortinet", platform);
	}

	#endregion

	#region Commands of the global scope

	private const string PHYSICAL_COMMAND = "get system interface physical port1";

	private const string NIC_COMMAND = "diagnose hardware deviceinfo nic port1";

	/// <summary>
	/// Verifies that on a unit with virtual domains a command about the hardware of a port is typed inside <c>config global</c>, returns the answer of the unit, and leaves the session at the top level.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="quiet">Whether the command is read until the output goes quiet instead of up to the prompt.</param>
	[Theory]
	[InlineData(PHYSICAL_COMMAND, false)]
	[InlineData(NIC_COMMAND, false)]
	[InlineData(PHYSICAL_COMMAND, true)]
	public async Task SendCommandAsync_OfAPortCommandWithVirtualDomains_RunsInTheGlobalScopeAndLeavesIt(string command, bool quiet)
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		device.ShowOutputs[command] = ["port1 status: up"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesBefore = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync(command, new CommandOptions { ReadUntilQuiet = quiet }, TestSessions.Token);

		// Assert
		Assert.Equal(["config global\n", command + "\n", "end\n"], CommandsOf(transport.Writes.Skip(writesBefore)));
		Assert.Contains("port1 status: up", result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("Command fail", result.Output, StringComparison.Ordinal);
		Assert.False(device.InBlock);
	}

	/// <summary>
	/// Verifies that on a unit without virtual domains the port commands are typed as they are.
	/// </summary>
	/// <param name="command">The command.</param>
	[Theory]
	[InlineData(PHYSICAL_COMMAND)]
	[InlineData(NIC_COMMAND)]
	public async Task SendCommandAsync_OfAPortCommandWithoutVirtualDomains_IsTypedAsItIs(string command)
	{
		// Arrange
		FortinetScript device = new();
		device.ShowOutputs[command] = ["port1 status: up"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesBefore = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync(command, cancellationToken: TestSessions.Token);

		// Assert
		Assert.Equal([command + "\n"], CommandsOf(transport.Writes.Skip(writesBefore)));
		Assert.Contains("port1 status: up", result.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a caller that entered the global scope itself stays in it: the session adds no scope line of its own.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_OfAPortCommandInTheScopeOfTheCaller_AddsNoScopeLine()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		device.ShowOutputs[PHYSICAL_COMMAND] = ["port1 status: up"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		_ = await session.SendCommandAsync("config global", cancellationToken: TestSessions.Token);
		int writesBefore = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync(PHYSICAL_COMMAND, cancellationToken: TestSessions.Token);

		// Assert
		Assert.Equal([PHYSICAL_COMMAND + "\n"], CommandsOf(transport.Writes.Skip(writesBefore)));
		Assert.Contains("port1 status: up", result.Output, StringComparison.Ordinal);
		Assert.True(device.InBlock);
	}

	/// <summary>
	/// Verifies that a command that fails with the shell back at its prompt does not leave the session in the global scope.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenAPortCommandStopsAtAQuestion_LeavesTheGlobalScope()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On(PHYSICAL_COMMAND + "\n", PHYSICAL_COMMAND + "\r\nDo you want to continue? (y/n)");
		transport.On("\u0003", "\r\nFGT-01 (global) # ");
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesBefore = transport.Writes.Count;

		// Act
		Task<CommandResult> send = session.SendCommandAsync(PHYSICAL_COMMAND, cancellationToken: TestSessions.Token);

		// Assert
		_ = await Assert.ThrowsAsync<DeviceReadException>(() => send);
		Assert.Equal(["config global\n", PHYSICAL_COMMAND + "\n", "\u0003", "end\n"], CommandsOf(transport.Writes.Skip(writesBefore)));
		Assert.False(device.InBlock);
	}

	/// <summary>
	/// Verifies that an account without access to the global scope fails the command before it is typed.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheGlobalScopeIsRefused_SendsNoPortCommand()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true, outputMode: "standard");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		transport.On("config global\n", "config global\r\nUnknown action 0\r\nFGT-01 # ");
		int writesBefore = transport.Writes.Count;

		// Act
		Task<CommandResult> send = session.SendCommandAsync(PHYSICAL_COMMAND, cancellationToken: TestSessions.Token);

		// Assert
		_ = await Assert.ThrowsAsync<DeviceModeException>(() => send);
		Assert.Equal(["config global\n"], CommandsOf(transport.Writes.Skip(writesBefore)));
	}

	/// <summary>
	/// Verifies that a scope change that the unit does not confirm leaves the state of the shell unknown.
	/// </summary>
	/// <param name="line">The scope line that is not answered.</param>
	[Theory]
	[InlineData("config global\n")]
	[InlineData("end\n")]
	public async Task SendCommandAsync_WhenAScopeLineIsNotAnswered_LeavesTheShellStateUnknown(string line)
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true, outputMode: "standard");
		device.ShowOutputs[PHYSICAL_COMMAND] = ["port1 status: up"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		transport.On(line, string.Empty);

		// Act
		Task<CommandResult> send = session.SendCommandAsync(PHYSICAL_COMMAND, cancellationToken: TestSessions.Token);

		// Assert
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => send);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a command that fails with the shell back at its prompt, on a unit that then does not confirm the way out of the global scope, leaves the state of the shell unknown and reports the failure of the command.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheScopeCannotBeLeftAfterAFailure_ReportsTheFailureAndGivesTheShellUp()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true, outputMode: "standard");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		transport.On(PHYSICAL_COMMAND + "\n", PHYSICAL_COMMAND + "\r\nDo you want to continue? (y/n)");
		transport.On("\u0003", "\r\nFGT-01 (global) # ");
		transport.On("end\n", string.Empty);

		// Act
		Task<CommandResult> send = session.SendCommandAsync(PHYSICAL_COMMAND, cancellationToken: TestSessions.Token);

		// Assert
		DeviceReadException exception = await Assert.ThrowsAsync<DeviceReadException>(() => send);
		Assert.Contains("confirmation", exception.Message, StringComparison.Ordinal);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a dry run of a port command writes nothing.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_OfAPortCommandAsADryRun_WritesNothing()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesBefore = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync(PHYSICAL_COMMAND, new CommandOptions { DryRun = true }, TestSessions.Token);

		// Assert
		Assert.True(result.IsDryRun);
		Assert.Equal(writesBefore, transport.Writes.Count);
	}

	#endregion

	#region Command order helpers

	/// <summary>Gets the commands among the writes: every write except a bare Enter, which the engine uses to look at the prompt. A key press such as <c>a</c> followed by a carriage return is kept.</summary>
	/// <param name="writes">The writes of the transport.</param>
	/// <returns>The commands, in order.</returns>
	private static string[] CommandsOf(IEnumerable<string> writes) => [.. writes.Where(static write => write != "\n")];

	/// <summary>Asserts that the first two commands are the virtual domain probe and the version probe, in either order.</summary>
	/// <param name="commands">The commands of the open.</param>
	private static void AssertProbesCome(string[] commands)
	{
		Assert.True(commands.Length >= 2, "The open wrote fewer than two commands.");
		Assert.Contains(VDOM_PROBE, commands.Take(2));
		Assert.Contains(VERSION_PROBE, commands.Take(2));
	}

	/// <summary>Asserts that the expected commands occur in the given order among the commands, not necessarily next to each other.</summary>
	/// <param name="commands">The commands that were written.</param>
	/// <param name="expected">The commands that must occur, in order.</param>
	private static void AssertInOrder(string[] commands, params IEnumerable<string> expected)
	{
		int position = 0;
		foreach (string command in expected)
		{
			int found = Array.IndexOf(commands, command, position);
			Assert.True(found >= 0, $"The command {command.TrimEnd('\n')} was not written after position {position}.");
			position = found + 1;
		}
	}

	/// <summary>Asserts that every console command lies in a <c>config global</c> scope and that every scope and block that was opened is closed with <c>end</c>.</summary>
	/// <param name="commands">The commands after the probes.</param>
	private static void AssertConsoleCommandsAreInsideTheGlobalScope(string[] commands)
	{
		Stack<string> open = new();
		foreach (string command in commands)
		{
			switch (command)
			{
				case "config global\n":
					open.Push("global");
					break;

				case "config system console\n":
					Assert.Contains("global", open);
					open.Push("console");
					break;

				case "show full-configuration system console\n" or "set output standard\n":
					Assert.Contains("global", open);
					break;

				case "end\n":
					Assert.NotEmpty(open);
					open.Pop();
					break;
			}
		}

		Assert.Empty(open);
	}

	#endregion
}

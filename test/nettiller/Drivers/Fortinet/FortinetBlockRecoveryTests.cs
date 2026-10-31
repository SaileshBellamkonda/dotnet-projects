// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// Tests of the places where the <c>fortinet</c> driver decides whether to look at the prompt or to abort a block, and of the record it keeps of a rejected send: the decisions that
/// the scripted-transcript tests of the driver reach only through a whole session.
/// </summary>
/// <remarks>The model is checked against the scripted device only; it is not verified against a FortiGate.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class FortinetBlockRecoveryTests
{
	private const string REJECTED = "set bogus 1";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>Gets the records of a rejected send: the cleanup, the prompt the send began at, and the count the driver gives.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string, string, int?> RejectedSendCases() => new()
	{
		// The block was left and the send began at the top level: everything before the outermost open block is on the device.
		{ "Left", "FGT-01 #", 0 },
		{ "Left", "FGT-01 $", 0 },

		// The caller asked to stay where it is: the block stays open, and the count is the one the abort of the next send leaves.
		{ "NotAttempted", "FGT-01 #", 0 },

		// The block could not be left, so it may still be open and a later end could apply it.
		{ "Failed", "FGT-01 #", null },

		// The send began inside a block, or the engine did not say where.
		{ "Left", "FGT-01 (port1) #", null },
		{ "Left", string.Empty, null },
	};

	/// <summary>
	/// Verifies the count the driver gives for each record of a rejected send.
	/// </summary>
	/// <param name="cleanup">What became of the block, by the name of <c>RejectionCleanup</c>.</param>
	/// <param name="startPrompt">The prompt the send began at.</param>
	/// <param name="expected">The count, or <see langword="null"/> when it is not known.</param>
	[Theory]
	[MemberData(nameof(RejectedSendCases))]
	public void RetainedLineCountAfterRejection_WithARecordOfARejectedSend_CountsOnlyWhenTheBlockStateIsKnown(string cleanup, string startPrompt, int? expected)
	{
		// Arrange
		FortinetDriver driver = new();
		RejectedSend rejected = new(["config system interface", "edit port1", REJECTED], 2, DiscardConfirmed: false, DiscardFailed: false, Enum.Parse<RejectionCleanup>(cleanup)) { StartPrompt = startPrompt };

		// Act
		int? count = ProtectedDriverMembers.RetainedLineCountAfterRejection(driver, rejected);

		// Assert
		Assert.Equal(expected, count);
	}

	/// <summary>
	/// Verifies that a missing record is refused.
	/// </summary>
	[Fact]
	public void RetainedLineCountAfterRejection_WithNullRecord_ThrowsArgumentNullException()
	{
		// Arrange
		FortinetDriver driver = new();

		// Act
		Exception? failure = Record.Exception(() => ProtectedDriverMembers.RetainedLineCountAfterRejection(driver, null));

		// Assert
		Assert.IsType<ArgumentNullException>(failure);
	}

	/// <summary>
	/// Verifies that a failure that comes before any configuration send does not make the driver look at the prompt: nothing it did can have left a block open.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterAFailureBeforeAnyConfigurationSend_WritesTheLinesAtOnce()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		session.NoteOperationFailure(new InvalidOperationException("A command ended in a way the session cannot vouch for."));
		int writesAfterOpen = transport.Writes.Count;
		string[] lines = ["config system dns", "set primary 1.1.1.1", "end"];

		// Act
		_ = await session.SendConfigAsync(lines, null, Ct);

		// Assert
		Assert.Equal(lines.Select(static line => line + "\n"), transport.Writes.Skip(writesAfterOpen));
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a send that never ended (the answer to a line never arrived) makes the driver look at the prompt before the next lines, and that a prompt that shows no block is left alone.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterASendThatNeverEnded_LooksAtThePromptAndFindsNothingToAbort()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		transport.On("diagnose sys top\n", string.Empty);
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync(["diagnose sys top"], null, Ct));
		int writesBefore = transport.Writes.Count;

		// Act
		_ = await session.SendConfigAsync(["config system dns", "set primary 8.8.8.8", "end"], null, Ct);

		// Assert
		Assert.Equal(["\n", "config system dns\n", "set primary 8.8.8.8\n", "end\n"], transport.Writes.Skip(writesBefore));
		Assert.Equal(0, device.AbortCount);
	}

	/// <summary>
	/// Verifies that a send that ended after a failure clears the doubt: the prompt it read last is where the shell is, so the cleanup writes only the restore and the logout.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterAFailureAndASendThatEnded_WritesOnlyTheRestoreAndTheLogout()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		transport.On("diagnose sys top\n", string.Empty);
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync(["diagnose sys top"], null, Ct));
		_ = await session.SendConfigAsync(["config system dns", "set primary 8.8.8.8", "end"], null, Ct);
		int writesBeforeDispose = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.False(session.IsShellStateKnown);
		Assert.Equal(["config system console\n", "set output more\n", "end\n", "exit\n"], transport.Writes.Skip(writesBeforeDispose));
	}

	/// <summary>
	/// Verifies that a session whose state is known logs out although the time the close has ran out in the middle of the restore.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheStateIsKnownAndTheCloseRunsOutInTheRestore_StillWritesTheLogout()
	{
		// Arrange
		FortinetScript device = new();
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenWithACloseLimitAsync(device, TimeSpan.FromSeconds(3));
		SilenceAfter(transport, "config system console");

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.True(session.IsShellStateKnown);
		Assert.Equal("exit\n", transport.Writes[^1]);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that a session whose state is not known is cut at the time the close has, the logout included: nothing more is typed into a shell that may be anywhere.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheStateIsNotKnownAndTheCloseRunsOutInTheRestore_WritesNoLogout()
	{
		// Arrange
		FortinetScript device = new();
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenWithACloseLimitAsync(device, TimeSpan.FromSeconds(3));
		SilenceAfter(transport, "config system console");
		session.NoteOperationFailure(new InvalidOperationException("A command ended in a way the session cannot vouch for."));

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.False(session.IsShellStateKnown);
		Assert.DoesNotContain("exit\n", transport.Writes);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that a send which aborted the block of an earlier rejected line does not leave the block marked as open: the send after it writes its lines at once.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterTheBlockOfARejectedLineWasAborted_WritesTheNextLinesAtOnce()
	{
		// Arrange
		FortinetScript device = new();
		device.RejectedConfig.Add(REJECTED);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["config system interface", "edit port1", REJECTED], null, Ct));
		int writesBefore = transport.Writes.Count;
		string[] lines = ["config system dns", "set primary 1.1.1.1", "end"];

		// Act
		_ = await session.SendConfigAsync(lines, null, Ct);

		// Assert
		Assert.Equal(lines.Select(static line => line + "\n"), transport.Writes.Skip(writesBefore));
		Assert.Equal(1, device.AbortCount);
	}

	/// <summary>
	/// Verifies that the send which aborted a block that an earlier send left open on purpose clears the mark: the send after it writes its lines at once.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterASendAbortedTheBlockLeftOpenOnPurpose_WritesTheNextLinesAtOnce()
	{
		// Arrange
		FortinetScript device = new();
		device.RejectedConfig.Add(REJECTED);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["config system interface", "edit port1", REJECTED], new ConfigOptions { ExitConfigMode = false }, Ct));
		_ = await session.SendConfigAsync(["config system dns", "set primary 1.1.1.1", "end"], null, Ct);
		int writesBefore = transport.Writes.Count;
		string[] lines = ["config system dns", "set primary 8.8.8.8", "end"];

		// Act
		_ = await session.SendConfigAsync(lines, null, Ct);

		// Assert
		Assert.Equal(lines.Select(static line => line + "\n"), transport.Writes.Skip(writesBefore));
		Assert.Equal(1, device.AbortCount);
	}

	/// <summary>
	/// Verifies that a block which an earlier send left open and finished without a failure is the caller's own: the next send does not look at the prompt and does not abort the block.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterASuccessfulSendLeftABlockOpen_ContinuesInTheBlockWithoutAnAbort()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		_ = await session.SendConfigAsync(["config system interface", "edit port1"], new ConfigOptions { ExitConfigMode = false }, Ct);
		int writesBefore = transport.Writes.Count;
		string[] lines = ["set alias x", "next", "end"];

		// Act
		_ = await session.SendConfigAsync(lines, null, Ct);

		// Assert
		Assert.Equal(lines.Select(static line => line + "\n"), transport.Writes.Skip(writesBefore));
		Assert.Equal(0, device.AbortCount);
		Assert.False(device.InBlock);
	}

	/// <summary>
	/// Verifies that a send which did not enter the mode and aborted a block that an earlier send left open on purpose clears the mark: the send after it writes its lines at once.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterARejectedSendThatDidNotEnterAbortedTheBlock_WritesTheNextLinesAtOnce()
	{
		// Arrange
		FortinetScript device = new();
		device.RejectedConfig.Add(REJECTED);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["config system interface", "edit port1", REJECTED], new ConfigOptions { ExitConfigMode = false }, Ct));
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync([REJECTED], new ConfigOptions { EnterConfigMode = false }, Ct));
		int writesBefore = transport.Writes.Count;
		string[] lines = ["config system dns", "set primary 1.1.1.1", "end"];

		// Act
		_ = await session.SendConfigAsync(lines, null, Ct);

		// Assert
		Assert.Equal(lines.Select(static line => line + "\n"), transport.Writes.Skip(writesBefore));
		Assert.Equal(1, device.AbortCount);
	}

	/// <summary>
	/// Verifies that a send whose rejected line was cleaned up has ended: a failure of another kind that follows does not make the cleanup look at the prompt, because no send is unfinished.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterARejectedSendWasCleanedUpAndALaterFailure_WritesOnlyTheRestoreAndTheLogout()
	{
		// Arrange
		FortinetScript device = new();
		device.RejectedConfig.Add(REJECTED);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["config system interface", "edit port1", REJECTED], null, Ct));
		session.NoteOperationFailure(new InvalidOperationException("A command ended in a way the session cannot vouch for."));
		int writesBeforeDispose = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["config system console\n", "set output more\n", "end\n", "exit\n"], transport.Writes.Skip(writesBeforeDispose));
		Assert.Equal(1, device.AbortCount);
	}

	/// <summary>
	/// Verifies that a session which failed while it switched the console output to standard is closed without a cleanup: the switch is not known to have happened, the session is poisoned, and nothing more
	/// is written to the device.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheSwitchToStandardOutputGetsNoAnswer_ClosesWithoutAnyCleanup()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On("set output standard\n", string.Empty);

		// Act
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => TestSessions.OpenAsync("fortinet", transport, _time));

		// Assert
		Assert.Equal("set output standard\n", transport.Writes[^1]);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that the cleanup finds a block that the last prompt does not show: the device entered the block, but its answer to the opening line never arrived, so the prompt the session last read
	/// is still the top-level one. The block is aborted before the output mode is restored, and the lines it held are not applied.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterAReadTimeoutOnTheLineThatOpenedABlock_AbortsItBeforeRestoringTheOutputMode()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		Func<string, IReadOnlyList<ScriptChunk>?> deviceResponder = transport.Responder!;
		transport.Responder = write =>
		{
			// The device acts on the line, and its answer never arrives.
			IReadOnlyList<ScriptChunk>? reply = deviceResponder(write);
			return write == "config system dns\n" ? [] : reply;
		};
		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync(["config system dns"], null, Ct));
		transport.Responder = deviceResponder;
		bool blockWasOpen = device.InBlock;
		int writesBeforeDispose = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		string[] disposeWrites = [.. transport.Writes.Skip(writesBeforeDispose)];
		Assert.True(blockWasOpen);
		Assert.Contains("abort\n", disposeWrites);
		Assert.Equal(1, device.AbortCount);
		Assert.Equal("more", device.OutputMode);
		Assert.Equal("exit\n", disposeWrites[^1]);
		Assert.True(device.LoggedOut);
	}

	/// <summary>
	/// Verifies that the property that says the cleanup restores a setting of the device is not set before the session prepared itself.
	/// </summary>
	[Fact]
	public void CleanupRestoresDeviceSettings_BeforeThePreparation_IsFalse()
	{
		// Arrange
		FortinetDriver driver = new();

		// Act
		bool restores = driver.CleanupRestoresDeviceSettings;

		// Assert
		Assert.False(restores);
	}

	/// <summary>
	/// Verifies that a missing context is refused by the preparation.
	/// </summary>
	[Fact]
	public async Task PrepareAsync_WithNullContext_ThrowsArgumentNullException()
	{
		// Arrange
		FortinetDriver driver = new();

		// Act
		Func<Task> prepare = () => ProtectedDriverMembers.PrepareAsync(driver, null, Ct);

		// Assert
		_ = await Assert.ThrowsAsync<ArgumentNullException>(prepare);
	}

	/// <summary>
	/// Verifies that a missing context is refused when a send enters the mode.
	/// </summary>
	[Fact]
	public async Task EnterConfigAsync_WithNullContext_ThrowsArgumentNullException()
	{
		// Arrange
		FortinetDriver driver = new();

		// Act
		Func<Task> enter = () => ProtectedDriverMembers.EnterConfigAsync(driver, null, null, Ct);

		// Assert
		_ = await Assert.ThrowsAsync<ArgumentNullException>(enter);
	}

	/// <summary>
	/// Verifies that a missing context is refused by the cleanup that follows a rejected line.
	/// </summary>
	[Fact]
	public async Task LeaveConfigAfterFailureAsync_WithNullContext_ThrowsArgumentNullException()
	{
		// Arrange
		FortinetDriver driver = new();

		// Act
		Func<Task> leave = () => ProtectedDriverMembers.LeaveConfigAfterFailureAsync(driver, null, Ct);

		// Assert
		_ = await Assert.ThrowsAsync<ArgumentNullException>(leave);
	}

	/// <summary>
	/// Verifies that a missing context is refused by the cleanup that runs when the session closes.
	/// </summary>
	[Fact]
	public async Task CleanupAsync_WithNullContext_ThrowsArgumentNullException()
	{
		// Arrange
		FortinetDriver driver = new();

		// Act
		Func<Task> cleanup = () => ProtectedDriverMembers.CleanupAsync(driver, null, Ct);

		// Assert
		_ = await Assert.ThrowsAsync<ArgumentNullException>(cleanup);
	}

	/// <summary>
	/// Verifies that a missing context is refused by the paging step.
	/// </summary>
	[Fact]
	public async Task TurnPagingOffAsync_WithNullContext_ThrowsArgumentNullException()
	{
		// Arrange
		FortinetDriver driver = new();

		// Act
		Func<Task> disable = async () => await driver.TurnPagingOffAsync(null!, Ct);

		// Assert
		_ = await Assert.ThrowsAsync<ArgumentNullException>(disable);
	}

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport)> OpenWithACloseLimitAsync(FortinetScript device, TimeSpan closeTimeout)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "fortinet",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			TimeProvider = _time,
			SessionCloseTimeout = closeTimeout,
		};
		return (await TestSessions.OpenAsync(transport, options), transport);
	}

	/// <summary>Makes the device answer nothing at all after it was written <paramref name="trigger"/>, the line itself included.</summary>
	private static void SilenceAfter(ScriptedDeviceTransport transport, string trigger)
	{
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		bool silent = false;
		transport.Responder = write =>
		{
			silent |= write.StartsWith(trigger, StringComparison.Ordinal);
			return silent ? [] : inner(write);
		};
	}
}

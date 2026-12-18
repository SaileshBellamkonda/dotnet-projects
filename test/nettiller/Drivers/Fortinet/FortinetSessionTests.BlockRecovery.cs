// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

public partial class FortinetSessionTests
{
	#region Sending configuration lines

	/// <summary>
	/// Verifies the in-session rollback case: a push that dies in the middle of an edit (the device never answers a line) leaves the block open, and the
	/// inverse lines that the caller then sends on the same session start with an <c>abort</c>, so they run at the top level. Without it they would be typed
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
	/// top level. Without the mark they would be typed into the open edit, where the closing <c>end</c> applies the half-entered edit too.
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
	/// restores the console output mode. Without the look after the fourth abort the block would be reported as still open, and the restore skipped.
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
	/// mark the result of the abort would be dropped, and the session would claim to know where the shell is.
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
	/// the cancellation would leave the driver believing the block was closed, and the lines would be typed into it.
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
}

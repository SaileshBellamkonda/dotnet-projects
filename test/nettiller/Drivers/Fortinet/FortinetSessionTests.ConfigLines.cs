// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

public partial class FortinetSessionTests
{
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

	#endregion
}

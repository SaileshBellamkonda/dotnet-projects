// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// Tests of <see cref="DeviceConfigException.LineIndex"/> and <see cref="DeviceConfigException.RetainedLineCount"/> on the <c>fortinet</c> driver: after a rejected line the
/// driver aborts the open block, which discards the lines of that block, so the lines the device still holds are the ones before the outermost block that was open.
/// </summary>
/// <remarks>
/// The scripted device holds the lines of a block until the block ends, like FortiOS, and that model is what these tests check the count against; it is not verified against a
/// real FortiGate.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class FortinetRetainedLineCountTests
{
	private const string ERROR_PATTERN = "command parse error";

	private const string REJECTED = "set bogus 1";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>Gets the depth cases: the lines (the last one is rejected), the index of the rejected line, and how many lines are left after the abort.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string[], int, int> DepthCases() => new()
	{
		// No block open: every earlier line (none here) is on the device.
		{ [REJECTED], 0, 0 },

		// The rejected line is inside an edit inside a config block that the send opened: nothing before it survives.
		{ ["config system interface", "edit port1", "set alias x", REJECTED], 3, 0 },

		// A block that ended with end before the block that held the rejected line stays applied.
		{ ["config system dns", "set primary 1.1.1.1", "end", "config system interface", "edit port1", REJECTED], 5, 3 },

		// A next closes the edit, but the config block around it is still open: an abort discards the earlier entries too.
		{ ["config system interface", "edit port1", "set alias x", "next", "edit port2", REJECTED], 5, 0 },

		// Two complete blocks, then a third that holds the rejected line.
		{ ["config system interface", "edit port1", "set alias x", "next", "end", "config system dns", "set primary 1.1.1.1", REJECTED], 7, 5 },

		// A block that was opened and closed has no effect on the count, whatever it held.
		{ ["config system dns", "set primary 1.1.1.1", "end", "config system dns", "set secondary 1.0.0.1", "end", REJECTED], 6, 6 },
	};

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, FortinetScript Device)> OpenAsync(Action<FortinetScript>? configure = null)
	{
		FortinetScript device = new();
		device.RejectedConfig.Add(REJECTED);
		configure?.Invoke(device);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		return (session, transport, device);
	}

	/// <summary>
	/// Verifies the count for each depth case, together with the index of the rejected line and the state of the device: the aborted block is not applied.
	/// </summary>
	/// <param name="lines">The lines of the send; the last one is rejected.</param>
	/// <param name="expectedIndex">The index of the rejected line.</param>
	/// <param name="expectedRetained">How many leading lines the device still holds.</param>
	[Theory]
	[MemberData(nameof(DepthCases))]
	public async Task SendConfigAsync_AfterARejectedLine_CountsTheLinesBeforeTheOutermostOpenBlock(string[] lines, int expectedIndex, int expectedRetained)
	{
		// Arrange
		(DeviceSession session, _, FortinetScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		int appliedAfterOpen = device.AppliedConfig.Count;

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(lines, new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));

		// Assert
		Assert.Equal(expectedIndex, exception.LineIndex);
		Assert.Equal(expectedRetained, exception.RetainedLineCount);
		Assert.False(device.InBlock);
		Assert.Empty(device.PendingConfig);

		// What the device applied is exactly the retained lines that are not attribute lines outside a block (the blocks that ended), so the count matches the device.
		Assert.Equal(expectedRetained, device.AppliedConfig.Count - appliedAfterOpen);
	}

	/// <summary>
	/// Verifies the count when a sub-table is opened inside an edit and closed again: the nested end closes only the inner block, so the outer block is still open at the
	/// rejected line, and a complete nesting that is closed leaves the count at the lines before the next block.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithNestedBlocks_FollowsTheNesting()
	{
		// Arrange
		(DeviceSession openInside, _, _) = await OpenAsync(static device => device.SubTables.Add("sub"));
		await using DeviceSession insideScope = openInside;
		(DeviceSession closed, _, FortinetScript closedDevice) = await OpenAsync(static device => device.SubTables.Add("sub"));
		await using DeviceSession closedScope = closed;
		int appliedAfterOpen = closedDevice.AppliedConfig.Count;
		ConfigOptions options = new() { ErrorPattern = ERROR_PATTERN };

		// Act
		DeviceConfigException stillOpen = await Assert.ThrowsAsync<DeviceConfigException>(
			() => openInside.SendConfigAsync(["config system interface", "edit port1", "config sub", "set x 1", "end", REJECTED], options, Ct));
		DeviceConfigException nestedClosed = await Assert.ThrowsAsync<DeviceConfigException>(
			() => closed.SendConfigAsync(["config router static", "edit 1", "config sub", "end", "next", "end", "config system dns", REJECTED], options, Ct));

		// Assert
		Assert.Equal(5, stillOpen.LineIndex);
		Assert.Equal(0, stillOpen.RetainedLineCount);
		Assert.Equal(7, nestedClosed.LineIndex);
		Assert.Equal(6, nestedClosed.RetainedLineCount);
		Assert.Equal(6, closedDevice.AppliedConfig.Count - appliedAfterOpen);
	}

	/// <summary>
	/// Verifies that the count is set on the same exception instance that the session declared harmless: replacing it would make the shell state unknown for the caller.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterTheAbort_KeepsTheShellStateKnown()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenAsync();
		await using DeviceSession scope = session;

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["config system interface", "edit port1", "set alias x", REJECTED], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));
		session.NoteOperationFailure(exception);

		// Assert
		Assert.Equal(0, exception.RetainedLineCount);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the count is not known when the abort got no answer: the block may still be open, and a later <c>end</c> could apply it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheAbortGetsNoAnswer_LeavesTheCountUnknown()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("abort\n", string.Empty);

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["config system interface", "edit port1", REJECTED], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));

		// Assert
		Assert.Equal(2, exception.LineIndex);
		Assert.Null(exception.RetainedLineCount);
	}

	/// <summary>
	/// Verifies that the count is not known when the send began inside a block that an earlier send left open: how deep the shell was is not known.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheSendBeganInsideAnOpenBlock_LeavesTheCountUnknown()
	{
		// Arrange
		(DeviceSession session, _, FortinetScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		await session.SendConfigAsync(["config system interface", "edit port1"], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct);
		bool blockWasOpen = device.InBlock;

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync([REJECTED], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));

		// Assert
		Assert.True(blockWasOpen);
		Assert.Equal(0, exception.LineIndex);
		Assert.Null(exception.RetainedLineCount);
	}

	/// <summary>
	/// Verifies that a line of the send that is itself an abort makes the count unknown: it discarded lines that are not the last ones, so a leading count no longer describes the device.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheSendContainsItsOwnAbort_LeavesTheCountUnknown()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenAsync();
		await using DeviceSession scope = session;

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["config system interface", "abort", "config system interface", REJECTED], new ConfigOptions { ErrorPattern = ERROR_PATTERN }, Ct));

		// Assert
		Assert.Equal(3, exception.LineIndex);
		Assert.Null(exception.RetainedLineCount);
	}

	/// <summary>
	/// Verifies the count when the caller asked to stay where it is: no abort runs now, the block stays open, and the count is the one the abort of the next send leaves.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithExitConfigModeOff_CountsWhatTheNextSendsAbortLeaves()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, FortinetScript device) = await OpenAsync();
		await using DeviceSession scope = session;

		// Act
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["config system interface", "edit port1", REJECTED], new ConfigOptions { ErrorPattern = ERROR_PATTERN, ExitConfigMode = false }, Ct));

		// Assert
		Assert.Equal(2, exception.LineIndex);
		Assert.Equal(0, exception.RetainedLineCount);
		Assert.DoesNotContain("abort\n", transport.Writes);
		Assert.True(device.InBlock);
	}

	/// <summary>Gets the abbreviation cases: the lines (the last one is rejected), the index of the rejected line, and the count, or <see langword="null"/> when it is not known.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string[], int, int?> AbbreviationCases() => new()
	{
		// FortiOS accepts command abbreviations; a first word that may be a block command in disguise makes the depth unknown.
		{ ["conf system dns", "set primary 1.1.1.1", REJECTED], 2, null },
		{ ["config system interface", "ed port1", "set alias x", REJECTED], 3, null },
		{ ["config system dns", "set primary 1.1.1.1", "en", REJECTED], 3, null },
		{ ["config system interface", "edit port1", "nex", REJECTED], 3, null },
		{ ["config system interface", "edit port1", "abo", REJECTED], 3, null },
		{ ["config system dns", "ex", REJECTED], 2, null },
		{ ["qu", REJECTED], 1, null },
		{ ["CONF system dns", REJECTED], 1, null },
		{ ["config system dns", "set primary 1.1.1.1", "end", "  Ed port1", REJECTED], 4, null },

		// A first word that only starts with a keyword, a single character, and the other verbs are followed as before.
		{ ["configure x", "set a 1", REJECTED], 2, 2 },
		{ ["c", "e", "n", REJECTED], 3, 3 },
		{ ["set primary 1.1.1.1", "unset x", "show system status", "get system status", "select 1", "append x 1", "delete 1", "purge", "rename a to b", "clone a to b", "move 1 after 2", REJECTED], 11, 11 },

		// Only the lines before the rejected one are looked at.
		{ [REJECTED, "conf system dns"], 0, 0 },

		// The exact commands are still followed, in any case.
		{ ["CONFIG system dns", "set primary 1.1.1.1", "END", REJECTED], 3, 3 },
	};

	/// <summary>
	/// Verifies that asking for the prompt to be stripped does not hide the block state: the second send, rejected after a first one that ended at the top level, still gets a
	/// count.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterASendThatStrippedThePrompt_StillCountsTheLinesOfARejectedSend()
	{
		// Arrange
		(DeviceSession session, _, FortinetScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		ConfigOptions options = new() { ErrorPattern = ERROR_PATTERN, StripPrompt = true };

		// Act
		ConfigResult first = await session.SendConfigAsync(["config system dns", "set primary 1.1.1.1", "end"], options, Ct);
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["config system dns", "set primary 1.1.1.1", "end", "config system interface", "edit port1", REJECTED], options, Ct));

		// Assert
		Assert.Equal(5, exception.LineIndex);
		Assert.Equal(3, exception.RetainedLineCount);
		Assert.False(device.InBlock);
		Assert.EndsWith("end", first.Output.TrimEnd(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the stripped prompt is still what the caller gets: the result of a send with the option holds no prompt line, and the result of one without it keeps it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithStripPrompt_ReturnsTheOutputWithoutThePrompt()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenAsync();
		await using DeviceSession scope = session;
		string[] lines = ["config system dns", "set primary 1.1.1.1", "end"];

		// Act
		ConfigResult stripped = await session.SendConfigAsync(lines, new ConfigOptions { StripPrompt = true }, Ct);
		ConfigResult kept = await session.SendConfigAsync(lines, new ConfigOptions(), Ct);

		// Assert
		Assert.Equal(session.StripPrompt(kept.Output), stripped.Output);
		Assert.NotEqual(kept.Output, stripped.Output);
	}

	/// <summary>
	/// Verifies that reading the block state from the unstripped prompt keeps it fail-closed: a send with the option that leaves a block open is followed by a rejected send whose
	/// count is unknown, because that send began inside the block.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_AfterAStrippedSendThatLeftABlockOpen_LeavesTheCountUnknown()
	{
		// Arrange
		(DeviceSession session, _, _) = await OpenAsync();
		await using DeviceSession scope = session;
		ConfigOptions options = new() { ErrorPattern = ERROR_PATTERN, StripPrompt = true };

		// Act
		_ = await session.SendConfigAsync(["config system interface", "edit port1"], options, Ct);
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["set alias x", REJECTED], options, Ct));

		// Assert
		Assert.Equal(1, exception.LineIndex);
		Assert.Null(exception.RetainedLineCount);
	}

	/// <summary>
	/// Verifies that the retained-line-count logic is unchanged when the send relies on the driver's own
	/// <see cref="DeviceDriver.DefaultErrorPattern"/> (default error patterns per platform) instead of an <see cref="ConfigOptions.ErrorPattern"/> the
	/// caller supplies: <see cref="DeviceDriver.ResolveErrorPattern"/> resolves the effective pattern once, before this abort/count logic ever runs, so a
	/// default-supplied pattern is not special-cased.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithNoErrorPatternOfItsOwn_UsesTheDriverDefaultAndCountsTheSameWay()
	{
		// Arrange
		(DeviceSession session, _, FortinetScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		int appliedAfterOpen = device.AppliedConfig.Count;
		string[] lines = ["config system dns", "set primary 1.1.1.1", "end", "config system interface", "edit port1", REJECTED];

		// Act: null options, the same as every other Fortinet "happy path" send in this file, but this line is rejected.
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(lines, null, Ct));

		// Assert: the same index, retained count, and applied lines as the explicit-ErrorPattern row of DepthCases for these lines.
		Assert.Equal("command parse error", exception.MatchedError);
		Assert.Equal(5, exception.LineIndex);
		Assert.Equal(3, exception.RetainedLineCount);
		Assert.False(device.InBlock);
		Assert.Empty(device.PendingConfig);
		Assert.Equal(3, device.AppliedConfig.Count - appliedAfterOpen);
	}

	/// <summary>
	/// Verifies the explicit opt-out: an empty <see cref="ConfigOptions.ErrorPattern"/> turns detection off even though the driver has a default, so the
	/// rejected line reads as accepted.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithEmptyErrorPattern_DoesNotUseTheDriverDefault()
	{
		// Arrange
		(DeviceSession session, _, FortinetScript device) = await OpenAsync();
		await using DeviceSession scope = session;
		string[] lines = ["config system interface", "edit port1", REJECTED];

		// Act
		ConfigResult result = await session.SendConfigAsync(lines, new ConfigOptions { ErrorPattern = string.Empty }, Ct);

		// Assert
		Assert.False(result.ErrorDetected);
		Assert.Contains("command parse error", result.Output, StringComparison.Ordinal);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Unit tests of the in-session rollback of <see cref="NetTillerConfigSteps"/>: when it runs (only after a configuration line was written), what
/// it reports (structurally, in a result and in the reason of a failure), how it shares the step deadline, and that a push that fails after
/// its lines were sent is reported in the failure log.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerConfigRollbackTests
{
	private static readonly string[] _lines = ["interface Gi0/1", "description uplink"];
	private static readonly string[] _rollback = ["interface Gi0/1", "no description"];

	private static NetTillerConfigSteps Configs(FakeNetTillerClient client, CapturingLogger? logger = null, ManualTimeProvider? time = null, string deviceType = "cisco_ios")
	{
		NetTillerStepExecutor executor = TestHarness.Executor(coreOptions: TestHarness.CoreOptions(o => o.DeviceType = deviceType), timeProvider: time, logger: logger);
		return new NetTillerConfigSteps(client, new ClientDeviceRunner(client), executor);
	}

	private static async Task<StepFailureException> ThrowsFailureAsync(Func<Task> action)
		=> await Assert.ThrowsAsync<StepFailureException>(action).ConfigureAwait(true);

	private static Task<ConfigResult> Accept() => Task.FromResult(new ConfigResult { Output = "ok" });

	private static Task<ConfigResult> Reject() => Task.FromResult(new ConfigResult { Output = "% Invalid", ErrorDetected = true, ErrorLine = "bogus" });

	#region What Core reports the device still holds (a discarded candidate, a FortiOS block that was aborted)

	private static readonly string[] _threeLines = ["set a", "set b", "set c"];

	private const string JUNOS = "juniper_junos";
	private const string FORTINET = "fortinet";
	private const string ERROR_PATTERN = "^error";

	// The message of a mode failure that a test raises itself: the tests assert how the failure is mapped, not a sentence.
	private const string MODE_PROBLEM = "mode problem";

	// Core's rejection of the line at lineIndex: the lines the send wrote are the ones up to and including it. The rollback's own send (the request's rollback list) is accepted.
	private static FakeNetTillerClient Rejecting(int lineIndex, int? retainedLineCount)
		=> new()
		{
			OnSendConfig = (_, lines, _) => ReferenceEquals(lines, _rollback)
				? Accept()
				: throw new DeviceConfigException("x") { Command = lines[lineIndex], MatchedError = "error", LineIndex = lineIndex, RetainedLineCount = retainedLineCount },
			LinesSentFor = (_, lines) => ReferenceEquals(lines, _rollback) ? lines.Count : lineIndex + 1,
		};

	// A rejection of the last of the three lines with the position and the count exactly as given (which Rejecting cannot express: it derives the command from the index).
	private static FakeNetTillerClient RejectingWithout(int? lineIndex, int? retainedLineCount)
	{
		int call = 0;
		return new FakeNetTillerClient
		{
			OnSendConfig = (_, _, _) => ++call == 1
				? throw new DeviceConfigException("x") { Command = "set c", MatchedError = "error", LineIndex = lineIndex, RetainedLineCount = retainedLineCount }
				: Accept(),
			LinesSentFor = (number, lines) => number == 1 ? 3 : lines.Count,
		};
	}

	/// <summary>
	/// Verifies that a rejected line after a confirmed discard of the candidate (Junos, <see cref="DeviceConfigOptions.DiscardCandidateOnError"/>; Core reports that
	/// the device holds none of the lines) is returned as a rejection of an untouched device: no inverse-line rollback runs (the inverse lines would act on
	/// configuration the change never touched), the result reports that the device holds none of the lines, and the flag reached Core.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RejectedLineAfterAConfirmedDiscard_RunsNoRollbackAndReportsNothingHeld()
	{
		// Arrange
		FakeNetTillerClient client = Rejecting(lineIndex: 2, retainedLineCount: 0);
		NetTillerConfigSteps steps = Configs(client, deviceType: JUNOS);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_threeLines)
		{
			Options = DeviceConfigOptions.CommitAfter | DeviceConfigOptions.DiscardCandidateOnError,
			ErrorPattern = ERROR_PATTERN,
			RollbackCommands = _rollback,
		}, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.False(result.RollbackAttempted);
		Assert.False(result.RolledBack);
		Assert.Equal(0, result.RetainedLineCount);
		Assert.Equal(3, result.LinesSent);
		(_, _, ConfigOptions? sent) = Assert.Single(client.Configs);
		Assert.True(sent!.DiscardCandidateOnError);
		Assert.True(sent.CommitAfter);
		Assert.Equal(ERROR_PATTERN, sent.ErrorPattern);
	}

	/// <summary>
	/// Verifies that the same rejection, raised because the request asked for an exception, is a plain <c>[NT:ConfigRejected]</c>: no rollback token, no partial
	/// token (the device holds none of the lines), and a message that says why the rollback commands were not run instead of claiming that no line was accepted.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RaisedRejectionAfterAConfirmedDiscard_IsAPlainConfigRejected()
	{
		// Arrange
		FakeNetTillerClient client = Rejecting(lineIndex: 2, retainedLineCount: 0);
		NetTillerConfigSteps steps = Configs(client, deviceType: JUNOS);

		// Act
		StepFailureException withRollback = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_threeLines)
		{
			Options = DeviceConfigOptions.CommitAfter | DeviceConfigOptions.DiscardCandidateOnError | DeviceConfigOptions.OnErrorRaiseException,
			ErrorPattern = ERROR_PATTERN,
			RollbackCommands = _rollback,
		}, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException withoutRollback = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_threeLines)
		{
			Options = DeviceConfigOptions.CommitAfter | DeviceConfigOptions.DiscardCandidateOnError | DeviceConfigOptions.OnErrorRaiseException,
			ErrorPattern = ERROR_PATTERN,
		}, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConfigRejected] The device rejected the configuration line 'set c'. The device holds none of the configuration lines that came before the rejected one (the candidate configuration was discarded, or the open block was aborted), so the rollback commands were not run.", withRollback.Message);
		Assert.Equal("[NT:ConfigRejected] The device rejected the configuration line 'set c'.", withoutRollback.Message);
		Assert.All((StepFailureException[])[withRollback, withoutRollback], static failure =>
		{
			Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
			Assert.False(NetTillerFailure.IsPartiallyApplied(failure));
		});
		Assert.Equal(2, client.Configs.Count);
	}

	/// <summary>
	/// Verifies that a discard that failed midway (Core could not establish what the device holds: the count is unknown) sends no inverse line into a shell in an unknown
	/// state, reports the count as unknown (never as zero), and says that the device may hold part of the change.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RejectedLineWithAnUnknownRetainedCount_RunsNoRollbackAndSaysThePartialState()
	{
		// Arrange
		FakeNetTillerClient client = Rejecting(lineIndex: 2, retainedLineCount: null);
		NetTillerConfigSteps steps = Configs(client, deviceType: JUNOS);
		DeviceConfigRequestV2 request = new(_threeLines) { Options = DeviceConfigOptions.CommitAfter | DeviceConfigOptions.DiscardCandidateOnError, ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException raised = await ThrowsFailureAsync(() => steps.SendConfigV2Async(request with { Options = request.Options | DeviceConfigOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.False(result.RollbackAttempted);
		Assert.Null(result.RetainedLineCount);
		Assert.Equal(3, result.LinesSent);
		Assert.Equal("[NT:ConfigRejected] [NT:Rollback=Unknown] [NT:Partial=Yes] The device rejected the configuration line 'set c'. What the device holds after the rejection could not be established, so the rollback commands were not run and the device may hold part of the change. Read its configuration to verify it.", raised.Message);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(raised));
		Assert.Equal(2, client.Configs.Count);
	}

	/// <summary>
	/// Verifies that the retained count of FortiOS after the abort of an open block gates the rollback: when the device holds lines from before the outermost block the
	/// rollback runs (with the request's commands sent whole, never trimmed to the count, so the caller's list has to be safe to run for a prefix of the change) and the
	/// result reports the count; when it holds none (the whole change was inside the block that the abort discarded) no rollback runs and the failure is not partial, where
	/// the line index alone (every line before the rejected one accepted) would run inverse lines for configuration that was never applied.
	/// </summary>
	/// <param name="retained">The count Core reports.</param>
	/// <param name="expectedRollbackRuns">Whether the rollback commands are sent.</param>
	[Theory]
	[InlineData(1, true)]
	[InlineData(0, false)]
	public async Task SendConfigV2Async_FortinetAfterAnAbortedBlock_GatesTheRollbackOnTheRetainedCount(int retained, bool expectedRollbackRuns)
	{
		// Arrange
		FakeNetTillerClient client = Rejecting(lineIndex: 2, retainedLineCount: retained);
		NetTillerConfigSteps steps = Configs(client, deviceType: FORTINET);
		DeviceConfigRequestV2 request = new(_threeLines) { ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException raised = await ThrowsFailureAsync(() => steps.SendConfigV2Async(request with { Options = DeviceConfigOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(expectedRollbackRuns, result.RollbackAttempted);
		Assert.Equal(expectedRollbackRuns, result.RolledBack);
		Assert.Equal(retained, result.RetainedLineCount);
		Assert.Equal(expectedRollbackRuns ? NetTillerRollbackOutcome.RolledBack : NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(raised));
		Assert.False(NetTillerFailure.IsPartiallyApplied(raised));
		Assert.Equal(expectedRollbackRuns ? 4 : 2, client.Configs.Count);
		if (expectedRollbackRuns)
		{
			// The count decided only that the rollback runs: the request's list goes out whole, not cut down to the one line the device holds.
			Assert.Equal(_rollback, client.Configs[1].Lines);
		}
	}

	#region A private candidate (IOS-XR, VyOS, Huawei VRPv8, Nokia SR Linux) holds nothing after a rejection

	// Core's refusal of the commit step: no line index, the commit's own command, and every line of the change written.
	private static FakeNetTillerClient RefusingTheCommit(int linesWritten)
		=> new()
		{
			OnSendConfig = (_, lines, _) => ReferenceEquals(lines, _rollback)
				? Accept()
				: throw new DeviceConfigException("The commit failed; the device reported errors.") { Command = "commit" },
			LinesSentFor = (_, lines) => ReferenceEquals(lines, _rollback) ? lines.Count : linesWritten,
		};

	/// <summary>
	/// Verifies that a rejected first line on such a platform reports a retained count of zero and is told from a discard of accepted lines: nothing was accepted, so no
	/// rollback runs and the failure says so with the message of an untouched device.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_PrivateCandidatePlatformRejectsTheFirstLine_ReportsZeroAndRunsNoRollback()
	{
		// Arrange
		FakeNetTillerClient client = Rejecting(lineIndex: 0, retainedLineCount: 0);
		NetTillerConfigSteps steps = Configs(client, deviceType: "cisco_xr");
		DeviceConfigRequestV2 request = new(_threeLines) { Options = DeviceConfigOptions.CommitAfter | DeviceConfigOptions.OnErrorRaiseException, ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback };

		// Act
		StepFailureException raised = await ThrowsFailureAsync(() => steps.SendConfigV2Async(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request with { Options = DeviceConfigOptions.CommitAfter }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(0, result.RetainedLineCount);
		Assert.Equal(1, result.LinesSent);
		Assert.False(result.RollbackAttempted);
		Assert.Contains("No configuration line had been accepted by the device", raised.Message, StringComparison.Ordinal);
		Assert.False(NetTillerFailure.IsPartiallyApplied(raised));
	}

	/// <summary>
	/// Verifies that a platform whose configuration applies as the lines are entered (IOS) is unchanged: a rejected later line keeps the line-count reading (no count is
	/// reported when Core reported none), the rollback runs, and the failure is partial.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_PlatformWithoutACandidate_KeepsTheLineCountReading()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, lines, _) => ReferenceEquals(lines, _rollback) ? Accept() : Reject(), LinesSentFor = (_, lines) => ReferenceEquals(lines, _rollback) ? lines.Count : 2 };
		NetTillerConfigSteps steps = Configs(client, deviceType: "cisco_ios");
		DeviceConfigRequestV2 request = new(_lines) { RollbackCommands = _rollback };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.Null(result.RetainedLineCount);
		Assert.Equal(2, result.LinesSent);
		Assert.True(result.RollbackAttempted);
		Assert.True(result.RolledBack);
	}

	#endregion

	/// <summary>
	/// Verifies that a rejection of the first line reports a count of zero without reading it as a discard: nothing was accepted, so the message is the one of an
	/// untouched device.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RejectedFirstLineWithACount_IsNotReadAsADiscard()
	{
		// Arrange
		FakeNetTillerClient client = Rejecting(lineIndex: 0, retainedLineCount: 0);
		NetTillerConfigSteps steps = Configs(client, deviceType: JUNOS);

		// Act
		StepFailureException raised = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_threeLines)
		{
			Options = DeviceConfigOptions.CommitAfter | DeviceConfigOptions.DiscardCandidateOnError | DeviceConfigOptions.OnErrorRaiseException,
			ErrorPattern = ERROR_PATTERN,
			RollbackCommands = _rollback,
		}, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConfigRejected] The device rejected the configuration line 'set a'. No configuration line had been accepted by the device, so the rollback commands were not run.", raised.Message);
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that the position that Core reports decides which line was rejected, not the command text: here the exception names the line before the last one, but Core says
	/// that the last line (index 2) was the rejected one, so two lines are held and three were written (the comparison of the command with the last line that this replaced read
	/// the whole send as accepted).
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RejectionWithALineIndex_IsNotGuessedFromTheCommandText()
	{
		// Arrange: the rejection names 'set b' (the line before the last one) as its command, but Core says the rejected line is the last one (index 2).
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw new DeviceConfigException("x") { Command = "set b", LineIndex = 2, RetainedLineCount = 2 },
			LinesSentFor = static (_, lines) => lines.Count,
		};
		NetTillerConfigSteps steps = Configs(client, deviceType: JUNOS);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_threeLines) { Options = DeviceConfigOptions.CommitAfter }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert: two lines accepted, the rejected one is the third; the command comparison alone read the whole send as accepted and reported no count (the test below tells
		// the two readings apart by the number of lines sent as well).
		Assert.Equal(2, result.RetainedLineCount);
		Assert.Equal(3, result.LinesSent);
	}

	/// <summary>
	/// Verifies that a single line that Core reports as rejected (line index 0) is a rejected first line even though the exception names another command (here the commit): the
	/// position decides, not the command text, so nothing was accepted, the result reports one line sent (reading it as a commit that was refused after the only line would
	/// report none and run the rollback over a device that was never touched).
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RejectedOnlyLineNamedAsTheCommit_IsARejectedFirstLineNotACommitRefusal()
	{
		// Arrange: the exception names 'commit', which the command comparison would take for the refusal of the commit after the only line; Core says line 0 was rejected.
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw new DeviceConfigException("x") { Command = "commit", LineIndex = 0, RetainedLineCount = null },
			LinesSentFor = static (_, _) => 1,
		};
		NetTillerConfigSteps steps = Configs(client, deviceType: JUNOS);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(["set a"]) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = _rollback }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.False(result.RollbackAttempted);
		Assert.Equal(1, result.LinesSent);
		Assert.Null(result.RetainedLineCount);
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that a retained count that no device could hold (negative, or above the index of the rejected line, which is the most lines that can be held) is read as unknown
	/// and fails closed: no rollback runs, the count is reported as unknown (never the raw value, never a clamped one), and the failure says that the device may hold part of the
	/// change, where clamping a negative count to zero read as "the device holds none" and ended the push with neither a rollback nor a partial flag.
	/// </summary>
	/// <param name="retained">The count Core reports.</param>
	[Theory]
	[InlineData(-1)]
	[InlineData(int.MinValue)]
	[InlineData(3)]
	public async Task SendConfigV2Async_RejectedLineWithAnOutOfRangeRetainedCount_IsReadAsUnknown(int retained)
	{
		// Arrange
		FakeNetTillerClient client = Rejecting(lineIndex: 2, retainedLineCount: retained);
		NetTillerConfigSteps steps = Configs(client, deviceType: JUNOS);
		DeviceConfigRequestV2 request = new(_threeLines) { Options = DeviceConfigOptions.CommitAfter, ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException raised = await ThrowsFailureAsync(() => steps.SendConfigV2Async(request with { Options = request.Options | DeviceConfigOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.False(result.RollbackAttempted);
		Assert.Null(result.RetainedLineCount);
		Assert.Equal(3, result.LinesSent);
		Assert.Equal("[NT:ConfigRejected] [NT:Rollback=Unknown] [NT:Partial=Yes] The device rejected the configuration line 'set c'. What the device holds after the rejection could not be established, so the rollback commands were not run and the device may hold part of the change. Read its configuration to verify it.", raised.Message);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(raised));
		Assert.True(NetTillerFailure.IsPartiallyApplied(raised));
		Assert.Equal(2, client.Configs.Count);
	}

	/// <summary>
	/// Verifies that a negative retained count on a rejection that carries no line index (a custom client) is read as absent, not as zero: two lines were accepted, so
	/// the rollback runs, where clamping it to zero read as "nothing accepted" and skipped the rollback of a push that had left two lines on the device.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_NegativeRetainedCountWithoutALineIndex_IsReadAsAbsent()
	{
		// Arrange
		FakeNetTillerClient client = RejectingWithout(lineIndex: null, retainedLineCount: -1);
		NetTillerConfigSteps steps = Configs(client, deviceType: FORTINET);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_threeLines) { ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.True(result.RollbackAttempted);
		Assert.True(result.RolledBack);
		Assert.Null(result.RetainedLineCount);
		Assert.Equal(3, result.LinesSent);
		Assert.Equal(_rollback, client.Configs[1].Lines);
	}

	/// <summary>
	/// Verifies that a line index outside the lines of the send (negative, or the count of the lines) is read as absent and never as the rejection of the first line: the
	/// rejection is then told from the command it names, so the two accepted lines are rolled back, where a negative index was clamped to line zero and read as "nothing accepted".
	/// </summary>
	/// <param name="lineIndex">The line index Core reports.</param>
	[Theory]
	[InlineData(-1)]
	[InlineData(3)]
	public async Task SendConfigV2Async_OutOfRangeLineIndex_IsReadAsAbsent(int lineIndex)
	{
		// Arrange
		FakeNetTillerClient client = RejectingWithout(lineIndex, retainedLineCount: null);
		NetTillerConfigSteps steps = Configs(client, deviceType: FORTINET);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_threeLines) { ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.True(result.RollbackAttempted);
		Assert.True(result.RolledBack);
		Assert.Null(result.RetainedLineCount);
		Assert.Equal(_rollback, client.Configs[1].Lines);
	}

	/// <summary>
	/// Verifies that a candidate that already holds uncommitted changes (Core refuses the send after it connected, before the first line: nothing written, nothing
	/// discarded) is an <c>[NT:Unsupported]</c> failure that no retry can fix, with no rollback, and that its message never quotes what is pending.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_DirtyCandidate_IsUnsupportedWithNoRollback()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw new DeviceUnsupportedException("The candidate configuration of device type 'juniper_junos' already holds uncommitted changes, so the send was refused before any configuration line was written and nothing was discarded."),
			LinesSentFor = static (_, _) => 0,
		};
		NetTillerConfigSteps steps = Configs(client, deviceType: JUNOS);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_threeLines)
		{
			Options = DeviceConfigOptions.CommitAfter | DeviceConfigOptions.DiscardCandidateOnError,
			ErrorPattern = ERROR_PATTERN,
			RollbackCommands = _rollback,
		}, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported] The candidate configuration of device type 'juniper_junos' already holds uncommitted changes", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.False(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Single(client.Configs);
	}

	#endregion
}

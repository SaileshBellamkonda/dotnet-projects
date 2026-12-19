// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// The rollback of a push on the platforms of the vendor families: a shared candidate that outlives the session (Junos, PAN-OS), a private candidate that leaving configuration mode discards (IOS-XR, VyOS, Huawei
/// VRPv8, Nokia SR Linux), and a commit line among the lines of the push.
/// </summary>
public sealed partial class NetTillerConfigRollbackTests
{
	/// <summary>
	/// Verifies that a rollback whose lines only reached the candidate configuration of a commit-model platform whose candidate is private to the session is reported as attempted and failed,
	/// so the failure's token never claims a rollback that is not in effect.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RollbackOnACommitModelPlatform_IsReportedAsAttemptedButNotInEffect()
	{
		// Arrange
		int call = 0;
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => ++call == 1 ? throw new DeviceReadTimeoutException("prompt lost") : Accept() };
		NetTillerConfigSteps steps = Configs(client, deviceType: "cisco_xr");

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = _rollback }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout] [NT:Rollback=Failed] [NT:Partial=Yes] prompt lost", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.True(NetTillerFailure.IsRollbackAttempted(failure));
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
	}

	/// <summary>
	/// Verifies that when the discard a request asked for could not be confirmed (Core still reports the lines before the rejected one) no rollback line is sent, and that the
	/// failure says that the device may hold part of the change.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RejectedLineWithAnUnconfirmedDiscard_SendsNoRollbackLine()
	{
		// Arrange
		FakeNetTillerClient client = Rejecting(lineIndex: 2, retainedLineCount: 2);
		NetTillerConfigSteps steps = Configs(client, deviceType: JUNOS);
		DeviceConfigOptions flags = DeviceConfigOptions.CommitAfter | DeviceConfigOptions.DiscardCandidateOnError;

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_threeLines) { Options = flags, ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException raised = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_threeLines) { Options = flags | DeviceConfigOptions.OnErrorRaiseException, ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.False(result.RollbackAttempted);
		Assert.False(result.RolledBack);
		Assert.Equal(2, result.RetainedLineCount);
		Assert.Contains("DiscardCandidateOnError", raised.Message, StringComparison.Ordinal);
		Assert.False(NetTillerFailure.IsRollbackAttempted(raised));
		Assert.True(NetTillerFailure.IsPartiallyApplied(raised));
		Assert.Equal(2, client.Configs.Count);
		Assert.All(client.Configs, sent => Assert.NotEqual(_rollback, sent.Lines));
	}

	/// <summary>
	/// Verifies that on a shared candidate a push that fails before its commit is undone by the automatic discard of Core, whether or not the request has rollback lines: the first send keeps automatic
	/// rollback on, Core's confirmed discard (a retained count of zero) is the whole undo, and the inverse lines are neither sent nor committed.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	[Theory]
	[InlineData(JUNOS)]
	[InlineData("paloalto_panos")]
	public async Task SendConfigV2Async_RollbackLinesOnASharedCandidateAfterAConfirmedDiscard_AreNotSent(string deviceType)
	{
		// Arrange
		FakeNetTillerClient client = Rejecting(lineIndex: 2, retainedLineCount: 0);
		NetTillerConfigSteps steps = Configs(client, deviceType: deviceType);
		DeviceConfigRequestV2 request = new(_threeLines) { Options = DeviceConfigOptions.CommitAfter, ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(client.Configs[0].Options!.AutomaticRollback);
		_ = Assert.Single(client.Configs);
		Assert.True(result.ErrorDetected);
		Assert.Equal(0, result.RetainedLineCount);
		Assert.False(result.RolledBack);
		Assert.False(result.RollbackAttempted);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, result.Rollback);
	}

	/// <summary>
	/// Verifies that on a shared candidate that was not clean before the send (Core discarded nothing and still reports the lines before the rejected one) no inverse line is sent and nothing is committed:
	/// the outcome is unknown, the rollback is not attempted, and the failure says that the lines stay pending in the shared candidate and that it has to be read and discarded.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	[Theory]
	[InlineData(JUNOS)]
	[InlineData("paloalto_panos")]
	public async Task SendConfigV2Async_SharedCandidateThatWasNotClean_SendsNoInverseLinesAndSaysTheLinesArePending(string deviceType)
	{
		// Arrange
		FakeNetTillerClient client = Rejecting(lineIndex: 2, retainedLineCount: 2);
		NetTillerConfigSteps steps = Configs(client, deviceType: deviceType);
		DeviceConfigRequestV2 request = new(_threeLines) { Options = DeviceConfigOptions.CommitAfter, ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException raised = await ThrowsFailureAsync(() => steps.SendConfigV2Async(request with { Options = request.Options | DeviceConfigOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.False(result.RollbackAttempted);
		Assert.False(result.RolledBack);
		Assert.Null(result.RollbackError);
		Assert.Equal(2, result.RetainedLineCount);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, result.Rollback);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(raised));
		Assert.False(NetTillerFailure.IsRollbackAttempted(raised));
		Assert.True(NetTillerFailure.IsPartiallyApplied(raised));
		Assert.Contains("pending in the shared candidate", raised.Message, StringComparison.Ordinal);
		Assert.Contains("discard it", raised.Message, StringComparison.Ordinal);
		Assert.Equal(2, client.Configs.Count);
		Assert.All(client.Configs, sent => Assert.NotEqual(_rollback, sent.Lines));
	}

	/// <summary>
	/// Verifies that a failure that is not a rejection (a read that timed out after the lines were written, before any commit) is read the same way on a shared candidate: Core's discard is not confirmed, so the
	/// inverse lines are not sent and not committed, and the failure says that the lines may be pending in the shared candidate.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	[Theory]
	[InlineData(JUNOS)]
	[InlineData("paloalto_panos")]
	public async Task SendConfigV2Async_SharedCandidateAfterAFailureBeforeTheCommit_SendsNoInverseLines(string deviceType)
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => throw new DeviceReadTimeoutException("prompt lost") };
		NetTillerConfigSteps steps = Configs(client, deviceType: deviceType);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = _rollback }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout] [NT:Rollback=Unknown] [NT:Partial=Yes] prompt lost", failure.Message, StringComparison.Ordinal);
		Assert.Contains("pending in the shared candidate", failure.Message, StringComparison.Ordinal);
		Assert.False(NetTillerFailure.IsRollbackAttempted(failure));
		_ = Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that a commit the device refuses, which Core could not discard after (no retained count), leaves the lines pending on a shared candidate: the inverse lines are not sent and not committed.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_SharedCandidateThatRefusesTheCommitWithoutADiscard_SendsNoInverseLines()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => throw new DeviceConfigException("commit refused") { Command = "commit" } };
		NetTillerConfigSteps steps = Configs(client, deviceType: JUNOS);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_threeLines) { Options = DeviceConfigOptions.CommitAfter, ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.False(result.RollbackAttempted);
		Assert.False(result.RolledBack);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, result.Rollback);
		_ = Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that a failure after a confirmed commit (a result that says the push committed and still failed) is undone by the inverse lines, committed, with automatic rollback off for them: the whole change is live, so its
	/// inverse is safe, and on a shared candidate it takes effect only with a commit of its own.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	[Theory]
	[InlineData(JUNOS)]
	[InlineData("paloalto_panos")]
	public async Task SendConfigV2Async_RollbackLinesAfterAConfirmedCommitOnASharedCandidate_AreCommitted(string deviceType)
	{
		// Arrange
		FakeNetTillerClient client = SharedCandidateFailingAfterTheCommit(new ConfigResult { Output = "ok", Committed = true });
		NetTillerConfigSteps steps = Configs(client, deviceType: deviceType);
		DeviceConfigRequestV2 request = new(_threeLines) { Options = DeviceConfigOptions.CommitAfter, ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.RollbackAttempted);
		Assert.True(result.RolledBack);
		Assert.Null(result.RollbackError);
		Assert.Equal(NetTillerRollbackOutcome.RolledBack, result.Rollback);
		Assert.Equal(_rollback, client.Configs[1].Lines);
		Assert.True(client.Configs[1].Options!.CommitAfter);
		Assert.False(client.Configs[1].Options!.AutomaticRollback);
	}

	/// <summary>
	/// Verifies that a commit line that the device refused is no commit: on a shared candidate the lines before it are still pending, so no inverse line is sent or committed (the inverse of a line that was never
	/// sent would delete configuration that was live, and the commit would activate the pending lines).
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	[Theory]
	[InlineData(JUNOS)]
	[InlineData("paloalto_panos")]
	public async Task SendConfigV2Async_SharedCandidateThatRejectsTheCommitLine_SendsNoInverseLines(string deviceType)
	{
		// Arrange
		FakeNetTillerClient client = Rejecting(lineIndex: 1, retainedLineCount: 1);
		NetTillerConfigSteps steps = Configs(client, deviceType: deviceType);
		DeviceConfigRequestV2 request = new(["set a", "commit", "set c"]) { Options = DeviceConfigOptions.CommitAfter, ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException raised = await ThrowsFailureAsync(() => steps.SendConfigV2Async(request with { Options = request.Options | DeviceConfigOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.False(result.RollbackAttempted);
		Assert.False(result.RolledBack);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, result.Rollback);
		Assert.Contains("pending in the shared candidate", raised.Message, StringComparison.Ordinal);
		Assert.Equal(2, client.Configs.Count);
		Assert.All(client.Configs, sent => Assert.NotEqual(_rollback, sent.Lines));
	}

	/// <summary>
	/// Verifies that a commit line whose reply did not arrive is not known to have taken effect, so it is read like a refused one: no inverse line is sent or committed.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_SharedCandidateThatTimesOutOnTheCommitLine_SendsNoInverseLines()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw new DeviceReadTimeoutException("prompt lost"),
			LinesSentFor = (_, _) => 2,
		};
		NetTillerConfigSteps steps = Configs(client, deviceType: JUNOS);
		DeviceConfigRequestV2 request = new(["set a", "commit", "set c"]) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = _rollback };

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout] [NT:Rollback=Unknown] [NT:Partial=Yes] prompt lost", failure.Message, StringComparison.Ordinal);
		_ = Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that a commit line in the middle of the push rolls back nothing on a shared candidate: the lines before it are live and the ones after it are not, so the rollback lines, which are written for the whole
	/// change, would also remove what was never applied. The outcome is unknown and the failure says why, for a rejected later line and for one whose reply did not arrive.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	/// <param name="timesOut">Whether the later line times out instead of being rejected.</param>
	[Theory]
	[InlineData(JUNOS, false)]
	[InlineData(JUNOS, true)]
	[InlineData("paloalto_panos", false)]
	public async Task SendConfigV2Async_SharedCandidateWithACommitLineAmongTheLines_SendsNoRollbackLines(string deviceType, bool timesOut)
	{
		// Arrange
		string[] lines = ["set a", "commit", "set c"];
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, sent, _) => timesOut
				? throw new DeviceReadTimeoutException("prompt lost")
				: throw new DeviceConfigException("x") { Command = sent[2], MatchedError = "error", LineIndex = 2, RetainedLineCount = 2 },
			LinesSentFor = (_, sent) => sent.Count,
		};
		NetTillerConfigSteps steps = Configs(client, deviceType: deviceType);
		DeviceConfigRequestV2 request = new(lines) { Options = DeviceConfigOptions.CommitAfter, ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback };

		// Act
		StepFailureException raised = await ThrowsFailureAsync(() => steps.SendConfigV2Async(request with { Options = request.Options | DeviceConfigOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		DeviceConfigResultV2? result = timesOut ? null : await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Contains("[NT:Rollback=Unknown]", raised.Message, StringComparison.Ordinal);
		Assert.Contains("the lines before that commit stay live", raised.Message, StringComparison.Ordinal);
		Assert.All(client.Configs, sent => Assert.NotEqual(_rollback, sent.Lines));
		if (result is not null)
		{
			Assert.False(result.RollbackAttempted);
			Assert.False(result.RolledBack);
			Assert.Equal(NetTillerRollbackOutcome.Unknown, result.Rollback);
		}
	}

	/// <summary>
	/// Verifies that a commit line that is the last line of the push keeps the rollback. It left no later line out of the live configuration, so a step refused after it undoes the change and commits that.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_SharedCandidateWithACommitAsTheLastLine_StillCommitsTheRollbackLines()
	{
		// Arrange
		string[] lines = ["set a", "set c", "commit"];
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, sent, _) => ReferenceEquals(sent, _rollback)
				? Task.FromResult(new ConfigResult { Output = "ok", Committed = true })
				: throw new DeviceConfigException("x") { Command = "save", MatchedError = "error" },
			LinesSentFor = (_, sent) => sent.Count,
		};
		NetTillerConfigSteps steps = Configs(client, deviceType: JUNOS);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(lines) { Options = DeviceConfigOptions.CommitAfter, ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.RolledBack);
		Assert.Equal(_rollback, client.Configs[1].Lines);
		Assert.True(client.Configs[1].Options!.CommitAfter);
	}

	/// <summary>
	/// Verifies that on a platform without a candidate configuration (the lines are live) the inverse lines stay: they are sent in the same session, without a commit.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_PlatformWithoutACandidate_SendsTheInverseLinesWithoutACommit()
	{
		// Arrange
		FakeNetTillerClient client = Rejecting(lineIndex: 1, retainedLineCount: 1);
		NetTillerConfigSteps steps = Configs(client, deviceType: "cisco_ios");

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.RollbackAttempted);
		Assert.True(result.RolledBack);
		Assert.Equal(NetTillerRollbackOutcome.RolledBack, result.Rollback);
		Assert.Equal(_rollback, client.Configs[1].Lines);
		Assert.False(client.Configs[1].Options!.CommitAfter);
	}

	/// <summary>
	/// Verifies that a request with rollback lines leaves automatic rollback on for the push itself, so that Core discards the candidate of a push that fails before its commit.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WithRollbackLines_LeavesAutomaticRollbackOn()
	{
		// Arrange
		FakeNetTillerClient client = Rejecting(lineIndex: 2, retainedLineCount: 0);
		NetTillerConfigSteps steps = Configs(client, deviceType: JUNOS);

		// Act
		_ = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_threeLines) { Options = DeviceConfigOptions.CommitAfter, ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(client.Configs[0].Options!.AutomaticRollback);
	}

	/// <summary>
	/// Verifies that a commit of the rollback lines of a push that failed after its own commit, which the device refuses or does not confirm, leaves the outcome unknown, and that one it confirmed is in effect even when a later step failed.
	/// </summary>
	/// <param name="refused">Whether the device refused the commit; otherwise it did not answer it.</param>
	/// <param name="confirmed">Whether the unknown outcome says that the commit completed.</param>
	[Theory]
	[InlineData(true, false)]
	[InlineData(false, false)]
	[InlineData(false, true)]
	public async Task SendConfigV2Async_RollbackCommitThatDoesNotSucceed_IsNotReportedAsRolledBackUnlessConfirmed(bool refused, bool confirmed)
	{
		// Arrange
		Exception failure = refused
			? new DeviceConfigException("commit refused") { Command = "commit" }
			: new DeviceCommitOutcomeUnknownException("no answer") { CommitConfirmed = confirmed };
		FakeNetTillerClient client = SharedCandidateFailingAfterTheCommit(failure);
		NetTillerConfigSteps steps = Configs(client, deviceType: JUNOS);
		DeviceConfigRequestV2 request = new(_threeLines) { Options = DeviceConfigOptions.CommitAfter, ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.RollbackAttempted);
		Assert.Equal(confirmed, result.RolledBack);
		Assert.Equal(confirmed ? NetTillerRollbackOutcome.RolledBack : NetTillerRollbackOutcome.Unknown, result.Rollback);
	}

	/// <summary>
	/// Verifies that a request without rollback lines leaves automatic rollback on, and that the count of zero Core reports for it is returned with nothing to roll back.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WithoutRollbackLines_LeavesAutomaticRollbackOn()
	{
		// Arrange
		FakeNetTillerClient client = Rejecting(lineIndex: 2, retainedLineCount: 0);
		NetTillerConfigSteps steps = Configs(client, deviceType: JUNOS);
		DeviceConfigRequestV2 request = new(_threeLines) { Options = DeviceConfigOptions.CommitAfter, ErrorPattern = ERROR_PATTERN };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(client.Configs[0].Options!.AutomaticRollback);
		Assert.Equal(0, result.RetainedLineCount);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, result.Rollback);
		_ = Assert.Single(client.Configs);
	}

	// Reports that the push committed and failed afterwards (the error pattern matched in what followed the commit), then answers the send of the rollback lines.
	private static FakeNetTillerClient SharedCandidateFailingAfterTheCommit(object rollbackAnswer)
		=> new()
		{
			OnSendConfig = (_, lines, _) => !ReferenceEquals(lines, _rollback)
				? Task.FromResult(new ConfigResult { Output = "x", ErrorDetected = true, ErrorLine = lines[2], Committed = true })
				: rollbackAnswer is Exception failure ? throw failure : Task.FromResult((ConfigResult)rollbackAnswer),
			LinesSentFor = (_, lines) => ReferenceEquals(lines, _rollback) ? lines.Count : 3,
		};

	/// <summary>
	/// Verifies that on a platform whose private candidate is discarded when configuration mode is left a rejected line is returned as a rejection of a device that
	/// holds nothing: the lines before it were accepted only into a candidate that no longer exists, so the result reports a retained count of zero (whatever Core's
	/// count at the moment of the rejection was), no inverse-line rollback is sent into that candidate (it could not undo anything), and the failure is not partial.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	/// <param name="lineIndex">The position of the rejected line.</param>
	[Theory]
	[InlineData("cisco_xr", 1)]
	[InlineData("cisco_xr", 2)]
	[InlineData("vyos", 1)]
	[InlineData("huawei_vrpv8", 2)]
	[InlineData("nokia_srl", 1)]
	public async Task SendConfigV2Async_PrivateCandidatePlatformRejectsALaterLine_ReportsThatTheDeviceHoldsNone(string deviceType, int lineIndex)
	{
		// Arrange
		FakeNetTillerClient client = Rejecting(lineIndex, retainedLineCount: lineIndex);
		NetTillerConfigSteps steps = Configs(client, deviceType: deviceType);
		DeviceConfigRequestV2 request = new(_threeLines) { Options = DeviceConfigOptions.CommitAfter, ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException raised = await ThrowsFailureAsync(() => steps.SendConfigV2Async(request with { Options = request.Options | DeviceConfigOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.Equal(0, result.RetainedLineCount);
		Assert.Equal(lineIndex + 1, result.LinesSent);
		Assert.False(result.RollbackAttempted);
		Assert.False(result.RolledBack);
		Assert.Null(result.RollbackError);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(raised));
		Assert.False(NetTillerFailure.IsPartiallyApplied(raised));
		Assert.Equal(2, client.Configs.Count);
	}

	/// <summary>
	/// Verifies that a rejection that arrives as a result (the error pattern matched; no exception) is read the same way on such a platform: the lines before the
	/// rejected one are in a discarded candidate.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_PrivateCandidatePlatformRejectionAsAResult_ReportsThatTheDeviceHoldsNone()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => Reject(), LinesSentFor = (_, lines) => lines.Count };
		NetTillerConfigSteps steps = Configs(client, deviceType: "vyos");

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = _rollback }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.Equal(0, result.RetainedLineCount);
		Assert.False(result.RollbackAttempted);
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that a commit the device refuses is read the same way, for the only line of the change and for several: every line was accepted into a candidate that the
	/// refused commit leaves to be discarded, so the result reports a retained count of zero, no rollback is sent, and the failure is not partial. The count of lines
	/// stays as it was (zero for the only line, which is how a workflow that predates the retained count reads "unknown"), because the retained count is now what is read first.
	/// </summary>
	/// <param name="deviceType">The platform.</param>
	/// <param name="linesWritten">How many lines the push wrote before the commit.</param>
	/// <param name="expectedLinesSent">The reported line count.</param>
	[Theory]
	[InlineData("cisco_xr", 1, 0)]
	[InlineData("nokia_srl", 1, 0)]
	[InlineData("huawei_vrpv8", 1, 0)]
	[InlineData("vyos", 3, 3)]
	[InlineData("cisco_xr", 3, 3)]
	public async Task SendConfigV2Async_PrivateCandidatePlatformRefusesTheCommit_ReportsThatTheDeviceHoldsNone(string deviceType, int linesWritten, int expectedLinesSent)
	{
		// Arrange
		FakeNetTillerClient client = RefusingTheCommit(linesWritten);
		NetTillerConfigSteps steps = Configs(client, deviceType: deviceType);
		string[] lines = [.. _threeLines.Take(linesWritten)];
		DeviceConfigRequestV2 request = new(lines) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = _rollback };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException raised = await ThrowsFailureAsync(() => steps.SendConfigV2Async(request with { Options = request.Options | DeviceConfigOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.False(result.Committed);
		Assert.Equal(0, result.RetainedLineCount);
		Assert.Equal(expectedLinesSent, result.LinesSent);
		Assert.False(result.RollbackAttempted);
		Assert.False(result.RolledBack);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(raised));
		Assert.False(NetTillerFailure.IsPartiallyApplied(raised));
		Assert.Equal(2, client.Configs.Count);
	}

	/// <summary>
	/// Verifies that a commit line among the lines of the push keeps the conservative reading: the commit made the lines before it live, so a rejection after it, the
	/// rejection of the commit line itself (a rejected commit may still have taken effect), and the refusal of the final commit all leave the lines possibly on the device. The
	/// count is not reported, the rollback runs (without a commit, so it does not count as rolled back), and the failure is partial.
	/// </summary>
	/// <param name="rejectedLine">The position of the rejected line, or <c>-1</c> for a refused final commit.</param>
	[Theory]
	[InlineData(2)]
	[InlineData(1)]
	[InlineData(-1)]
	public async Task SendConfigV2Async_PrivateCandidatePlatformWithACommitLineAmongTheLines_StaysPartial(int rejectedLine)
	{
		// Arrange
		string[] lines = ["set a", "commit", "set c"];
		FakeNetTillerClient client = rejectedLine >= 0
			? new FakeNetTillerClient
			{
				OnSendConfig = (_, sent, _) => ReferenceEquals(sent, _rollback)
					? Accept()
					: throw new DeviceConfigException("x") { Command = sent[rejectedLine], MatchedError = "error", LineIndex = rejectedLine, RetainedLineCount = rejectedLine },
				LinesSentFor = (_, sent) => ReferenceEquals(sent, _rollback) ? sent.Count : rejectedLine + 1,
			}
			: RefusingTheCommit(linesWritten: 3);
		NetTillerConfigSteps steps = Configs(client, deviceType: "cisco_xr");
		DeviceConfigRequestV2 request = new(lines) { Options = DeviceConfigOptions.CommitAfter, ErrorPattern = ERROR_PATTERN, RollbackCommands = _rollback };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException raised = await ThrowsFailureAsync(() => steps.SendConfigV2Async(request with { Options = request.Options | DeviceConfigOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.Null(result.RetainedLineCount);
		Assert.True(result.RollbackAttempted);
		Assert.False(result.RolledBack);
		Assert.True(NetTillerFailure.IsPartiallyApplied(raised));
		Assert.Equal(4, client.Configs.Count);
	}
}

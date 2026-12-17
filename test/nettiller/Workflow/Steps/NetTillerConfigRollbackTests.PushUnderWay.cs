// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class NetTillerConfigRollbackTests
{
	#region A push under way is told by the lines written, not by the type of the failure

	/// <summary>
	/// Verifies that a connection that closes between two lines is a push under way: the change may be partly on the device, so the failure carries the partial
	/// token (it would otherwise read as a failure to connect, with nothing applied). No rollback is attempted, because no line can be sent over a closed
	/// connection, and the failure says so; the session is told, and the code stays the (retriable) connection failure.
	/// </summary>
	/// <param name="linesSent">How many lines were written before the connection closed (the request has two).</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public async Task SendConfigV2Async_ConnectionLostAfterLines_IsFlaggedPartialAndNotRolledBack(int linesSent)
	{
		// Arrange
		DeviceConnectionException lost = new("The device closed the connection.");
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw lost,
			LinesSentFor = (_, _) => linesSent,
		};
		NetTillerConfigSteps steps = Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = _rollback }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ConnectFailed] [NT:Rollback=Unknown] [NT:Partial=Yes] The device closed the connection.", failure.Message, StringComparison.Ordinal);
		Assert.Contains("rollback commands could not be run", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.False(NetTillerFailure.IsNonRetriable(failure));
		Assert.Single(client.Configs);
		Assert.Same(lost, Assert.Single(client.NotedFailures));
	}

	/// <summary>
	/// Verifies that a connection lost after a line was written, on a request without rollback commands, says that the device may hold part of the change.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_ConnectionLostAfterLinesWithoutRollbackCommands_SaysTheDeviceMayHoldPartOfTheChange()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw new DeviceConnectionException("Writing to the device failed because the connection was closed."),
			LinesSentFor = static (_, _) => 1,
		};
		NetTillerConfigSteps steps = Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ConnectFailed] [NT:Rollback=Unknown] [NT:Partial=Yes] Writing to the device failed because the connection was closed. Configuration lines had been accepted and no rollback commands were requested", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that a failure to leave configuration mode after every line was written is a push under way: the whole change is live on the device, so the
	/// rollback runs (the session is still there), and the failure reports its outcome. It stays the mode failure's own code.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_ModeFailureAfterEveryLine_RollsBackAndReportsTheOutcome()
	{
		// Arrange
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1 ? throw new DeviceModeException(MODE_PROBLEM) { Kind = DeviceModeKind.Config } : Accept(),
		};
		NetTillerConfigSteps steps = Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = _rollback }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal($"[NT:ConfigRejected] [NT:Rollback=RolledBack] {MODE_PROBLEM} The rollback commands were applied.", failure.Message);
		Assert.Equal(NetTillerRollbackOutcome.RolledBack, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.False(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Equal(2, client.Configs.Count);
		Assert.Equal(_rollback, client.Configs[1].Lines);
	}

	/// <summary>
	/// Verifies that the same failure on a request without rollback commands says that the whole change may be on the device (it was reported as a rejection of
	/// the change, with nothing flagged, although every line was accepted).
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_ModeFailureAfterEveryLineWithoutRollbackCommands_IsFlaggedPartial()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => throw new DeviceModeException(MODE_PROBLEM) { Kind = DeviceModeKind.Config } };
		NetTillerConfigSteps steps = Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith($"[NT:ConfigRejected] [NT:Rollback=Unknown] [NT:Partial=Yes] {MODE_PROBLEM} Configuration lines had been accepted and no rollback commands were requested", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that a connection lost after every line of a push that commits, raised as it is (Core wraps a failure after the commit line was written as an
	/// unknown commit outcome, so this is the write of the commit line itself failing), is a push under way that the device never committed: it is flagged partial (the
	/// lines may be staged in the candidate) and is not an unknown commit outcome, so the workflow does not read the device back.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_ConnectionLostAfterEveryLineOfAPushThatCommits_IsFlaggedPartialNotAnUnknownCommit()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => throw new DeviceConnectionException("Writing to the device failed because the connection was closed.") };
		NetTillerConfigSteps steps = Configs(client, deviceType: "juniper_junos");

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = _rollback }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ConnectFailed] [NT:Rollback=Unknown] [NT:Partial=Yes] Writing to the device failed because the connection was closed.", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.False(NetTillerFailure.IsNonRetriable(failure));
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that a save the platform does not support, refused after every line was written, is a push under way as well: the change is live and unsaved.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_UnsupportedSaveAfterEveryLine_IsFlaggedPartial()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => throw new DeviceUnsupportedException("Device type 'fortinet' does not support saving the configuration.") };
		NetTillerConfigSteps steps = Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.SaveAfter }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported] [NT:Rollback=Unknown] [NT:Partial=Yes] Device type 'fortinet' does not support saving the configuration.", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies the failures that are not a push under way: one raised before the first line was written (a refused option, a failure to enter configuration
	/// mode, a connection that never opened), one raised while a session is opened (authentication, host key, connect timeout: they can never be one, whatever the
	/// count says), a commit whose outcome is unknown (the workflow reads the device back), and a defect that nothing classifies. Each is raised with its own code, with no
	/// rollback, no partial token, and nothing reported to the session; the outcome is "nothing to undo" for the first six kinds, which never reached the device, and "unknown" for
	/// the last two, which may have.
	/// </summary>
	/// <param name="kind">Which failure.</param>
	/// <param name="linesSent">The count the session reports.</param>
	/// <param name="expectedCode">The code the executor gives it.</param>
	[Theory]
	[InlineData("connection", 0, DeviceErrorCodes.CONNECT_FAILED)]
	[InlineData("mode", 0, DeviceErrorCodes.CONFIG_REJECTED)]
	[InlineData("unsupported", 0, DeviceErrorCodes.UNSUPPORTED)]
	[InlineData("authentication", 2, DeviceErrorCodes.AUTH_FAILED)]
	[InlineData("host-key", 2, DeviceErrorCodes.HOST_KEY_REJECTED)]
	[InlineData("connect-timeout", 2, DeviceErrorCodes.TIMEOUT)]
	[InlineData("commit-outcome-unknown", 2, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN)]
	[InlineData("defect", 2, DeviceErrorCodes.UNKNOWN)]
	public async Task SendConfigV2Async_FailureThatIsNotAPushUnderWay_IsRaisedAsItIsWithoutARollback(string kind, int linesSent, string expectedCode)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(kind);
		Exception exception = kind switch
		{
			"defect" => new InvalidOperationException("odd"),
			"connection" => new DeviceConnectionException("refused"),
			"mode" => new DeviceModeException(MODE_PROBLEM) { Kind = DeviceModeKind.Config },
			"unsupported" => new DeviceUnsupportedException("refused option"),
			"authentication" => new DeviceAuthenticationException("bad login"),
			"host-key" => new DeviceHostKeyException("changed key"),
			"connect-timeout" => new DeviceConnectTimeoutException("no answer"),
			_ => new DeviceCommitOutcomeUnknownException("The commit was sent, but the device did not report its outcome."),
		};
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw exception,
			LinesSentFor = (_, _) => linesSent,
		};
		NetTillerConfigSteps steps = Configs(client, deviceType: "juniper_junos");

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = _rollback }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(expectedCode, code);
		Assert.False(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Equal(kind is "commit-outcome-unknown" or "defect" ? NetTillerRollbackOutcome.Unknown : NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.Single(client.Configs);
		Assert.Empty(client.NotedFailures);
	}

	#endregion

	#region The failure log

	/// <summary>
	/// Verifies that a push that fails while its lines are being sent is reported once in the failure log, at Warning without an exception, like every
	/// other failed attempt (the failure is raised from inside the operation, where the executor would not see it).
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_MidPushFailure_IsLoggedOnce()
	{
		// Arrange
		CapturingLogger logger = new();
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => throw new DeviceReadTimeoutException($"prompt lost {TestHarness.PASSWORD}") };
		NetTillerConfigSteps steps = Configs(client, logger);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = _rollback }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Null(entry.Exception);
		Assert.Contains("Code=Timeout", entry.Message, StringComparison.Ordinal);
		Assert.Contains(NetTillerOperations.CONFIG_SEND, entry.Message, StringComparison.Ordinal);
		Assert.Contains($"Device={TestHarness.HOST}:22", entry.Message, StringComparison.Ordinal);
		Assert.Contains(nameof(DeviceReadTimeoutException), entry.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(TestHarness.PASSWORD, logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain(TestHarness.PASSWORD, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a rejection raised because the request asked for an exception is reported once too, and that a rejection that is returned as a
	/// result is not an error to log.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RejectionRaisedOnRequest_IsLoggedOnceAndAReturnedRejectionIsNot()
	{
		// Arrange
		CapturingLogger logger = new();
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => Reject() };
		NetTillerConfigSteps steps = Configs(client, logger);

		// Act
		DeviceConfigResultV2 returned = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken).ConfigureAwait(true);
		int afterReturned = logger.Entries.Count;
		StepFailureException raised = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.True(returned.ErrorDetected);
		Assert.Equal(0, afterReturned);
		Assert.StartsWith("[NT:ConfigRejected]", raised.Message, StringComparison.Ordinal);
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Contains("Code=ConfigRejected", entry.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a guard precondition that is not met is reported once in the failure log as well.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_GuardRequirementNotMet_IsLoggedOnce()
	{
		// Arrange
		CapturingLogger logger = new();
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(new CommandResult { Command = command, Output = "nothing useful" }) };
		NetTillerConfigSteps steps = Configs(client, logger);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Guard = new DeviceConfigGuardV2("show run", RequireMatches: "marker") }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:VerifyFailed]", failure.Message, StringComparison.Ordinal);
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Contains("Code=VerifyFailed", entry.Message, StringComparison.Ordinal);
		Assert.Empty(client.Configs);
	}

	#endregion
	#region The session is told what the step swallowed

	/// <summary>
	/// Verifies that a rejection that the step returns as a result (so the Core client sees a normal completion) is reported to the session, as the very
	/// instance Core raised, which is how Core tells a failure it declared harmless from one it could not vouch for.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_ReturnedRejection_IsReportedToTheSessionAsTheInstanceCoreRaised()
	{
		// Arrange
		DeviceConfigException rejection = new("x") { Command = "description uplink" };
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => throw rejection };
		NetTillerConfigSteps steps = Configs(client);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.Same(rejection, Assert.Single(client.NotedFailures));
	}

	/// <summary>
	/// Verifies that the failure is reported to the session BEFORE the rollback runs on it, and that a rollback that timed out is reported too, in that
	/// order: the timed-out rollback is returned next to the original failure, so the client would otherwise log out gracefully from a session with a
	/// command still running.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RollbackTimesOut_ReportsBothFailuresToTheSessionInOrder()
	{
		// Arrange
		DeviceConfigException rejection = new("x") { Command = "description uplink" };
		DeviceReadTimeoutException rollbackTimeout = new("no prompt");
		int call = 0;
		int notedWhenTheRollbackStarted = -1;
		FakeNetTillerClient client = null!;
		client = new FakeNetTillerClient
		{
			OnSendConfig = (_, _, _) =>
			{
				if (++call == 1)
				{
					throw rejection;
				}

				notedWhenTheRollbackStarted = client.NotedFailures.Count;
				throw rollbackTimeout;
			},
		};
		NetTillerConfigSteps steps = Configs(client);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = _rollback }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.RollbackAttempted);
		Assert.False(result.RolledBack);
		Assert.Equal(1, notedWhenTheRollbackStarted);
		Assert.Equal(2, client.NotedFailures.Count);
		Assert.Same(rejection, client.NotedFailures[0]);
		Assert.Same(rollbackTimeout, client.NotedFailures[1]);
	}

	/// <summary>
	/// Verifies that a mid-push failure that the step raises anew (a read timeout) is reported to the session as the failure Core raised, so the
	/// by-instance rule sees the original exception and not the step's wrapper.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_MidPushTimeout_IsReportedToTheSessionAsTheInstanceCoreRaised()
	{
		// Arrange
		DeviceReadTimeoutException timeout = new("prompt lost");
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => throw timeout };
		NetTillerConfigSteps steps = Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout]", failure.Message, StringComparison.Ordinal);
		Assert.Same(timeout, Assert.Single(client.NotedFailures));
	}

	/// <summary>
	/// Verifies that a push that succeeds, and a rejected rollback line (which Core declared harmless and the step reports next to the original
	/// failure), leave the session's record alone or add exactly what was swallowed: nothing is reported for a success.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_Success_ReportsNothingToTheSession()
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = Configs(client);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Applied);
		Assert.Empty(client.NotedFailures);
	}

	#endregion

	#region The reason carries whether the device may hold part of the change

	/// <summary>
	/// Verifies, for every way a raised failure can end after lines were accepted, whether its reason says that the device may hold part of the change: it
	/// does unless a rollback is confirmed, and it does not when no line was accepted.
	/// </summary>
	/// <param name="scenario">The scenario.</param>
	/// <param name="expectedPartial">Whether the reason carries the token.</param>
	[Theory]
	[InlineData("timeout-after-two-lines-no-rollback-commands", true)]
	[InlineData("timeout-after-two-lines-rollback-applied", false)]
	[InlineData("timeout-after-two-lines-rollback-failed", true)]
	[InlineData("timeout-before-any-line", false)]
	[InlineData("rejected-second-line-raised-no-rollback-commands", true)]
	[InlineData("rejected-second-line-raised-rollback-applied", false)]
	[InlineData("rejected-first-line-raised", false)]
	public async Task SendConfigV2Async_RaisedFailure_SaysWhetherTheDeviceMayHoldPartOfTheChange(string scenario, bool expectedPartial)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(scenario);
		bool rejection = scenario.StartsWith("rejected", StringComparison.Ordinal);
		bool rollbackCommands = scenario.Contains("rollback-applied", StringComparison.Ordinal) || scenario.Contains("rollback-failed", StringComparison.Ordinal);
		bool rollbackFails = scenario.Contains("rollback-failed", StringComparison.Ordinal);
		bool firstLine = scenario.Contains("first-line", StringComparison.Ordinal);
		bool beforeAnyLine = scenario.Contains("before-any-line", StringComparison.Ordinal);
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) =>
			{
				if (++call == 1)
				{
					throw rejection
						? new DeviceConfigException("x") { Command = firstLine ? "interface Gi0/1" : "description uplink" }
						: new DeviceReadTimeoutException("prompt lost");
				}

				return rollbackFails ? throw new DeviceReadTimeoutException("no prompt") : Accept();
			},
			LinesSentFor = (number, lines) => number == 1 ? (beforeAnyLine ? 0 : firstLine ? 1 : 2) : lines.Count,
		};
		NetTillerConfigSteps steps = Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines)
		{
			Options = rejection ? DeviceConfigOptions.OnErrorRaiseException : DeviceConfigOptions.None,
			RollbackCommands = rollbackCommands ? _rollback : null,
		}, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(expectedPartial, NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Equal(expectedPartial, failure.Message.Contains("[NT:Partial=Yes]", StringComparison.Ordinal));
	}

	#endregion
}

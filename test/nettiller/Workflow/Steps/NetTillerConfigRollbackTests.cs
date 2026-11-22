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

	#region The three-state outcome

	/// <summary>
	/// Verifies the answer to "is the device in the state it was in before the push?" in its three states, in the result of a rejected push and in the reason of the same push when it is
	/// raised: nothing was applied (<c>NotNeeded</c>), the inverse lines were sent and are in effect (<c>RolledBack</c>), and the device may hold part of the change because the rollback was
	/// sent and did not succeed, or was never requested while accepted lines remain (<c>Unknown</c>, told apart by whether rollback lines were sent).
	/// </summary>
	/// <param name="scenario">Which scenario to run.</param>
	/// <param name="expected">The expected outcome.</param>
	/// <param name="attempted">Whether rollback lines were sent.</param>
	[Theory]
	[InlineData("first-line-rejected", NetTillerRollbackOutcome.NotNeeded, false)]
	[InlineData("rolled-back", NetTillerRollbackOutcome.RolledBack, true)]
	[InlineData("rollback-rejected", NetTillerRollbackOutcome.Unknown, true)]
	[InlineData("rollback-not-requested", NetTillerRollbackOutcome.Unknown, false)]
	public async Task SendConfigV2Async_RollbackScenarios_ReportTheThreeStateOutcome(string scenario, NetTillerRollbackOutcome expected, bool attempted)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(scenario);
		int firstRejected = scenario == "first-line-rejected" ? 0 : 1;
		FakeNetTillerClient NewClient() => new()
		{
			OnSendConfig = (_, lines, _) => ReferenceEquals(lines, _rollback)
				? scenario == "rollback-rejected" ? Reject() : Accept()
				: throw new DeviceConfigException("x") { Command = lines[firstRejected], MatchedError = "error", LineIndex = firstRejected, RetainedLineCount = firstRejected },
			LinesSentFor = (_, lines) => ReferenceEquals(lines, _rollback) ? lines.Count : firstRejected + 1,
		};
		DeviceConfigRequestV2 request = new(_lines) { RollbackCommands = scenario == "rollback-not-requested" ? null : _rollback };

		// Act
		DeviceConfigResultV2 result = await Configs(NewClient()).SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException raised = await ThrowsFailureAsync(() => Configs(NewClient()).SendConfigV2Async(request with { Options = DeviceConfigOptions.OnErrorRaiseException }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.Equal(expected, result.Rollback);
		Assert.Equal(expected == NetTillerRollbackOutcome.RolledBack, result.RolledBack);
		Assert.Equal(attempted, result.RollbackAttempted);
		Assert.Equal(expected, NetTillerFailure.GetRollbackOutcome(raised));
		Assert.Equal(attempted, NetTillerFailure.IsRollbackAttempted(raised));
		Assert.Equal(expected == NetTillerRollbackOutcome.Unknown, NetTillerFailure.IsPartiallyApplied(raised));
	}

	/// <summary>
	/// Verifies that a push that was accepted reports that nothing needed undoing, although it wrote lines.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_AnAcceptedPush_ReportsNothingToUndo()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => Accept() };

		// Act
		DeviceConfigResultV2 result = await Configs(client).SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = _rollback }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.Applied);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, result.Rollback);
		Assert.False(result.RolledBack);
		Assert.False(result.RollbackAttempted);
	}

	#endregion

	#region The rollback needs a line that was sent

	/// <summary>
	/// Verifies the slow-<c>configure terminal</c> scenario: a read timeout raised before the first configuration line was written (the session
	/// reports no line sent) is raised as it is, with no rollback. The inverse lines would run against an untouched device and could remove
	/// configuration that was already there.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_ReadTimeoutBeforeTheFirstLine_DoesNotRollBack()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw new DeviceReadTimeoutException("no echo for configure terminal"),
			LinesSentFor = static (_, _) => 0,
		};
		NetTillerConfigSteps steps = Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = _rollback }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Timeout] no echo for configure terminal No configuration line had been accepted by the device, so the rollback commands were not run.", failure.Message);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.False(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that the same failure after at least one line was written does roll back, and that the outcome is in the reason as a token.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_ReadTimeoutAfterTheFirstLine_RollsBackAndReportsTheOutcomeStructurally()
	{
		// Arrange
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1 ? throw new DeviceReadTimeoutException("prompt lost") : Accept(),
			LinesSentFor = static (number, lines) => number == 1 ? 1 : lines.Count,
		};
		NetTillerConfigSteps steps = Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = _rollback }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Timeout] [NT:Rollback=RolledBack] prompt lost The rollback commands were applied.", failure.Message);
		Assert.Equal(NetTillerRollbackOutcome.RolledBack, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.Equal(2, client.Configs.Count);
		Assert.Equal(_rollback, client.Configs[1].Lines);
	}

	/// <summary>
	/// Verifies that the gate reads the line count of the failed send, not of the rollback's own send, which replaces it: a rollback that would report no
	/// line itself still runs because the push wrote lines.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RollbackGate_ReadsTheCountBeforeTheRollbackResetsIt()
	{
		// Arrange
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1 ? Reject() : Accept(),
			LinesSentFor = static (number, _) => number == 1 ? 2 : 0,
		};
		NetTillerConfigSteps steps = Configs(client);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = _rollback }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.RollbackAttempted);
		Assert.True(result.RolledBack);
		Assert.Equal(2, result.LinesSent);
		Assert.Equal(2, client.Configs.Count);
	}

	/// <summary>
	/// Verifies that a rejected FIRST line runs no rollback, whether Core raised the rejection or a result reported it: the device accepted nothing, so the
	/// inverse lines (<c>no description</c>) would only remove configuration that was there before. The count still says that one line was sent, the rejected
	/// one, which is how the workflow tells this from a rejection later on.
	/// </summary>
	/// <param name="viaException">Whether the rejection is raised by Core (as it does) instead of reported in a result.</param>
	/// <param name="withRollback">Whether the request has rollback commands.</param>
	[Theory]
	[InlineData(true, true)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(false, false)]
	public async Task SendConfigV2Async_RejectedFirstLine_IsReturnedWithoutARollback(bool viaException, bool withRollback)
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => viaException ? throw new DeviceConfigException("x") { Command = "interface Gi0/1", MatchedError = "% Invalid" } : Reject(),
			LinesSentFor = static (_, _) => 1,
		};
		NetTillerConfigSteps steps = Configs(client);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = withRollback ? _rollback : null }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.Equal(1, result.LinesSent);
		Assert.False(result.RollbackAttempted);
		Assert.False(result.RolledBack);
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that a rejection of the first line, raised because the request asked for an exception, says that no rollback ran because nothing had been
	/// accepted, and does not claim that the device may hold part of the change.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RejectedFirstLineRaised_ReportsAnUntouchedDevice()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw new DeviceConfigException("x") { Command = "interface Gi0/1" },
			LinesSentFor = static (_, _) => 1,
		};
		NetTillerConfigSteps steps = Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.OnErrorRaiseException, RollbackCommands = _rollback }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConfigRejected] The device rejected the configuration line 'interface Gi0/1'. No configuration line had been accepted by the device, so the rollback commands were not run.", failure.Message);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.False(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that a rejection of a LATER line rolls back what the device accepted before it, whether Core raised the rejection or a result reported it,
	/// and that the result reports the count with the rejected line included and the rollback attempt as members.
	/// </summary>
	/// <param name="viaException">Whether the rejection is raised by Core (as it does) instead of reported in a result.</param>
	/// <param name="withRollback">Whether the request has rollback commands.</param>
	[Theory]
	[InlineData(true, true)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(false, false)]
	public async Task SendConfigV2Async_RejectedLaterLine_RollsBackTheAcceptedLines(bool viaException, bool withRollback)
	{
		// Arrange
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1 ? (viaException ? throw new DeviceConfigException("x") { Command = "description uplink" } : Reject()) : Accept(),
			LinesSentFor = static (number, lines) => number == 1 ? 2 : lines.Count,
		};
		NetTillerConfigSteps steps = Configs(client);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = withRollback ? _rollback : null }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.Equal(2, result.LinesSent);
		Assert.Equal(withRollback, result.RollbackAttempted);
		Assert.Equal(withRollback, result.RolledBack);
		Assert.Equal(withRollback ? 2 : 1, client.Configs.Count);
	}

	/// <summary>
	/// Verifies that a failure that is not a rejection counts every line written: a read timeout after the first line may have hit a line the device applied,
	/// so the rollback runs (only a rejected line is known not to have been accepted).
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_ReadTimeoutAfterOnlyTheFirstLine_StillRollsBack()
	{
		// Arrange
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1 ? throw new DeviceReadTimeoutException("no echo") : Accept(),
			LinesSentFor = static (number, lines) => number == 1 ? 1 : lines.Count,
		};
		NetTillerConfigSteps steps = Configs(client);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = _rollback }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(NetTillerRollbackOutcome.RolledBack, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.False(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Equal(2, client.Configs.Count);
	}

	/// <summary>
	/// Verifies that a commit that the device refuses after every line was accepted takes no line off the count: with the commit named in the exception, all
	/// lines are accepted, so the candidate has something to clean up, and a one-line change is not mistaken for a rejected first line. Junos is the platform here: its
	/// candidate is shared, so the staged line outlives the session; on a private candidate the same refusal leaves nothing behind (see the private-candidate tests).
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RejectedCommitAfterTheOnlyLine_RollsBackAndReportsTheCountAsUnknown()
	{
		// Arrange
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1 ? throw new DeviceConfigException("The commit failed; the device reported errors.") { Command = "commit", MatchedError = "commit rejected" } : Accept(),
			LinesSentFor = static (_, lines) => lines.Count,
		};
		NetTillerConfigSteps steps = Configs(client, deviceType: JUNOS);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1"]) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = ["no ntp server 10.0.0.1"] }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.True(result.RollbackAttempted);
		Assert.Equal(0, result.LinesSent);
		Assert.Equal(2, client.Configs.Count);
	}

	/// <summary>
	/// Verifies that a rejected LAST line of a change that commits is still a rejected line: the commit never ran, the exception names the line, and one line
	/// fewer than were written was accepted.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RejectedOnlyLineOfAChangeWithACommit_IsARejectedFirstLine()
	{
		// Arrange
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => throw new DeviceConfigException("x") { Command = "ntp server 10.0.0.1" },
			LinesSentFor = static (_, lines) => lines.Count,
		};
		NetTillerConfigSteps steps = Configs(client, deviceType: "cisco_xr");

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(["ntp server 10.0.0.1"]) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = ["no ntp server 10.0.0.1"] }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.False(result.RollbackAttempted);
		Assert.Equal(1, result.LinesSent);
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that a rejection that arrives before any line is counted (no line sent) is returned without a rollback, and says so.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RejectionBeforeAnyLine_IsReturnedWithoutARollback()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => Reject(), LinesSentFor = static (_, _) => 0 };
		NetTillerConfigSteps steps = Configs(client);

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = _rollback }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.False(result.RollbackAttempted);
		Assert.False(result.RolledBack);
		Assert.Null(result.RollbackError);
		Assert.Equal(0, result.LinesSent);
		Assert.Single(client.Configs);
	}

	#endregion

	#region Rollback and the step deadline

	/// <summary>
	/// Verifies that a rollback cut off by the step deadline does not replace the rejection that started it: the rejection is reported with its
	/// own code and the rollback marked as not finished (a commit request does not turn it into a commit-outcome failure or a timeout), and it is
	/// raised, not returned as a result, so that the Core client sees a failure and closes the interrupted session at once instead of logging out gracefully.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RollbackHitsTheDeadlineAfterARejection_RaisesTheRejectionWithAFailedRollback()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new();
		int call = 0;
		client.OnSendConfig = async (_, _, _) =>
		{
			if (++call == 1)
			{
				return new ConfigResult { Output = "% Invalid", ErrorDetected = true, ErrorLine = "bogus" };
			}

			await Task.Delay(Timeout.Infinite, client.LastConfigToken).ConfigureAwait(true);
			return new ConfigResult { Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, time: time, deviceType: "juniper_junos");

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = _rollback }, TestContext.Current.CancellationToken);
		Assert.False(running.IsCompleted);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ConfigRejected] [NT:Rollback=Failed] [NT:Partial=Yes] The device rejected the configuration line 'bogus'.", failure.Message, StringComparison.Ordinal);
		Assert.Contains("did not finish before the step timeout", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
	}

	/// <summary>
	/// Verifies that a rollback cut off by the deadline after a mid-push failure leaves the original failure in charge: its code, not a timeout or an
	/// unknown commit outcome, with the failed rollback in the token and the message.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RollbackHitsTheDeadlineAfterALostPrompt_RaisesTheOriginalFailure()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new();
		int call = 0;
		client.OnSendConfig = async (_, _, _) =>
		{
			if (++call == 1)
			{
				throw new DevicePromptNotFoundException("prompt missing");
			}

			await Task.Delay(Timeout.Infinite, client.LastConfigToken).ConfigureAwait(true);
			return new ConfigResult { Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, time: time, deviceType: "juniper_junos");

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = _rollback }, TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:PromptNotFound] [NT:Rollback=Failed] [NT:Partial=Yes] prompt missing", failure.Message, StringComparison.Ordinal);
		Assert.Contains("did not finish before the step timeout", failure.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
	}

	#endregion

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

	#region The step deadline while the lines are sent

	/// <summary>
	/// Verifies that a push cut off by the step deadline while its lines are being sent says whether the device may hold part of the change: the timeout
	/// carries the partial token when the session had written a line, and none when it had not. A push that commits is an unknown commit outcome only when every
	/// line had been written (the commit is written after the last line, so the deadline may have cut it off); with a line still to be written no commit can have been
	/// sent, so it is a plain timeout, which the workflow ends as failed (and flagged) instead of reading the device back for a commit that never happened.
	/// The rollback commands are not run past the deadline, and the session is told, so the client closes the interrupted connection at once.
	/// </summary>
	/// <param name="linesSent">How many lines the session had written when the deadline elapsed (the request has two).</param>
	/// <param name="commit">Whether a commit was requested (a commit-model device type).</param>
	/// <param name="expectedCode">The expected code.</param>
	/// <param name="expectedPartial">Whether the reason carries the partial token.</param>
	[Theory]
	[InlineData(2, false, DeviceErrorCodes.TIMEOUT, true)]
	[InlineData(1, false, DeviceErrorCodes.TIMEOUT, true)]
	[InlineData(0, false, DeviceErrorCodes.TIMEOUT, false)]
	[InlineData(2, true, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, true)]
	[InlineData(1, true, DeviceErrorCodes.TIMEOUT, true)]
	[InlineData(0, true, DeviceErrorCodes.TIMEOUT, false)]
	public async Task SendConfigV2Async_DeadlineHitsWhileTheLinesAreSent_SaysWhetherTheDeviceMayHoldPartOfTheChange(int linesSent, bool commit, string expectedCode, bool expectedPartial)
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new()
		{
			LinesSentFor = (_, _) => linesSent,
		};
		client.OnSendConfig = async (_, _, _) =>
		{
			await Task.Delay(Timeout.Infinite, client.LastConfigToken).ConfigureAwait(true);
			return new ConfigResult { Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, time: time, deviceType: commit ? "juniper_junos" : "cisco_ios");

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines)
		{
			Options = commit ? DeviceConfigOptions.CommitAfter : DeviceConfigOptions.None,
		}, TestContext.Current.CancellationToken);
		Assert.False(running.IsCompleted);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.Equal(expectedPartial, NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Equal(expectedPartial, failure.Message.Contains("[NT:Partial=Yes]", StringComparison.Ordinal));
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(expectedCode, code);
		Assert.Equal(expectedPartial ? NetTillerRollbackOutcome.Unknown : NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.StartsWith(expectedPartial ? $"[NT:{expectedCode}] [NT:Rollback=Unknown] [NT:Partial=Yes] The step exceeded its timeout of 00:05:00" : $"[NT:{expectedCode}] The step exceeded its timeout of 00:05:00", failure.Message, StringComparison.Ordinal);
		Assert.Equal(expectedPartial && !commit, failure.Message.Contains("the device may hold part of the change", StringComparison.Ordinal));
		Assert.Equal(expectedPartial && commit && expectedCode == DeviceErrorCodes.TIMEOUT, failure.Message.Contains("no commit had been sent", StringComparison.Ordinal));
		Assert.Equal(expectedCode == DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, NetTillerFailure.IsNonRetriable(failure));
		Assert.IsAssignableFrom<OperationCanceledException>(Assert.Single(client.NotedFailures));
	}

	/// <summary>
	/// Verifies that a push cut off by the deadline after it wrote lines does not run the requested rollback commands (a rollback past the deadline would be
	/// cancelled at once), says so, and reports the partial change, so that the workflow reads the device before it sends anything again.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_DeadlineHitsAfterLinesWereWrittenWithRollbackCommands_DoesNotRunThemAndSaysSo()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new();
		client.OnSendConfig = async (_, _, _) =>
		{
			await Task.Delay(Timeout.Infinite, client.LastConfigToken).ConfigureAwait(true);
			return new ConfigResult { Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, time: time);

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { RollbackCommands = _rollback }, TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout] [NT:Rollback=Unknown] [NT:Partial=Yes] The step exceeded its timeout of 00:05:00.", failure.Message, StringComparison.Ordinal);
		Assert.Contains("may hold part of the change", failure.Message, StringComparison.Ordinal);
		Assert.Contains("The rollback commands were not run, because the step timeout had elapsed.", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.False(NetTillerFailure.IsNonRetriable(failure));
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// Verifies that the timeout the step raises from around the send is reported once in the failure log, at Warning, like the timeout the executor
	/// raises for every other operation, and that the message is scrubbed as such.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_DeadlineHitsWhileTheLinesAreSent_LogsOneWarningLine()
	{
		// Arrange
		ManualTimeProvider time = new();
		CapturingLogger logger = new();
		FakeNetTillerClient client = new();
		client.OnSendConfig = async (_, _, _) =>
		{
			await Task.Delay(Timeout.Infinite, client.LastConfigToken).ConfigureAwait(true);
			return new ConfigResult { Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, logger, time);

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromMinutes(5));
		_ = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Null(entry.Exception);
		Assert.Contains($"Code={DeviceErrorCodes.TIMEOUT}", entry.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a push that commits, cut off by the deadline while the guard's check runs, is a plain timeout and not an unknown commit outcome: no line was
	/// written, so no commit was sent, and the workflow must not read the device back as if one were in flight. Nothing was accepted, so it is not flagged.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_DeadlineHitsInTheGuardCheckOfAPushThatCommits_IsAPlainTimeout()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new();
		client.OnSendCommand = async (_, command, _) =>
		{
			await Task.Delay(Timeout.Infinite, client.LastCommandToken).ConfigureAwait(true);
			return new CommandResult { Command = command, Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, time: time, deviceType: "juniper_junos");

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines)
		{
			Options = DeviceConfigOptions.CommitAfter,
			Guard = new DeviceConfigGuardV2("show configuration", SkipIfMatches: "marker"),
		}, TestContext.Current.CancellationToken);
		Assert.False(running.IsCompleted);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout] The step exceeded its timeout of 00:05:00.", failure.Message, StringComparison.Ordinal);
		Assert.False(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.False(NetTillerFailure.IsNonRetriable(failure));
		Assert.Empty(client.Configs);
		Assert.IsAssignableFrom<OperationCanceledException>(Assert.Single(client.NotedFailures));
	}

	/// <summary>
	/// Verifies that a push that commits, cut off by the deadline before a session is open (waiting for the device's slot, connecting), is a plain timeout too:
	/// nothing was sent to the device, so no commit can have been. It is the timeout the executor reports for any operation that sent nothing.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_DeadlineHitsBeforeTheSessionIsOpenOfAPushThatCommits_IsAPlainTimeout()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new();
		NetTillerStepExecutor executor = new(
			TestHarness.StepOptions(),
			TestHarness.CoreOptions(o => o.DeviceType = "juniper_junos"),
			telemetry: null,
			timeProvider: time,
			logger: null,
			registry: AllDrivers.Registry);
		NetTillerConfigSteps steps = new(client, new NeverOpensRunner(), executor);

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter }, TestContext.Current.CancellationToken);
		Assert.False(running.IsCompleted);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Timeout] The step exceeded its timeout of 00:05:00.", failure.Message);
		Assert.False(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Empty(client.Configs);
	}

	/// <summary>
	/// Verifies that the same cut-off with every line written, where the deadline may have cut the last reply or the commit itself, stays an unknown commit outcome
	/// with the partial token: the workflow must read the device back, and the flag says the change may be there.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_DeadlineHitsAfterEveryLineOfAPushThatCommits_IsAnUnknownCommitOutcome()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new();
		client.OnSendConfig = async (_, _, _) =>
		{
			await Task.Delay(Timeout.Infinite, client.LastConfigToken).ConfigureAwait(true);
			return new ConfigResult { Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, time: time, deviceType: "juniper_junos");

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter }, TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:CommitOutcomeUnknown] [NT:Rollback=Unknown] [NT:Partial=Yes] The step exceeded its timeout of 00:05:00 while a commit was requested", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
	}

	/// <summary>
	/// Verifies the message of a push that commits and is cut off with a line still to be written: it says that nothing was committed, that the lines may still be
	/// in the candidate configuration, and that the rollback commands were not run.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_DeadlineHitsBeforeTheLastLineOfAPushThatCommits_SaysNothingWasCommittedAndTheCandidateMayHoldLines()
	{
		// Arrange
		ManualTimeProvider time = new();
		FakeNetTillerClient client = new() { LinesSentFor = static (_, _) => 1 };
		client.OnSendConfig = async (_, _, _) =>
		{
			await Task.Delay(Timeout.Infinite, client.LastConfigToken).ConfigureAwait(true);
			return new ConfigResult { Output = string.Empty };
		};
		NetTillerConfigSteps steps = Configs(client, time: time, deviceType: "juniper_junos");

		// Act
		Task<DeviceConfigResultV2> running = steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = _rollback }, TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromMinutes(5));
		StepFailureException failure = await ThrowsFailureAsync(() => running).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Timeout] [NT:Rollback=Unknown] [NT:Partial=Yes] The step exceeded its timeout of 00:05:00.", failure.Message, StringComparison.Ordinal);
		Assert.Contains("no commit had been sent, so the change is not in effect", failure.Message, StringComparison.Ordinal);
		Assert.Contains("candidate configuration", failure.Message, StringComparison.Ordinal);
		Assert.Contains("The rollback commands were not run", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("while a commit was requested", failure.Message, StringComparison.Ordinal);
		Assert.Single(client.Configs);
	}

	/// <summary>
	/// A runner whose session never opens (the device's concurrency slot is never granted, or the connection never completes): it waits for the step deadline.
	/// </summary>
	private sealed class NeverOpensRunner : IDeviceRunner
	{
		public async Task<T> RunAsync<T>(DeviceTarget target, Func<IDeviceOperations, CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
		{
			await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
			throw new InvalidOperationException("The session never opens.");
		}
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

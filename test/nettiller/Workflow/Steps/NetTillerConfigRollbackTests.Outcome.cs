// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class NetTillerConfigRollbackTests
{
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
	/// candidate is shared, so the staged line outlives the session, and with no discard confirmed it stays pending, so no inverse line is sent (the commit that would make it
	/// live never succeeded); on a private candidate the same refusal leaves nothing behind (see the private-candidate tests).
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_RejectedCommitAfterTheOnlyLine_LeavesTheLinePendingAndReportsTheCountAsUnknown()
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
		Assert.False(result.RollbackAttempted);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, result.Rollback);
		Assert.Equal(0, result.LinesSent);
		_ = Assert.Single(client.Configs);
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
}

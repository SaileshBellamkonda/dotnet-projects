// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// End-to-end tests of the real orchestrations against a device whose <c>sshd</c> REALLY goes away and comes back while they run (<see cref="SshdRestartLab"/>): <c>Device/WaitUntilReachable</c> (O1) polls through the
/// refusals, <c>Config/Push</c> (O6) meets them in its verification and its rollback, and <c>Fleet/Push</c> (O7) counts the node that went away against its failure budget.
/// </summary>
/// <remarks>
/// <para>
/// <b>What "going away" looks like.</b> The node's SSH port is published through Docker's userland proxy, which keeps accepting TCP connections while <c>sshd</c> is stopped and then closes them before any banner. NetTiller
/// reports that as the retriable <see cref="DeviceErrorCodes.CONNECT_FAILED"/> (<c>The SSH connection to '...' failed (ConnectionLost)</c>), within about 0.1 s, not as a timeout. Every test asserts the code it observes, and that
/// it is retriable, instead of assuming a TCP refusal.
/// </para>
/// <para>
/// <b>Staging without a race.</b> The tests act on events in the orchestration's history, never on a sleep. Where <c>sshd</c> must go away AFTER an activity has completed (the apply of a push), the verification is
/// built so that its first read cannot pass: it reads a gate file that the test opens later, from outside the node (<c>exec</c> needs no <c>sshd</c>). The first read therefore reaches the live <c>sshd</c>, mismatches, and the
/// orchestration waits on a durable timer; the test stops <c>sshd</c> inside that timer, and the next reads are refused. Without the gate, the first read would follow the apply by milliseconds and win the race
/// against any test that reacts to the history. The same is done for the fleet: <c>sshd</c> is stopped inside the pause timer between the canary and the next wave.
/// </para>
/// <para>
/// Linux has no commit model, so the reconcile path of 12.4 (an unconfirmed commit read back) cannot be reached here: a <c>Config/Send</c> that fails ends the push as <c>Failed</c> at once. What a device that vanishes
/// between the apply and its verification can show is the verify retry, the rollback that succeeds when the device is back, and the rollback that cannot reach it. <c>ConfigPushResultV2</c> has no "requires operator" flag;
/// <c>Failed</c> with <c>ChangeApplied = true</c> and <c>RollbackAttempted = true</c> is that state, and its <c>Error</c> starts with the advice to read the device before anything is sent to it again.
/// </para>
/// </remarks>
[Trait("Category", "ContainerLab")]
[Trait("Lab", "SshdRestart")]
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshdRestartContainerLabTests(SshdRestartLab labFixture) : IClassFixture<SshdRestartLab>
{
	private const string GATE_OPEN = "open";

	/// <summary>The advice in front of the error of a failed push that left its change on the device (the text of <c>ConfigPushOrchestration</c>).</summary>
	private const string UNKNOWN_STATE_ADVICE = "The device may not be in its pre-change state. Read its configuration before sending anything to it again.";

	private static readonly TimeSpan _historyTimeout = TimeSpan.FromSeconds(120);

	private static readonly TimeSpan _fleetPause = TimeSpan.FromSeconds(6);

	private static readonly DeviceRetryPolicyV2 _singleAttempt = new() { MaxAttempts = 1 };

	/// <summary>
	/// The wait starts with <c>sshd</c> down and ends once it is back: the first probe fails with the retriable connect code, the wait sits on ONE timer, and the second probe, after <c>sshd</c> came back, connects. Exactly two
	/// probes and one timer, because <c>sshd</c> is restored while the timer runs, long before it fires.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachableAsync_SshdBroughtBackAfterAFailedProbe_EndsConnectedAfterExactlyTwoProbes()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string node = SshdRestartLab.SINGLE_NODE;
		TimeSpan interval = TimeSpan.FromSeconds(5);

		await SshdRestartLab.EnsureSshdUpAsync(lab, node, cancellationToken);
		await SshdRestartLab.StopSshdAsync(lab, node, cancellationToken);
		try
		{
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(labFixture.Options(lab), cancellationToken);
			DeviceWaitInputV2 input = new(ClabLabs.Target(lab, node)) { Interval = interval, BackoffCoefficient = 1.0, MaxInterval = interval, Timeout = TimeSpan.FromMinutes(3) };
			OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_DEVICE_WAIT_NAME, NetTillerDTFxConstants.ORCH_DEVICE_WAIT_VERSION, input);

			// One probe has failed and the retry timer is running: only now bring sshd back, and wait until it serves, all inside the 5 s interval.
			_ = await host.WaitForHistoryAsync(
				instance.InstanceId,
				static history => history.Completed(SshdRestartHistory.CONNECTION_TEST_ACTIVITY) >= 1 && history.Count(ClabHistory.TIMER_CREATED) >= 1,
				_historyTimeout,
				"a failed probe and the retry timer",
				cancellationToken);
			await SshdRestartLab.StartSshdAsync(lab, node, cancellationToken);

			(OrchestrationState state, DeviceProbeResultV2? probe) = await host.WaitAsync<DeviceProbeResultV2>(instance, cancellationToken: cancellationToken);

			Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
			Assert.NotNull(probe);
			Assert.True(probe!.Connected);
			Assert.Null(probe.ErrorCode);
			Assert.Equal(ClabLabs.Target(lab, node).Host, probe.Host);
			Assert.True(probe.Duration >= interval, $"The wait ended after {probe.Duration.TotalSeconds:F1} s, before the one retry interval it had to sit through.");

			ClabHistory? history = await host.GetHistoryAsync(instance.InstanceId);
			Assert.NotNull(history);
			Assert.True(history!.Scheduled(SshdRestartHistory.CONNECTION_TEST_ACTIVITY) == 2, $"Expected exactly two probes (sshd was restored inside the first timer) but the history shows {history.Scheduled(SshdRestartHistory.CONNECTION_TEST_ACTIVITY)}: {string.Join(" | ", history.ScheduledNames)}.");
			Assert.Equal(2, history.Completed(SshdRestartHistory.CONNECTION_TEST_ACTIVITY));
			Assert.Equal(1, history.Count(ClabHistory.TIMER_CREATED));

			// A probe reports a device failure as a value, never as a failed activity.
			Assert.Equal(0, history.Count(ClabHistory.TASK_FAILED));
			IReadOnlyList<string> results = SshdRestartHistory.CompletedResults(history, SshdRestartHistory.CONNECTION_TEST_ACTIVITY);
			Assert.Contains("\"connected\":false", results[0], StringComparison.Ordinal);
			Assert.Contains($"\"errorCode\":\"{DeviceErrorCodes.CONNECT_FAILED}\"", results[0], StringComparison.Ordinal);
			Assert.False(NetTillerFailure.IsNonRetriableCode(DeviceErrorCodes.CONNECT_FAILED), "The wait only polled on because the code of a vanished sshd is a retriable one.");
			Assert.Contains("\"connected\":true", results[1], StringComparison.Ordinal);
		}
		finally
		{
			await SshdRestartLab.EnsureSshdUpAsync(lab, node, CancellationToken.None);
		}
	}

	/// <summary>
	/// <c>sshd</c> stays down for the whole wait: the wait polls on its timers until the timeout, then ends with the last probe (not connected, the retriable connect code, and the failure data the library reported for it:
	/// category <c>ConnectFailed</c>, retriable) and the elapsed time at or beyond the timeout. It does not fault, and every probe is a completed activity whose result carries the failure.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachableAsync_SshdDownPastTheTimeout_EndsNotConnectedWithTheConnectCodeAndDoesNotFault()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string node = SshdRestartLab.SINGLE_NODE;
		TimeSpan timeout = TimeSpan.FromSeconds(7);

		await SshdRestartLab.EnsureSshdUpAsync(lab, node, cancellationToken);
		await SshdRestartLab.StopSshdAsync(lab, node, cancellationToken);
		try
		{
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(labFixture.Options(lab), cancellationToken);
			DeviceWaitInputV2 input = new(ClabLabs.Target(lab, node)) { Interval = TimeSpan.FromSeconds(2), BackoffCoefficient = 1.0, MaxInterval = TimeSpan.FromSeconds(2), Timeout = timeout };

			(OrchestrationState state, DeviceProbeResultV2? probe) = await host.RunAsync<DeviceWaitInputV2, DeviceProbeResultV2>(
				NetTillerDTFxConstants.ORCH_DEVICE_WAIT_NAME, NetTillerDTFxConstants.ORCH_DEVICE_WAIT_VERSION, input, cancellationToken);

			Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
			Assert.NotNull(probe);
			Assert.False(probe!.Connected);
			Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, probe.ErrorCode);
			Assert.False(NetTillerFailure.IsNonRetriableCode(probe.ErrorCode));
			Assert.Equal(DeviceFailureKind.ConnectFailed, probe.FailureKind);
			Assert.True(probe.IsRetriable);
			Assert.True(probe.Duration >= timeout, $"The wait gave up after {probe.Duration.TotalSeconds:F1} s, before its {timeout.TotalSeconds:F0} s timeout.");

			ClabHistory? history = await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId);
			Assert.NotNull(history);
			int probes = history!.Scheduled(SshdRestartHistory.CONNECTION_TEST_ACTIVITY);
			Assert.True(probes >= 3, $"A 7 s wait with a 2 s interval must probe at least three times, the history shows {probes}.");
			Assert.Equal(probes, history.Completed(SshdRestartHistory.CONNECTION_TEST_ACTIVITY));
			Assert.Equal(probes - 1, history.Count(ClabHistory.TIMER_CREATED));
			Assert.Equal(0, history.Count(ClabHistory.TASK_FAILED));
			Assert.All(
				SshdRestartHistory.CompletedResults(history, SshdRestartHistory.CONNECTION_TEST_ACTIVITY),
				result => Assert.Contains($"\"errorCode\":\"{DeviceErrorCodes.CONNECT_FAILED}\"", result, StringComparison.Ordinal));
		}
		finally
		{
			await SshdRestartLab.EnsureSshdUpAsync(lab, node, CancellationToken.None);
		}
	}

	/// <summary>
	/// <c>sshd</c> goes away right after the apply and comes back before the verification window ends: the verification polls through the refusals (each one a failed read with the retriable connect code, followed by the
	/// verification's own timer), passes once the device is back, and the push ends <c>Applied</c> without a rollback. The device holds the change.
	/// </summary>
	[Fact]
	public async Task PushAsync_SshdGoneAfterTheApplyAndBackInTime_VerificationPollsThroughTheRefusalsAndTheChangeIsApplied()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string node = SshdRestartLab.SINGLE_NODE;
		const string file = "/var/tmp/nt-sshd-applied";
		const string gate = "/var/tmp/nt-sshd-applied.gate";

		await SshdRestartLab.EnsureSshdUpAsync(lab, node, cancellationToken);
		await ResetFilesAsync(lab, node, [file, gate], cancellationToken);
		try
		{
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(labFixture.Options(lab), cancellationToken);
			OrchestrationInstance instance = await StartPushAsync(host, lab, node, ChangeWithGate(file, gate, timeout: TimeSpan.FromSeconds(60), interval: TimeSpan.FromSeconds(3)));
			await StopSshdOnceTheFirstVerificationHasMismatchedAsync(host, lab, node, instance, cancellationToken);
			_ = await WaitForRefusalsAsync(host, instance, refusals: 2, cancellationToken);

			// The device comes back in the order an operator would restore it: the gate opens (from outside; exec needs no sshd), then sshd starts.
			_ = await FleetLabs.ShellOrFailAsync(lab, node, $"echo {GATE_OPEN} > {gate}", cancellationToken);
			await SshdRestartLab.StartSshdAsync(lab, node, cancellationToken);

			(OrchestrationState state, ConfigPushResultV2? result) = await host.WaitAsync<ConfigPushResultV2>(instance, cancellationToken: cancellationToken);

			Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
			Assert.NotNull(result);
			Assert.Equal(ConfigPushOutcome.Applied, result!.Outcome);
			Assert.Null(result.ErrorCode);
			Assert.True(result.ChangeApplied);
			Assert.False(result.RollbackAttempted);
			Assert.False(result.PartiallyApplied);
			Assert.False(result.Committed);
			Assert.False(result.Saved);
			Assert.True(result.SaveUnsupported, "A Linux device has no save command, so SaveIfSupported ends Applied with SaveUnsupported.");

			ClabHistory? history = await host.GetHistoryAsync(instance.InstanceId);
			Assert.NotNull(history);
			int refusals = SshdRestartHistory.FailedAttempts(history!, SshdRestartHistory.SEND_BATCH_ACTIVITY, DeviceErrorCodes.CONNECT_FAILED);
			Assert.True(refusals >= 2, $"The verification must have been refused at least twice, the history shows {refusals}.");
			Assert.False(NetTillerFailure.IsNonRetriableCode(DeviceErrorCodes.CONNECT_FAILED));

			// Every failed read was a refusal, and every read, refused or not, is one verification attempt: the one before the stop, the refusals, the one that passed.
			Assert.Equal(refusals, SshdRestartHistory.FailedAttempts(history!, SshdRestartHistory.SEND_BATCH_ACTIVITY));
			Assert.Equal(history!.Scheduled(SshdRestartHistory.SEND_BATCH_ACTIVITY), result.VerifyAttempts);
			Assert.True(result.VerifyAttempts >= refusals + 2, $"{result.VerifyAttempts} verification attempts cannot hold a mismatch before the stop, {refusals} refusals and the pass.");

			// The change was applied once and never undone.
			Assert.Equal(1, history.Scheduled(SshdRestartHistory.CONFIG_SEND_ACTIVITY));
			Assert.Equal(0, SshdRestartHistory.FailedAttempts(history, SshdRestartHistory.CONFIG_SEND_ACTIVITY));
			Assert.Equal("v1", await FleetLabs.ReadFileAsync(lab, node, file, cancellationToken));
		}
		finally
		{
			await SshdRestartLab.EnsureSshdUpAsync(lab, node, CancellationToken.None);
		}
	}

	/// <summary>
	/// <c>sshd</c> goes away right after the apply and comes back before the window ends, but the verification still cannot pass (the gate stays shut): after the refusals the reads mismatch until the timeout, and the rollback
	/// then runs against the live device and succeeds. The push ends <c>RolledBack</c> with the code of the LAST verification attempt (<c>VerifyFailed</c>, a mismatch, not the earlier refusals), and the device file is gone.
	/// </summary>
	[Fact]
	public async Task PushAsync_SshdGoneAfterTheApplyAndBackButTheVerificationNeverPasses_RollsBackOnTheLiveDevice()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string node = SshdRestartLab.SINGLE_NODE;
		const string file = "/var/tmp/nt-sshd-rolledback";
		const string gate = "/var/tmp/nt-sshd-rolledback.gate";

		await SshdRestartLab.EnsureSshdUpAsync(lab, node, cancellationToken);
		await ResetFilesAsync(lab, node, [file, gate], cancellationToken);
		try
		{
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(labFixture.Options(lab), cancellationToken);
			OrchestrationInstance instance = await StartPushAsync(host, lab, node, ChangeWithGate(file, gate, timeout: TimeSpan.FromSeconds(24), interval: TimeSpan.FromSeconds(3)));
			await StopSshdOnceTheFirstVerificationHasMismatchedAsync(host, lab, node, instance, cancellationToken);
			_ = await WaitForRefusalsAsync(host, instance, refusals: 2, cancellationToken);
			Assert.Equal("v1", await FleetLabs.ReadFileAsync(lab, node, file, cancellationToken));

			// sshd is back, the gate stays shut.
			await SshdRestartLab.StartSshdAsync(lab, node, cancellationToken);

			(OrchestrationState state, ConfigPushResultV2? result) = await host.WaitAsync<ConfigPushResultV2>(instance, cancellationToken: cancellationToken);

			Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
			Assert.NotNull(result);
			Assert.Equal(ConfigPushOutcome.RolledBack, result!.Outcome);
			Assert.Equal(DeviceErrorCodes.VERIFY_FAILED, result.ErrorCode);
			Assert.False(result.ChangeApplied);
			Assert.True(result.RollbackAttempted);
			Assert.False(result.Saved);
			Assert.False(result.PartiallyApplied);

			ClabHistory? history = await host.GetHistoryAsync(instance.InstanceId);
			Assert.NotNull(history);
			Assert.True(SshdRestartHistory.FailedAttempts(history!, SshdRestartHistory.SEND_BATCH_ACTIVITY, DeviceErrorCodes.CONNECT_FAILED) >= 2);
			Assert.True(SshdRestartHistory.CompletedAfterLastFailure(history, SshdRestartHistory.SEND_BATCH_ACTIVITY) >= 1, "After sshd came back the reads must reach the device and mismatch; the last verification attempt decided the code.");
			Assert.Equal(history.Scheduled(SshdRestartHistory.SEND_BATCH_ACTIVITY), result.VerifyAttempts);

			// Two Config/Send: the apply and the rollback, both completed (the rollback met a live sshd).
			Assert.Equal(2, history.Scheduled(SshdRestartHistory.CONFIG_SEND_ACTIVITY));
			Assert.Equal(2, history.Completed(SshdRestartHistory.CONFIG_SEND_ACTIVITY));
			Assert.Equal(0, SshdRestartHistory.FailedAttempts(history, SshdRestartHistory.CONFIG_SEND_ACTIVITY));
			Assert.False(await FleetLabs.ExistsAsync(lab, node, file, cancellationToken), $"{file} must be gone: the rollback removes it.");
		}
		finally
		{
			await SshdRestartLab.EnsureSshdUpAsync(lab, node, CancellationToken.None);
		}
	}

	/// <summary>
	/// <c>sshd</c> goes away right after the apply and STAYS down past the verification window: every read is refused (the retriable connect code keeps the verification polling until its timeout), the rollback is attempted
	/// and cannot reach the device, and the push ends <c>Failed</c> with the connect code, <c>ChangeApplied</c> and <c>RollbackAttempted</c>: the state that needs an operator, which the error says first (the advice to read the
	/// device before anything is sent to it again). The device still holds the change.
	/// </summary>
	[Fact]
	public async Task PushAsync_SshdGoneAfterTheApplyAndDownPastTheWindow_EndsFailedWithTheChangeStillOnTheDevice()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string node = SshdRestartLab.SINGLE_NODE;
		const string file = "/var/tmp/nt-sshd-down";
		const string gate = "/var/tmp/nt-sshd-down.gate";

		await SshdRestartLab.EnsureSshdUpAsync(lab, node, cancellationToken);
		await ResetFilesAsync(lab, node, [file, gate], cancellationToken);
		try
		{
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(labFixture.Options(lab), cancellationToken);
			OrchestrationInstance instance = await StartPushAsync(host, lab, node, ChangeWithGate(file, gate, timeout: TimeSpan.FromSeconds(14), interval: TimeSpan.FromSeconds(2)));
			await StopSshdOnceTheFirstVerificationHasMismatchedAsync(host, lab, node, instance, cancellationToken);

			// sshd stays down until the orchestration has given up.
			(OrchestrationState state, ConfigPushResultV2? result) = await host.WaitAsync<ConfigPushResultV2>(instance, cancellationToken: cancellationToken);

			Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
			Assert.NotNull(result);
			Assert.Equal(ConfigPushOutcome.Failed, result!.Outcome);
			Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, result.ErrorCode);
			Assert.True(result.ChangeApplied);
			Assert.True(result.RollbackAttempted);
			Assert.False(result.Saved);
			Assert.False(result.SaveUnsupported);
			Assert.False(result.PartiallyApplied);
			Assert.False(string.IsNullOrWhiteSpace(result.Error));

			// The error starts with the advice of a device that may not be in its pre-change state; the rest is the text of the last step that failed, the rollback, not the verification mismatch of the first read.
			Assert.StartsWith(UNKNOWN_STATE_ADVICE, result.Error, StringComparison.Ordinal);
			Assert.DoesNotContain("Verification did not pass", result.Error, StringComparison.Ordinal);

			ClabHistory? history = await host.GetHistoryAsync(instance.InstanceId);
			Assert.NotNull(history);
			int refusals = SshdRestartHistory.FailedAttempts(history!, SshdRestartHistory.SEND_BATCH_ACTIVITY, DeviceErrorCodes.CONNECT_FAILED);
			Assert.True(refusals >= 3, $"A 14 s window with a 2 s interval must see at least three refusals, the history shows {refusals}.");
			Assert.Equal(history!.Scheduled(SshdRestartHistory.SEND_BATCH_ACTIVITY), result.VerifyAttempts);
			Assert.Equal(1, history.Completed(SshdRestartHistory.SEND_BATCH_ACTIVITY));

			// Two Config/Send: the apply completed, the rollback was refused (the change client does not retry: one attempt, one failure).
			Assert.Equal(2, history.Scheduled(SshdRestartHistory.CONFIG_SEND_ACTIVITY));
			Assert.Equal(1, history.Completed(SshdRestartHistory.CONFIG_SEND_ACTIVITY));
			Assert.Equal(1, SshdRestartHistory.FailedAttempts(history, SshdRestartHistory.CONFIG_SEND_ACTIVITY, DeviceErrorCodes.CONNECT_FAILED));

			// What the device holds, seen from outside NetTiller: the change, never undone.
			Assert.Equal("v1", await FleetLabs.ReadFileAsync(lab, node, file, cancellationToken));
		}
		finally
		{
			await SshdRestartLab.EnsureSshdUpAsync(lab, node, CancellationToken.None);
		}
	}

	/// <summary>
	/// The failure budget against a node that went away: the canary is pushed, <c>sshd</c> of the next node is stopped inside the pause timer, and that node's push fails with the connect code (a change client is never retried).
	/// One failed device of three is 33.3 %, strictly more than an allowed 33 %: the rollout stops after that wave and the last node is never contacted.
	/// </summary>
	[Fact]
	public async Task FleetPushAsync_NodeGoneAfterTheCanaryWithABudgetOf33Percent_StopsTheRolloutAfterTheFailedWave()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string file = "/var/tmp/nt-sshd-fleet-budget33";

		(FleetPushResultV2 result, ClabHistory history, ClabHistory downChild) = await PushFleetWithTheMiddleNodeGoneAsync(lab, file, maxFailurePercent: 33, cancellationToken);

		Assert.False(result.CanaryHalted);
		FleetSummaryV2 summary = result.Summary;
		Assert.True(summary.Aborted);
		Assert.Equal("1 of 3 devices failed, more than the allowed 33%.", summary.AbortReason);
		Assert.Equal(3, summary.Total);
		Assert.Equal(1, summary.Succeeded);
		Assert.Equal(1, summary.Failed);
		Assert.Equal(1, summary.NotAttempted);
		Assert.Equal(1, summary.WavesCompleted);
		AssertEntry(summary, SshdRestartLab.FleetNodes[0], ConfigPushOutcome.Applied, failed: false, errorCode: null);
		AssertEntry(summary, SshdRestartLab.FleetNodes[1], ConfigPushOutcome.Failed, failed: true, errorCode: DeviceErrorCodes.CONNECT_FAILED);
		Assert.Equal([SshdRestartLab.FleetNodes[0], SshdRestartLab.FleetNodes[1]], summary.Devices.Select(static entry => entry.Name));

		// The third node was never contacted: two children only, and it holds nothing.
		Assert.Equal(2, history.ChildInstanceIds.Count);
		AssertDownChildWasRefusedOnce(downChild);
		Assert.Equal("v1", await FleetLabs.ReadFileAsync(lab, SshdRestartLab.FleetNodes[0], file, cancellationToken));
		Assert.False(await FleetLabs.ExistsAsync(lab, SshdRestartLab.FleetNodes[1], file, cancellationToken));
		Assert.False(await FleetLabs.ExistsAsync(lab, SshdRestartLab.FleetNodes[2], file, cancellationToken));
	}

	/// <summary>
	/// The same node and the same failure with a budget of 34 %: one failed device of three (33.3 %) is within it, so the rollout goes on past the node that went away and pushes the last node. The run ends not aborted, two
	/// succeeded and one failed.
	/// </summary>
	[Fact]
	public async Task FleetPushAsync_NodeGoneAfterTheCanaryWithABudgetOf34Percent_ContinuesPastTheFailedNode()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string file = "/var/tmp/nt-sshd-fleet-budget34";

		(FleetPushResultV2 result, ClabHistory history, ClabHistory downChild) = await PushFleetWithTheMiddleNodeGoneAsync(lab, file, maxFailurePercent: 34, cancellationToken);

		Assert.False(result.CanaryHalted);
		FleetSummaryV2 summary = result.Summary;
		Assert.False(summary.Aborted);
		Assert.Null(summary.AbortReason);
		Assert.Equal(3, summary.Total);
		Assert.Equal(2, summary.Succeeded);
		Assert.Equal(1, summary.Failed);
		Assert.Equal(0, summary.NotAttempted);
		Assert.Equal(2, summary.WavesCompleted);
		AssertEntry(summary, SshdRestartLab.FleetNodes[0], ConfigPushOutcome.Applied, failed: false, errorCode: null);
		AssertEntry(summary, SshdRestartLab.FleetNodes[1], ConfigPushOutcome.Failed, failed: true, errorCode: DeviceErrorCodes.CONNECT_FAILED);
		AssertEntry(summary, SshdRestartLab.FleetNodes[2], ConfigPushOutcome.Applied, failed: false, errorCode: null);

		Assert.Equal(3, history.ChildInstanceIds.Count);
		AssertDownChildWasRefusedOnce(downChild);
		Assert.Equal("v1", await FleetLabs.ReadFileAsync(lab, SshdRestartLab.FleetNodes[0], file, cancellationToken));
		Assert.False(await FleetLabs.ExistsAsync(lab, SshdRestartLab.FleetNodes[1], file, cancellationToken));
		Assert.Equal("v1", await FleetLabs.ReadFileAsync(lab, SshdRestartLab.FleetNodes[2], file, cancellationToken));
	}

	/// <summary>Builds the change of the single-device pushes: write <c>v1</c> to a file, verify by reading a gate file that holds <c>open</c> only once the test opens it, remove the file to roll back.</summary>
	private static ConfigChangeV2 ChangeWithGate(string file, string gate, TimeSpan timeout, TimeSpan interval) => new([$"echo v1 > {file}"])
	{
		BackupBeforeChange = false,
		CaptureAfterChange = false,
		SaveMode = ConfigPushSaveMode.SaveIfSupported,
		RollbackCommands = [$"rm -f {file}"],
		Verify = new ConfigVerifyV2([$"cat {gate}"], [$@"^{GATE_OPEN}\r?$"]) { Timeout = timeout, Interval = interval, BackoffCoefficient = 1.0, MaxInterval = interval },
	};

	private static async Task ResetFilesAsync(DeployedContainerLab lab, string node, IReadOnlyList<string> files, CancellationToken cancellationToken)
	{
		_ = await FleetLabs.ShellOrFailAsync(lab, node, $"rm -f {string.Join(' ', files)}", cancellationToken);
		foreach (string file in files)
		{
			Assert.False(await FleetLabs.ExistsAsync(lab, node, file, cancellationToken), $"{file} must not exist on {node} before the test.");
		}
	}

	private static Task<OrchestrationInstance> StartPushAsync(NetTillerWorkerHost host, DeployedContainerLab lab, string node, ConfigChangeV2 change) =>
		host.StartOrchestrationAsync(
			NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME,
			NetTillerDTFxConstants.ORCH_CONFIG_PUSH_VERSION,
			new ConfigPushInputV2(ClabLabs.Target(lab, node), change) { Retry = _singleAttempt });

	/// <summary>
	/// Waits until the apply has completed, the first verification read has reached the live <c>sshd</c> and mismatched (the gate is shut) and the orchestration sits on the timer before the next read, then stops
	/// <c>sshd</c>. The interval of the timer is far longer than the stop takes, so the next read is the first one that is refused.
	/// </summary>
	private static async Task StopSshdOnceTheFirstVerificationHasMismatchedAsync(NetTillerWorkerHost host, DeployedContainerLab lab, string node, OrchestrationInstance instance, CancellationToken cancellationToken)
	{
		ClabHistory history = await host.WaitForHistoryAsync(
			instance.InstanceId,
			static candidate => candidate.Completed(SshdRestartHistory.CONFIG_SEND_ACTIVITY) >= 1 && candidate.Completed(SshdRestartHistory.SEND_BATCH_ACTIVITY) >= 1 && candidate.Count(ClabHistory.TIMER_CREATED) >= 1,
			_historyTimeout,
			"the apply, a first verification read that mismatched, and the timer before the next one",
			cancellationToken);
		Assert.Equal(0, SshdRestartHistory.FailedAttempts(history, SshdRestartHistory.SEND_BATCH_ACTIVITY));

		await SshdRestartLab.StopSshdAsync(lab, node, cancellationToken);
	}

	private static Task<ClabHistory> WaitForRefusalsAsync(NetTillerWorkerHost host, OrchestrationInstance instance, int refusals, CancellationToken cancellationToken) =>
		host.WaitForHistoryAsync(
			instance.InstanceId,
			candidate => SshdRestartHistory.FailedAttempts(candidate, SshdRestartHistory.SEND_BATCH_ACTIVITY, DeviceErrorCodes.CONNECT_FAILED) >= refusals,
			_historyTimeout,
			$"{refusals} verification reads refused with {DeviceErrorCodes.CONNECT_FAILED}",
			cancellationToken);

	/// <summary>
	/// Pushes a file to the three nodes of the fleet (the first is the canary, the second is the one that goes away, the third follows) one device per wave, stopping the <c>sshd</c> of the second node inside the pause timer
	/// that follows the canary, and returns the finished push, the history of the parent and the history of the second node's child.
	/// </summary>
	private async Task<(FleetPushResultV2 Result, ClabHistory History, ClabHistory DownChild)> PushFleetWithTheMiddleNodeGoneAsync(DeployedContainerLab lab, string file, int maxFailurePercent, CancellationToken cancellationToken)
	{
		string down = SshdRestartLab.FleetNodes[1];
		foreach (string node in SshdRestartLab.FleetNodes)
		{
			await SshdRestartLab.EnsureSshdUpAsync(lab, node, cancellationToken);
			await ResetFilesAsync(lab, node, [file], cancellationToken);
		}

		try
		{
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync(labFixture.Options(lab), cancellationToken);
			ConfigChangeV2 change = new([$"echo v1 > {file}"]) { BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None };
			List<DeviceTargetV2> targets = [.. SshdRestartLab.FleetNodes.Select(node => ClabLabs.Target(lab, node))];
			FleetPushInputV2 input = new(targets, change) { CanaryCount = 1, WaveSize = 1, PauseBetweenWaves = _fleetPause, MaxFailurePercent = maxFailurePercent, Retry = _singleAttempt };
			OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_FLEET_PUSH_NAME, NetTillerDTFxConstants.ORCH_FLEET_PUSH_VERSION, input);

			// The canary's push has finished and the pause before the first regular wave is running: stop sshd of the next node now, well inside the pause.
			ClabHistory beforeStop = await host.WaitForHistoryAsync(
				instance.InstanceId,
				static candidate => candidate.ChildrenFinished(SshdRestartHistory.CONFIG_PUSH_ORCHESTRATION) >= 1 && candidate.Count(ClabHistory.TIMER_CREATED) >= 1,
				_historyTimeout,
				"the canary's push and the pause timer before the next wave",
				cancellationToken);
			Assert.True(beforeStop.ChildInstanceIds.Count == 1, "The pause before the next wave elapsed before sshd could be stopped: the node was already being pushed.");
			await SshdRestartLab.StopSshdAsync(lab, down, cancellationToken);

			(OrchestrationState state, FleetPushResultV2? result) = await host.WaitAsync<FleetPushResultV2>(instance, cancellationToken: cancellationToken);
			Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
			Assert.NotNull(result);

			IReadOnlyList<(OrchestrationState State, ClabHistory History)> tree = await host.GetTreeAsync(instance.InstanceId);
			ClabHistory root = tree[0].History;
			ClabHistory downChild = tree.Skip(1).Single(node => node.State.Input?.Contains($"\"{down}\"", StringComparison.Ordinal) == true).History;
			return (result!, root, downChild);
		}
		finally
		{
			await SshdRestartLab.EnsureSshdUpAsync(lab, down, CancellationToken.None);
		}
	}

	private static void AssertEntry(FleetSummaryV2 summary, string name, ConfigPushOutcome outcome, bool failed, string? errorCode)
	{
		FleetDeviceEntryV2 entry = Assert.Single(summary.Devices, device => device.Name == name);
		Assert.Equal(outcome.ToString(), entry.Outcome);
		Assert.Equal(failed, entry.Failed);
		Assert.Equal(errorCode, entry.ErrorCode);
	}

	/// <summary>The child of the node that went away: one apply, refused with the retriable connect code, never retried by the orchestration (a change client has no retry), no verification, no timer.</summary>
	private static void AssertDownChildWasRefusedOnce(ClabHistory child)
	{
		Assert.Equal(1, child.Scheduled(SshdRestartHistory.CONFIG_SEND_ACTIVITY));
		Assert.Equal(1, SshdRestartHistory.FailedAttempts(child, SshdRestartHistory.CONFIG_SEND_ACTIVITY, DeviceErrorCodes.CONNECT_FAILED));
		Assert.Equal(0, child.Scheduled(SshdRestartHistory.SEND_BATCH_ACTIVITY));
		Assert.Equal(0, child.Count(ClabHistory.TIMER_CREATED));
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

public sealed partial class SshdRestartContainerLabTests
{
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

		(FleetPushResultV2 result, WorkflowHistory history, WorkflowHistory downChild) = await PushFleetWithTheMiddleNodeGoneAsync(lab, file, maxFailurePercent: 33, cancellationToken);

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

		(FleetPushResultV2 result, WorkflowHistory history, WorkflowHistory downChild) = await PushFleetWithTheMiddleNodeGoneAsync(lab, file, maxFailurePercent: 34, cancellationToken);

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

	/// <summary>
	/// Pushes a file to the three nodes of the fleet (the first is the canary, the second is the one that goes away, the third follows) one device per wave, stopping the <c>sshd</c> of the second node inside the pause timer
	/// that follows the canary, and returns the finished push, the history of the parent and the history of the second node's child.
	/// </summary>
	private async Task<(FleetPushResultV2 Result, WorkflowHistory History, WorkflowHistory DownChild)> PushFleetWithTheMiddleNodeGoneAsync(DeployedContainerLab lab, string file, int maxFailurePercent, CancellationToken cancellationToken)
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
			ConfigChangeV2 change = new([$"echo v1 > {file}"]) { BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None, NoDefaultErrorPattern = true };
			List<DeviceTargetV2> targets = [.. SshdRestartLab.FleetNodes.Select(node => ClabLabs.Target(lab, node))];
			FleetPushInputV2 input = new(targets, change) { CanaryCount = 1, WaveSize = 1, PauseBetweenWaves = _fleetPause, MaxFailurePercent = maxFailurePercent, Retry = _singleAttempt };
			WorkflowInstanceId instance = await host.StartWorkflowAsync(NetTillerWorkflowConstants.WORKFLOW_FLEET_PUSH_NAME, NetTillerWorkflowConstants.WORKFLOW_FLEET_PUSH_VERSION, input);

			// The canary's push has finished and the pause before the first regular wave is running: stop sshd of the next node now, well inside the pause.
			WorkflowHistory beforeStop = await host.WaitForHistoryAsync(
				instance.InstanceId,
				static candidate => candidate.ChildrenFinished(SshdRestartHistory.CONFIG_PUSH_WORKFLOW) >= 1 && candidate.TimerCreatedCount() >= 1,
				_historyTimeout,
				"the canary's push and the pause timer before the next wave",
				cancellationToken);
			Assert.True(beforeStop.ChildInstanceIds.Count == 1, "The pause before the next wave elapsed before sshd could be stopped: the node was already being pushed.");
			await SshdRestartLab.StopSshdAsync(lab, down, cancellationToken);

			(WorkflowSnapshot state, FleetPushResultV2? result) = await host.WaitAsync<FleetPushResultV2>(instance, cancellationToken: cancellationToken);
			Assert.Equal(WorkflowStatus.Completed, state.Status);
			Assert.NotNull(result);

			IReadOnlyList<(WorkflowSnapshot State, WorkflowHistory History)> tree = await host.GetTreeAsync(instance.InstanceId, cancellationToken);
			WorkflowHistory root = tree[0].History;
			// The child of the node that went away is the one its parent created with that node's name in the input.
			string downChildId = root.Events.OfType<SubWorkflowCreatedRecord>().Single(record => record.Input?.Contains($"\"{down}\"", StringComparison.Ordinal) == true).InstanceId!;
			WorkflowHistory downChild = tree.Single(node => node.State.Instance.InstanceId == downChildId).History;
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

	/// <summary>The child of the node that went away: one apply, refused with the retriable connect code, never retried by the workflow (a change client has no retry), no verification, no timer.</summary>
	private static void AssertDownChildWasRefusedOnce(WorkflowHistory child)
	{
		Assert.Equal(1, child.Scheduled(SshdRestartHistory.CONFIG_SEND_STEP));
		Assert.Equal(1, SshdRestartHistory.FailedAttempts(child, SshdRestartHistory.CONFIG_SEND_STEP, DeviceErrorCodes.CONNECT_FAILED));
		Assert.Equal(0, child.Scheduled(SshdRestartHistory.SEND_BATCH_STEP));
		Assert.Equal(0, child.TimerCreatedCount());
	}
}

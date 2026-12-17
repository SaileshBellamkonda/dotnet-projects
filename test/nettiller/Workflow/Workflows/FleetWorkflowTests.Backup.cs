// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Workflow.Harness;

using static GoldBull.NetTiller.Workflow.NetTillerWorkflowConstants;

namespace GoldBull.NetTiller.Workflow.Workflows;

public sealed partial class FleetWorkflowTests
{
	#region FleetBackupWorkflow

	/// <summary>
	/// Verifies that two names in the previous hashes that differ only by case fail a fleet backup at its input validation, with a message that names no device, before
	/// any device is contacted (copying them into the case-insensitive map the run compares against would throw the BCL's duplicate-key error).
	/// </summary>
	[Fact]
	public async Task FleetBackup_PreviousHashesDifferingOnlyByCase_FailsAtInputValidation()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FleetBackupInputV2 input = new(NetTillerWorkflowTestData.Targets(2))
		{
			PreviousHashes = new Dictionary<string, string> { ["edge-Router"] = Sha("a"), ["EDGE-router"] = Sha("b") },
		};

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(WORKFLOW_FLEET_BACKUP_NAME, WORKFLOW_FLEET_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Failed, run.Status);
		Assert.Contains("differ only by case", run.FailureDetails?.ErrorMessage, StringComparison.Ordinal);
		Assert.DoesNotContain("edge", run.FailureDetails?.ErrorMessage, StringComparison.OrdinalIgnoreCase);
		Assert.Empty(harness.Fleet.Log);
	}

	/// <summary>
	/// Verifies that a fleet backup reports each device's previous and new hash and changed flag, and records a failed device without configuration text.
	/// </summary>
	[Fact]
	public async Task FleetBackup_ReportsHashesAndChangedFlagPerDevice()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		harness.Fleet.Device("r1").Running.Add("hostname r1");
		harness.Fleet.Device("r2").Running.Add("hostname r2");
		harness.Fleet.Device("r3").Running.Add("hostname r3");
		harness.Fleet.Device("r4").OnGetConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.AUTH_FAILED, "Authentication was rejected.");
		FleetBackupInputV2 input = new(NetTillerWorkflowTestData.Targets(4))
		{
			MaxParallel = 2,
			Retry = NetTillerWorkflowTestData.FastRetry,
			PreviousHashes = new Dictionary<string, string>
			{
				["R1"] = Sha("hostname r1"),
				["r2"] = Sha("something else"),
			},
		};

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(WORKFLOW_FLEET_BACKUP_NAME, WORKFLOW_FLEET_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.Equal(3, summary.Succeeded);
		Assert.Equal(1, summary.Failed);
		Assert.False(Entry(summary, "r1").Changed);
		Assert.Equal(Sha("hostname r1"), Entry(summary, "r1").AfterSha256);
		Assert.True(Entry(summary, "r2").Changed);
		Assert.Equal(Sha("something else"), Entry(summary, "r2").BeforeSha256);
		Assert.True(Entry(summary, "r3").Changed);
		Assert.Null(Entry(summary, "r3").BeforeSha256);
		Assert.True(Entry(summary, "r4").Failed);
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, Entry(summary, "r4").ErrorCode);
		Assert.Null(Entry(summary, "r4").Changed);
	}

	/// <summary>
	/// Verifies that the scheduled backup waits on a durable timer between iterations, continues as new, and carries the latest hashes so the next iteration reports only real changes.
	/// </summary>
	[Fact]
	public async Task ScheduledBackup_RunsIterationsAndCarriesHashesAcrossContinueAsNew()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		harness.Fleet.Device("r1").OnGetConfig = (_, _) => "stable";
		harness.Fleet.Device("r2").OnGetConfig = (index, _) => index == 0 ? "before" : "after";
		FleetScheduledBackupInputV2 input = new(NetTillerWorkflowTestData.Targets(2)) { Interval = TimeSpan.FromMilliseconds(100), MaxIterations = 2 };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(WORKFLOW_FLEET_SCHEDULED_BACKUP_NAME, WORKFLOW_FLEET_SCHEDULED_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		IReadOnlyList<HarnessExecutionInfo> executions = harness.GetExecutions(run.Instance.InstanceId);
		Assert.Equal([WorkflowStatus.ContinuedAsNew, WorkflowStatus.Completed], executions.Select(static execution => execution.Status));
		Assert.Equal(1, NetTillerWorkflowTestData.TimerCount(harness.GetHistory(executions[0].Instance)));
		Assert.Equal(0, NetTillerWorkflowTestData.TimerCount(harness.GetHistory(executions[1].Instance)));
		FleetSummaryV2 last = run.Result.Summary;
		Assert.False(Entry(last, "r1").Changed);
		Assert.True(Entry(last, "r2").Changed);
		Assert.Equal(Sha("before"), Entry(last, "r2").BeforeSha256);
		Assert.Equal(Sha("after"), Entry(last, "r2").AfterSha256);
		Assert.Equal(2, harness.Fleet.Device("r1").Calls("Get"));
	}

	/// <summary>
	/// Verifies that a scheduled backup still receives the final result of a child fleet run that itself continued as new (a fleet above the per-run limit does this in production).
	/// </summary>
	[Fact]
	public async Task ScheduledBackup_ChildFleetThatContinuesAsNew_DeliversTheWholeResult()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		DeviceTargetV2[] targets = NetTillerWorkflowTestData.Targets(3);
		FleetScheduledBackupInputV2 input = new(targets) { Interval = TimeSpan.FromHours(1), MaxIterations = 1, MaxParallel = 1, ContinueAsNewEvery = 2 };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(WORKFLOW_FLEET_SCHEDULED_BACKUP_NAME, WORKFLOW_FLEET_SCHEDULED_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(targets.Select(static target => target.Name), run.Result.Summary.Devices.Select(static entry => entry.Name));
		Assert.Equal(3, run.Result.Summary.Succeeded);
		Assert.All(targets, target => Assert.Equal(1, harness.Fleet.Device(target.Host).Calls("Get")));
		string fleetChildId = harness.GetHistory(run.Instance).OfType<SubWorkflowCreatedRecord>().Single().InstanceId!;
		Assert.Equal(2, harness.GetExecutions(fleetChildId).Count);
	}

	/// <summary>
	/// Verifies that two names in the previous hashes that differ only by case (the workflows compare names ignoring case, so they cannot be told apart) fail the
	/// scheduled backup at its input validation with a clear message, before a child run is started and before any device is contacted, instead of throwing from the
	/// copy of the hashes halfway through the run. The message does not name a device.
	/// </summary>
	[Fact]
	public async Task ScheduledBackup_PreviousHashesDifferingOnlyByCase_FailsAtInputValidation()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FleetScheduledBackupInputV2 input = new(NetTillerWorkflowTestData.Targets(2))
		{
			Interval = TimeSpan.FromHours(1),
			MaxIterations = 1,
			PreviousHashes = new Dictionary<string, string> { ["edge-Router"] = Sha("a"), ["EDGE-router"] = Sha("b") },
		};

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(WORKFLOW_FLEET_SCHEDULED_BACKUP_NAME, WORKFLOW_FLEET_SCHEDULED_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Failed, run.Status);
		Assert.Contains("differ only by case", run.FailureDetails?.ErrorMessage, StringComparison.Ordinal);
		Assert.DoesNotContain("edge", run.FailureDetails?.ErrorMessage, StringComparison.OrdinalIgnoreCase);
		Assert.Empty(harness.Fleet.Log);
		Assert.Empty(harness.GetHistory(run.Instance).OfType<SubWorkflowCreatedRecord>());
	}

	/// <summary>
	/// Verifies that a scheduled backup whose interval is longer than the bound on a wait (366 days) fails at its input validation, before the first backup: the time of the
	/// timer after the run (<c>CurrentUtcDateTime + Interval</c>) would overflow.
	/// </summary>
	[Fact]
	public async Task ScheduledBackup_IntervalBeyondTheBound_FailsBeforeAnyBackup()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FleetScheduledBackupInputV2 input = new(NetTillerWorkflowTestData.Targets(2)) { Interval = TimeSpan.MaxValue, MaxIterations = 2 };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(WORKFLOW_FLEET_SCHEDULED_BACKUP_NAME, WORKFLOW_FLEET_SCHEDULED_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Failed, run.Status);
		Assert.Contains("polling intervals must not exceed 366 days", run.FailureDetails?.ErrorMessage, StringComparison.Ordinal);
		Assert.Empty(harness.Fleet.Log);
	}

	/// <summary>
	/// Verifies that a schedule limited to one iteration completes at once without waiting.
	/// </summary>
	[Fact]
	public async Task ScheduledBackup_SingleIteration_CompletesWithoutTimer()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FleetScheduledBackupInputV2 input = new(NetTillerWorkflowTestData.Targets(2)) { Interval = TimeSpan.FromHours(1), MaxIterations = 1 };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(WORKFLOW_FLEET_SCHEDULED_BACKUP_NAME, WORKFLOW_FLEET_SCHEDULED_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, run.Result.Summary.Succeeded);
		Assert.Single(harness.GetExecutions(run.Instance.InstanceId));
		Assert.Equal(0, NetTillerWorkflowTestData.TimerCount(harness.GetHistory(run.Instance)));
	}

	/// <summary>
	/// Verifies that a backup run that faults does not stop the schedule: the iteration is recorded as aborted and the next one still runs after the timer.
	/// </summary>
	[Fact]
	public async Task ScheduledBackup_FaultingBackupRun_DoesNotStopTheSchedule()
	{
		// Arrange
		HarnessOptions options = new() { WorkflowTypes = [typeof(FleetScheduledBackupWorkflow), typeof(FaultingFleetBackupWorkflow)] };
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start(options);
		FleetScheduledBackupInputV2 input = new(NetTillerWorkflowTestData.Targets(3)) { Interval = TimeSpan.FromMilliseconds(50), MaxIterations = 2 };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(WORKFLOW_FLEET_SCHEDULED_BACKUP_NAME, WORKFLOW_FLEET_SCHEDULED_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, harness.GetExecutions(run.Instance.InstanceId).Count);
		Assert.True(run.Result.Summary.Aborted);
		Assert.Equal(3, run.Result.Summary.NotAttempted);
		Assert.Empty(run.Result.Summary.Devices);
	}

	#endregion
}

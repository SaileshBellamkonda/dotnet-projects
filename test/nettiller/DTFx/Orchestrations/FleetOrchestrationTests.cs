// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using DurableTask.Core.History;

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs the fleet orchestrations for commands and backups (waves, failure budget, continue-as-new, carry-over) on the
/// real in-process engine against fake activities. Every run's history is also replayed offline by the harness.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FleetOrchestrationTests
{
	private static readonly string[] _failingDevices = ["r1", "r2", "r3"];

	private static string Sha(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

	private static FleetDeviceEntryV2 Entry(FleetSummaryV2 summary, string name) => summary.Devices.Single(entry => entry.Name == name);

	#region FleetRunCommandsOrchestration

	/// <summary>
	/// Verifies that devices run in waves of the requested size, in input order, one child orchestration per device, and that no more than the requested number of devices are ever in
	/// flight. The fake devices answer after 100 ms so that a wave that ignored its limit would show; that they do overlap is not asserted here, because how many of them a real 100 ms
	/// window catches depends on the machine (the overlap has its own test, which does not depend on time).
	/// </summary>
	[Fact]
	public async Task FleetRun_AllDevicesSucceed_RunsInBoundedWaves()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2[] targets = OrchestrationTestData.Targets(7);
		foreach (DeviceTargetV2 target in targets)
		{
			harness.Fleet.Device(target.Host).Latency = TimeSpan.FromMilliseconds(100);
		}

		FleetRunInputV2 input = new(targets, OrchestrationTestData.ShowSpec) { MaxParallel = 3 };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_RUN_NAME, ORCH_FLEET_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.Equal(7, summary.Total);
		Assert.Equal(7, summary.Succeeded);
		Assert.Equal(0, summary.Failed);
		Assert.Equal(0, summary.NotAttempted);
		Assert.False(summary.Aborted);
		Assert.Equal(3, summary.WavesCompleted);
		Assert.Equal(targets.Select(static target => target.Name), summary.Devices.Select(static entry => entry.Name));
		Assert.All(summary.Devices, static entry => Assert.Equal("Succeeded", entry.Outcome));
		Assert.All(summary.Devices, static entry => Assert.Null(entry.Commands));
		Assert.True(harness.Fleet.MaxInFlight <= 3, $"{harness.Fleet.MaxInFlight} devices were in flight at once, more than the wave size of 3.");
		IReadOnlyList<HistoryEvent> history = await harness.GetHistoryAsync(run.Instance);
		Assert.Equal(7, OrchestrationTestData.ChildCount(history));
		Assert.Equal(0, OrchestrationTestData.TimerCount(history));
	}

	/// <summary>
	/// Verifies, without depending on any latency, that the devices of a wave really run at the same time and never more than the wave size: every device of a wave waits (bounded) at a
	/// barrier for the two others to arrive before it answers, so it can only be passed when the three of them are in flight together, and the count of devices in flight
	/// (which the wave size limits) cannot go past it.
	/// </summary>
	[Fact]
	public async Task FleetRun_DevicesOfAWave_RunAtTheSameTimeButNeverMoreThanTheWaveSize()
	{
		// Arrange
		const int WAVE_SIZE = 3;
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		using Barrier wave = new(WAVE_SIZE);
		int notTogether = 0;
		DeviceTargetV2[] targets = OrchestrationTestData.Targets(2 * WAVE_SIZE);
		foreach (DeviceTargetV2 target in targets)
		{
			harness.Fleet.Device(target.Host).OnCommand = (_, _) =>
			{
				if (!wave.SignalAndWait(TimeSpan.FromSeconds(30)))
				{
					_ = Interlocked.Increment(ref notTogether);
				}

				return "ok";
			};
		}

		FleetRunInputV2 input = new(targets, OrchestrationTestData.ShowSpec) { MaxParallel = WAVE_SIZE };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_RUN_NAME, ORCH_FLEET_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.Equal(0, notTogether);
		Assert.Equal(targets.Length, summary.Succeeded);
		Assert.Equal(2, summary.WavesCompleted);
		Assert.Equal(WAVE_SIZE, harness.Fleet.MaxInFlight);
	}

	/// <summary>
	/// Verifies that failed devices are counted with their error codes while the run keeps going and completes.
	/// </summary>
	[Fact]
	public async Task FleetRun_DeviceFailures_AreCountedAndTheRunCompletes()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r2").OnCommand = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.AUTH_FAILED, "Authentication was rejected.");
		harness.Fleet.Device("r5").OnCommand = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.HOST_KEY_REJECTED, "The host key was rejected.");
		FleetRunInputV2 input = new(OrchestrationTestData.Targets(6), OrchestrationTestData.ShowSpec) { MaxParallel = 2, Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_RUN_NAME, ORCH_FLEET_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, run.State.OrchestrationStatus);
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.Equal(4, summary.Succeeded);
		Assert.Equal(2, summary.Failed);
		Assert.False(summary.Aborted);
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, Entry(summary, "r2").ErrorCode);
		Assert.Equal(DeviceErrorCodes.HOST_KEY_REJECTED, Entry(summary, "r5").ErrorCode);
		Assert.True(Entry(summary, "r2").Failed);
		Assert.False(Entry(summary, "r1").Failed);
	}

	/// <summary>
	/// Verifies that the run stops once the failed share of the whole fleet exceeds the budget, and counts what was not attempted.
	/// </summary>
	[Fact]
	public async Task FleetRun_FailureBudgetExceeded_AbortsAndCountsNotAttempted()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		foreach (string name in _failingDevices)
		{
			harness.Fleet.Device(name).OnCommand = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.AUTH_FAILED, "Authentication was rejected.");
		}

		FleetRunInputV2 input = new(OrchestrationTestData.Targets(10), OrchestrationTestData.ShowSpec) { MaxParallel = 2, MaxFailurePercent = 20 };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_RUN_NAME, ORCH_FLEET_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.True(summary.Aborted);
		Assert.Contains("3 of 10", summary.AbortReason, StringComparison.Ordinal);
		Assert.Equal(4, summary.Devices.Count);
		Assert.Equal(6, summary.NotAttempted);
		Assert.Equal(3, summary.Failed);
		Assert.Equal(1, summary.Succeeded);
		Assert.Equal(0, harness.Fleet.Device("r5").Calls("Batch"));
	}

	/// <summary>
	/// Verifies that a run configured not to continue stops after the wave that contained the first failure.
	/// </summary>
	[Fact]
	public async Task FleetRun_ContinueOnDeviceFailureFalse_StopsAfterTheFailingWave()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.AUTH_FAILED, "Authentication was rejected.");
		FleetRunInputV2 input = new(OrchestrationTestData.Targets(6), OrchestrationTestData.ShowSpec) { MaxParallel = 2, ContinueOnDeviceFailure = false };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_RUN_NAME, ORCH_FLEET_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.True(summary.Aborted);
		Assert.Equal(2, summary.Devices.Count);
		Assert.Equal(4, summary.NotAttempted);
		Assert.Equal(0, harness.Fleet.Device("r3").Calls("Batch"));
	}

	/// <summary>
	/// Verifies that the parent continues as new every N devices and carries the summary, so the final result lists every device once, in order.
	/// </summary>
	[Fact]
	public async Task FleetRun_ContinueAsNew_CarriesProgressAcrossExecutions()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r6").OnCommand = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.AUTH_FAILED, "Authentication was rejected.");
		DeviceTargetV2[] targets = OrchestrationTestData.Targets(9);
		FleetRunInputV2 input = new(targets, OrchestrationTestData.ShowSpec) { MaxParallel = 2, ContinueAsNewEvery = 4 };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_RUN_NAME, ORCH_FLEET_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		IReadOnlyList<OrchestrationState> executions = await harness.GetExecutionsAsync(run.Instance.InstanceId);
		Assert.Equal(3, executions.Count);
		Assert.Equal([OrchestrationStatus.ContinuedAsNew, OrchestrationStatus.ContinuedAsNew, OrchestrationStatus.Completed], executions.Select(static state => state.OrchestrationStatus));
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.Equal(targets.Select(static target => target.Name), summary.Devices.Select(static entry => entry.Name));
		Assert.Equal(8, summary.Succeeded);
		Assert.Equal(1, summary.Failed);
		Assert.Equal(0, summary.NotAttempted);
		Assert.All(targets, target => Assert.Equal(1, harness.Fleet.Device(target.Host).Calls("Batch")));
	}

	/// <summary>
	/// Verifies that a target list above the cap fails the orchestration with a clear message before anything is scheduled.
	/// </summary>
	[Fact]
	public async Task FleetRun_MoreThanMaxTargets_FailsBeforeScheduling()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FleetRunInputV2 input = new(OrchestrationTestData.Targets(MAX_FLEET_TARGETS + 1), OrchestrationTestData.ShowSpec);

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_RUN_NAME, ORCH_FLEET_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("at most 500 targets but 501", run.State.Output, StringComparison.Ordinal);
		Assert.Equal(0, OrchestrationTestData.ChildCount(await harness.GetHistoryAsync(run.Instance)));
		Assert.Empty(harness.Fleet.Log);
	}

	/// <summary>
	/// Verifies that a repeated device name (ignoring case) is rejected, so one run can never work on the same device twice at once.
	/// </summary>
	[Fact]
	public async Task FleetRun_DuplicateNames_FailsBeforeScheduling()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FleetRunInputV2 input = new([OrchestrationTestData.Target("r1"), OrchestrationTestData.Target("R1")], OrchestrationTestData.ShowSpec);

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_RUN_NAME, ORCH_FLEET_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("repeats the name", run.State.Output, StringComparison.Ordinal);
		Assert.Empty(harness.Fleet.Log);
	}

	/// <summary>
	/// Verifies that a child orchestration that faults is recorded as a failed device with the code from its failure, without faulting the fleet.
	/// </summary>
	[Fact]
	public async Task FleetRun_FaultingChild_IsRecordedAsFailedDevice()
	{
		// Arrange
		HarnessOptions options = new() { OrchestrationTypes = [typeof(FleetRunCommandsOrchestration), typeof(FaultingDeviceRunOrchestration)] };
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(options, TestContext.Current.CancellationToken);
		FleetRunInputV2 input = new(OrchestrationTestData.Targets(3), OrchestrationTestData.ShowSpec) { MaxParallel = 3 };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_RUN_NAME, ORCH_FLEET_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, run.State.OrchestrationStatus);
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.Equal(1, summary.Failed);
		Assert.Equal(2, summary.Succeeded);
		Assert.Equal("Failed", Entry(summary, "r2").Outcome);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, Entry(summary, "r2").ErrorCode);
	}

	/// <summary>
	/// Verifies that outputs are omitted from the fleet result by default (the children skip them) and kept only on request.
	/// </summary>
	[Fact]
	public async Task FleetRun_IncludeOutputs_ControlsWhatTheSummaryKeeps()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").Running.Add("hostname r1");
		DeviceTargetV2[] targets = OrchestrationTestData.Targets(1);

		// Act
		FleetSummaryV2 omitted = (await harness.RunAsync<FleetResultV2>(ORCH_FLEET_RUN_NAME, ORCH_FLEET_RUN_VERSION, new FleetRunInputV2(targets, OrchestrationTestData.ShowSpec), TestContext.Current.CancellationToken)).Result.Summary;
		FleetSummaryV2 kept = (await harness.RunAsync<FleetResultV2>(ORCH_FLEET_RUN_NAME, ORCH_FLEET_RUN_VERSION, new FleetRunInputV2(targets, OrchestrationTestData.ShowSpec) { IncludeOutputs = true }, TestContext.Current.CancellationToken)).Result.Summary;

		// Assert
		Assert.Null(omitted.Devices[0].Commands);
		Assert.Equal("hostname r1", kept.Devices[0].Commands!.Results[0].Output);
	}

	/// <summary>
	/// Verifies that each device's commands go to the credential domain named by its service key.
	/// </summary>
	[Fact]
	public async Task FleetRun_KeyedTargets_UseTheirCredentialDomain()
	{
		// Arrange
		HarnessOptions options = new();
		options.Domains.Add("lab");
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(options, TestContext.Current.CancellationToken);
		FleetRunInputV2 input = new([OrchestrationTestData.Target("r1"), OrchestrationTestData.Target("r2", "lab")], OrchestrationTestData.ShowSpec);

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_RUN_NAME, ORCH_FLEET_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, run.Result.Summary.Succeeded);
		Assert.Equal("default", harness.Fleet.Log.Single(static call => call.Host == "r1").Domain);
		Assert.Equal("lab", harness.Fleet.Log.Single(static call => call.Host == "r2").Domain);
	}

	#endregion

	#region FleetBackupOrchestration

	/// <summary>
	/// Verifies that two names in the previous hashes that differ only by case fail a fleet backup at its input validation, with a message that names no device, before
	/// any device is contacted (copying them into the case-insensitive map the run compares against would throw the BCL's duplicate-key error).
	/// </summary>
	[Fact]
	public async Task FleetBackup_PreviousHashesDifferingOnlyByCase_FailsAtInputValidation()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FleetBackupInputV2 input = new(OrchestrationTestData.Targets(2))
		{
			PreviousHashes = new Dictionary<string, string> { ["edge-Router"] = Sha("a"), ["EDGE-router"] = Sha("b") },
		};

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_BACKUP_NAME, ORCH_FLEET_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("differ only by case", run.State.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("edge", run.State.Output, StringComparison.OrdinalIgnoreCase);
		Assert.Empty(harness.Fleet.Log);
	}

	/// <summary>
	/// Verifies that a fleet backup reports each device's previous and new hash and changed flag, and records a failed device without configuration text.
	/// </summary>
	[Fact]
	public async Task FleetBackup_ReportsHashesAndChangedFlagPerDevice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").Running.Add("hostname r1");
		harness.Fleet.Device("r2").Running.Add("hostname r2");
		harness.Fleet.Device("r3").Running.Add("hostname r3");
		harness.Fleet.Device("r4").OnGetConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.AUTH_FAILED, "Authentication was rejected.");
		FleetBackupInputV2 input = new(OrchestrationTestData.Targets(4))
		{
			MaxParallel = 2,
			Retry = OrchestrationTestData.FastRetry,
			PreviousHashes = new Dictionary<string, string>
			{
				["R1"] = Sha("hostname r1"),
				["r2"] = Sha("something else"),
			},
		};

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_BACKUP_NAME, ORCH_FLEET_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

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
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnGetConfig = (_, _) => "stable";
		harness.Fleet.Device("r2").OnGetConfig = (index, _) => index == 0 ? "before" : "after";
		FleetScheduledBackupInputV2 input = new(OrchestrationTestData.Targets(2)) { Interval = TimeSpan.FromMilliseconds(100), MaxIterations = 2 };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_SCHEDULED_BACKUP_NAME, ORCH_FLEET_SCHEDULED_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		IReadOnlyList<OrchestrationState> executions = await harness.GetExecutionsAsync(run.Instance.InstanceId);
		Assert.Equal([OrchestrationStatus.ContinuedAsNew, OrchestrationStatus.Completed], executions.Select(static state => state.OrchestrationStatus));
		Assert.Equal(1, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(executions[0].OrchestrationInstance)));
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(executions[1].OrchestrationInstance)));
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
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2[] targets = OrchestrationTestData.Targets(3);
		FleetScheduledBackupInputV2 input = new(targets) { Interval = TimeSpan.FromHours(1), MaxIterations = 1, MaxParallel = 1, ContinueAsNewEvery = 2 };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_SCHEDULED_BACKUP_NAME, ORCH_FLEET_SCHEDULED_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(targets.Select(static target => target.Name), run.Result.Summary.Devices.Select(static entry => entry.Name));
		Assert.Equal(3, run.Result.Summary.Succeeded);
		Assert.All(targets, target => Assert.Equal(1, harness.Fleet.Device(target.Host).Calls("Get")));
		string fleetChildId = (await harness.GetHistoryAsync(run.Instance)).OfType<SubOrchestrationInstanceCreatedEvent>().Single().InstanceId;
		Assert.Equal(2, (await harness.GetExecutionsAsync(fleetChildId)).Count);
	}

	/// <summary>
	/// Verifies that two names in the previous hashes that differ only by case (the orchestrations compare names ignoring case, so they cannot be told apart) fail the
	/// scheduled backup at its input validation with a clear message, before a child run is started and before any device is contacted, instead of throwing from the
	/// copy of the hashes halfway through the run. The message does not name a device.
	/// </summary>
	[Fact]
	public async Task ScheduledBackup_PreviousHashesDifferingOnlyByCase_FailsAtInputValidation()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FleetScheduledBackupInputV2 input = new(OrchestrationTestData.Targets(2))
		{
			Interval = TimeSpan.FromHours(1),
			MaxIterations = 1,
			PreviousHashes = new Dictionary<string, string> { ["edge-Router"] = Sha("a"), ["EDGE-router"] = Sha("b") },
		};

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_SCHEDULED_BACKUP_NAME, ORCH_FLEET_SCHEDULED_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("differ only by case", run.State.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("edge", run.State.Output, StringComparison.OrdinalIgnoreCase);
		Assert.Empty(harness.Fleet.Log);
		Assert.Empty((await harness.GetHistoryAsync(run.Instance)).OfType<SubOrchestrationInstanceCreatedEvent>());
	}

	/// <summary>
	/// Verifies that a scheduled backup whose interval is longer than the bound on a wait (366 days) fails at its input validation, before the first backup: the time of the
	/// timer after the run (<c>CurrentUtcDateTime + Interval</c>) would overflow.
	/// </summary>
	[Fact]
	public async Task ScheduledBackup_IntervalBeyondTheBound_FailsBeforeAnyBackup()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FleetScheduledBackupInputV2 input = new(OrchestrationTestData.Targets(2)) { Interval = TimeSpan.MaxValue, MaxIterations = 2 };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_SCHEDULED_BACKUP_NAME, ORCH_FLEET_SCHEDULED_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("polling intervals must not exceed 366 days", run.State.Output, StringComparison.Ordinal);
		Assert.Empty(harness.Fleet.Log);
	}

	/// <summary>
	/// Verifies that a schedule limited to one iteration completes at once without waiting.
	/// </summary>
	[Fact]
	public async Task ScheduledBackup_SingleIteration_CompletesWithoutTimer()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FleetScheduledBackupInputV2 input = new(OrchestrationTestData.Targets(2)) { Interval = TimeSpan.FromHours(1), MaxIterations = 1 };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_SCHEDULED_BACKUP_NAME, ORCH_FLEET_SCHEDULED_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, run.Result.Summary.Succeeded);
		Assert.Single(await harness.GetExecutionsAsync(run.Instance.InstanceId));
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a backup run that faults does not stop the schedule: the iteration is recorded as aborted and the next one still runs after the timer.
	/// </summary>
	[Fact]
	public async Task ScheduledBackup_FaultingBackupRun_DoesNotStopTheSchedule()
	{
		// Arrange
		HarnessOptions options = new() { OrchestrationTypes = [typeof(FleetScheduledBackupOrchestration), typeof(FaultingFleetBackupOrchestration)] };
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(options, TestContext.Current.CancellationToken);
		FleetScheduledBackupInputV2 input = new(OrchestrationTestData.Targets(3)) { Interval = TimeSpan.FromMilliseconds(50), MaxIterations = 2 };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_SCHEDULED_BACKUP_NAME, ORCH_FLEET_SCHEDULED_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, (await harness.GetExecutionsAsync(run.Instance.InstanceId)).Count);
		Assert.True(run.Result.Summary.Aborted);
		Assert.Equal(3, run.Result.Summary.NotAttempted);
		Assert.Empty(run.Result.Summary.Devices);
	}

	#endregion

	/// <summary>
	/// A stand-in for the fleet backup orchestration that always faults, to prove that a schedule survives a faulting run.
	/// </summary>
	[Orchestration(Name = ORCH_FLEET_BACKUP_NAME, Version = ORCH_FLEET_BACKUP_VERSION)]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
	private sealed class FaultingFleetBackupOrchestration : OrchestrationBase<FleetBackupInputV2, FleetResultV2>
	{
		protected override Task<FleetResultV2> ExecuteAsync(EOrchestrationContext context, FleetBackupInputV2 input)
			=> throw new InvalidOperationException("The backup run failed.");
	}

	/// <summary>
	/// A stand-in for the per-device run orchestration whose instance for <c>r2</c> faults with a coded message, to prove that a fleet survives a faulting child.
	/// </summary>
	[Orchestration(Name = ORCH_DEVICE_RUN_NAME, Version = ORCH_DEVICE_RUN_VERSION)]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
	private sealed class FaultingDeviceRunOrchestration : OrchestrationBase<DeviceRunInputV2, DeviceRunResultV2>
	{
		protected override Task<DeviceRunResultV2> ExecuteAsync(EOrchestrationContext context, DeviceRunInputV2 input)
			=> input.Target.Name == "r2"
				? throw new InvalidOperationException("[NT:Timeout] The child orchestration failed.")
				: Task.FromResult(new DeviceRunResultV2(input.Target.Name, DeviceOutcome.Succeeded));
	}
}

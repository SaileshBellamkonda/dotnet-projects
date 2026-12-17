// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.History;

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

public sealed partial class PushOrchestrationTests
{
	#region FleetPushOrchestration

	/// <summary>
	/// Verifies the rollout order: the canary completes before any wave starts, waves run in order, and each regular wave after the canary waits on a durable timer.
	/// </summary>
	[Fact]
	public async Task FleetPush_CanaryThenWaves_RunsInOrderWithPauseTimers()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2[] targets = OrchestrationTestData.Targets(7);
		FleetPushInputV2 input = new(targets, OrchestrationTestData.NtpChange) { CanaryCount = 1, WaveSize = 3, PauseBetweenWaves = TimeSpan.FromMilliseconds(150), Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.False(run.Result.CanaryHalted);
		Assert.False(summary.Aborted);
		Assert.Equal(7, summary.Succeeded);
		Assert.Equal(2, summary.WavesCompleted);
		Assert.All(summary.Devices, static entry => Assert.Equal("Applied", entry.Outcome));
		Assert.All(summary.Devices, static entry => Assert.NotNull(entry.BeforeSha256));
		IReadOnlyList<FakeCall> log = harness.Fleet.Log;
		int Last(string host) => log.Where(call => call.Host == host).Max(static call => call.Sequence);
		int First(string host) => log.Where(call => call.Host == host).Min(static call => call.Sequence);
		Assert.True(Last("r1") < _wave1.Min(First), "The canary must finish before the first wave starts.");
		Assert.True(_wave1.Max(Last) < _wave2.Min(First), "Wave 1 must finish before wave 2 starts.");
		IReadOnlyList<HistoryEvent> history = await harness.GetHistoryAsync(run.Instance);
		Assert.Equal(2, OrchestrationTestData.TimerCount(history));
		Assert.Equal(7, OrchestrationTestData.ChildCount(history));
	}

	/// <summary>
	/// Verifies that a failing canary halts the rollout before any regular wave, and that the rest of the fleet is left untouched.
	/// </summary>
	[Fact]
	public async Task FleetPush_CanaryFails_HaltsBeforeAnyWave()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnSendConfig = (_, _) => new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: "bad", RolledBack: true) { RollbackAttempted = true, Rollback = NetTillerRollbackOutcome.RolledBack };
		FleetPushInputV2 input = new(OrchestrationTestData.Targets(4), OrchestrationTestData.NtpChange) { PauseBetweenWaves = TimeSpan.FromMilliseconds(50) };

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.True(run.Result.CanaryHalted);
		Assert.True(summary.Aborted);
		Assert.Contains("Canary device 'r1' failed", summary.AbortReason, StringComparison.Ordinal);
		Assert.Single(summary.Devices);
		Assert.Equal("RolledBack", summary.Devices[0].Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, summary.Devices[0].ErrorCode);
		Assert.Equal(3, summary.NotAttempted);
		Assert.DoesNotContain(harness.Fleet.Log, static call => call.Host != "r1");
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that failures within the budget do not stop the rollout, and that the rollout stops once the budget is exceeded.
	/// </summary>
	[Fact]
	public async Task FleetPush_FailureBudgetExceeded_StopsAfterTheWave()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		foreach (string name in _failingDevices)
		{
			harness.Fleet.Device(name).OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The device did not answer.");
		}

		FleetPushInputV2 input = new(OrchestrationTestData.Targets(8), OrchestrationTestData.NtpChange)
		{
			CanaryCount = 0,
			WaveSize = 2,
			PauseBetweenWaves = TimeSpan.Zero,
			MaxFailurePercent = 25,
		};

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.False(run.Result.CanaryHalted);
		Assert.True(summary.Aborted);
		Assert.Contains("3 of 8", summary.AbortReason, StringComparison.Ordinal);
		Assert.Equal(6, summary.Devices.Count);
		Assert.Equal(2, summary.NotAttempted);
		Assert.Equal(3, summary.Failed);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, Entry(summary, "r4").ErrorCode);
		Assert.DoesNotContain(harness.Fleet.Log, static call => call.Host is "r7" or "r8");
	}

	/// <summary>
	/// Verifies that devices that already have the change count as successes, not failures.
	/// </summary>
	[Fact]
	public async Task FleetPush_AlreadyAppliedDevices_AreNotFailures()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r2").Running.Add("ntp server 10.0.0.1");
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Guard = _ntpGuard };
		FleetPushInputV2 input = new(OrchestrationTestData.Targets(3), change) { CanaryCount = 0, WaveSize = 3, PauseBetweenWaves = TimeSpan.Zero };

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.Equal(3, summary.Succeeded);
		Assert.Equal(0, summary.Failed);
		Assert.Equal("AlreadyApplied", Entry(summary, "r2").Outcome);
		Assert.Equal("Applied", Entry(summary, "r1").Outcome);
	}

	/// <summary>
	/// Verifies that the rollout continues as new every N devices, keeps the canary-first order, and still pauses before regular waves in later executions.
	/// </summary>
	[Fact]
	public async Task FleetPush_ContinueAsNew_KeepsOrderAndPauses()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2[] targets = OrchestrationTestData.Targets(5);
		FleetPushInputV2 input = new(targets, OrchestrationTestData.NtpChange) { CanaryCount = 1, WaveSize = 2, PauseBetweenWaves = TimeSpan.FromMilliseconds(30), ContinueAsNewEvery = 2 };

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		IReadOnlyList<OrchestrationState> executions = await harness.GetExecutionsAsync(run.Instance.InstanceId);
		Assert.Equal(2, executions.Count);
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.Equal(targets.Select(static target => target.Name), summary.Devices.Select(static entry => entry.Name));
		Assert.Equal(5, summary.Succeeded);
		Assert.Equal(2, summary.WavesCompleted);
		Assert.Equal(1, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(executions[0].OrchestrationInstance)));
		Assert.Equal(1, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(executions[1].OrchestrationInstance)));
	}

	/// <summary>
	/// Verifies that a repeated device name is rejected before any device is touched.
	/// </summary>
	[Fact]
	public async Task FleetPush_DuplicateTargetNames_FailsBeforeScheduling()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FleetPushInputV2 input = new([OrchestrationTestData.Target("r1"), OrchestrationTestData.Target("r1")], OrchestrationTestData.NtpChange);

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("repeats the name", run.State.Output, StringComparison.Ordinal);
		Assert.Empty(harness.Fleet.Log);
	}

	/// <summary>
	/// Verifies that a child push orchestration that faults is recorded as a failed device with its code and does not fault the rollout.
	/// </summary>
	[Fact]
	public async Task FleetPush_FaultingChild_IsRecordedAsFailedDevice()
	{
		// Arrange
		HarnessOptions options = new() { OrchestrationTypes = [typeof(FleetPushOrchestration), typeof(FaultingConfigPushOrchestration)] };
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(options, TestContext.Current.CancellationToken);
		FleetPushInputV2 input = new(OrchestrationTestData.Targets(2), OrchestrationTestData.NtpChange) { CanaryCount = 0, WaveSize = 2, PauseBetweenWaves = TimeSpan.Zero, MaxFailurePercent = 100 };

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, run.State.OrchestrationStatus);
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.Equal(1, summary.Failed);
		Assert.Equal("Failed", Entry(summary, "r2").Outcome);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, Entry(summary, "r2").ErrorCode);
		Assert.Equal("Applied", Entry(summary, "r1").Outcome);
	}

	#endregion
}

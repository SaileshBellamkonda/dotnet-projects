// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

public sealed partial class PushOrchestrationTests
{
	#region FleetPushOrchestration: the uncertain state

	/// <summary>
	/// Verifies that a fleet push marks the entry of a device whose push failed and may have left part of the change on it as uncertain, and does not mark a device that failed cleanly or
	/// one that succeeded: a fleet reader can tell the devices that need a look from the ones that do not.
	/// </summary>
	[Fact]
	public async Task FleetPush_ChildFailedAndPartiallyApplied_MarksOnlyThatEntryUncertain()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r2").OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.CONFIG_REJECTED, "The device rejected the configuration line.", NetTillerRollbackOutcome.Unknown, partiallyApplied: true, rollbackAttempted: false);
		harness.Fleet.Device("r3").OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The device stopped answering.");
		FleetPushInputV2 input = new(OrchestrationTestData.Targets(3), OrchestrationTestData.NtpChange) { CanaryCount = 0, WaveSize = 3, PauseBetweenWaves = TimeSpan.Zero, Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.Equal("Failed", Entry(summary, "r2").Outcome);
		Assert.True(Entry(summary, "r2").Failed);
		Assert.True(Entry(summary, "r2").Uncertain);
		Assert.Equal("Failed", Entry(summary, "r3").Outcome);
		Assert.False(Entry(summary, "r3").Uncertain);
		Assert.Equal("Applied", Entry(summary, "r1").Outcome);
		Assert.False(Entry(summary, "r1").Uncertain);
	}

	/// <summary>
	/// Verifies that a fleet push marks the entry of a device whose commit was not confirmed and could not be read back as uncertain, because its push ended unknown.
	/// </summary>
	[Fact]
	public async Task FleetPush_ChildEndedUnknown_MarksTheEntryUncertain()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Platform = FakePlatform.CiscoXr;
		device.Running.Add("hostname r1");
		device.OnCommit = _ => FakeCommitResult.Unconfirmed;
		device.OnGetConfig = (index, _) => index == 0 ? "hostname r1" : throw NetTillerFailure.Create(DeviceErrorCodes.CONNECT_FAILED, "The connection failed.");
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { CommitAfter = true, SaveMode = ConfigPushSaveMode.None, CommitReconcileTimeout = TimeSpan.FromMilliseconds(300) };
		FleetPushInputV2 input = new(OrchestrationTestData.Targets(1), change) { CanaryCount = 0, WaveSize = 1, PauseBetweenWaves = TimeSpan.Zero, Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetDeviceEntryV2 entry = Entry(run.Result.Summary, "r1");
		Assert.Equal("Unknown", entry.Outcome);
		Assert.True(entry.Failed);
		Assert.True(entry.Uncertain);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, entry.ErrorCode);
	}

	/// <summary>
	/// Verifies that a push whose commit was proven not to be in effect, and one that was rolled back, are failures that are not uncertain: the device is known to be in its earlier state.
	/// </summary>
	[Fact]
	public async Task FleetPush_ChildRolledBack_IsNotUncertain()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnSendConfig = (_, _) => new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: "bad", RolledBack: true) { RollbackAttempted = true, Rollback = NetTillerRollbackOutcome.RolledBack };
		FleetPushInputV2 input = new(OrchestrationTestData.Targets(1), OrchestrationTestData.NtpChange) { CanaryCount = 0, WaveSize = 1, PauseBetweenWaves = TimeSpan.Zero, Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetDeviceEntryV2 entry = Entry(run.Result.Summary, "r1");
		Assert.Equal("RolledBack", entry.Outcome);
		Assert.True(entry.Failed);
		Assert.False(entry.Uncertain);
	}

	#endregion
}

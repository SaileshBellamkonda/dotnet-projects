// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.History;

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

public sealed partial class FleetOrchestrationTests
{
	#region Backup text

	/// <summary>
	/// Verifies that a fleet backup that asks for the text returns the redacted configuration of every device that succeeded, next to its hash, and none for a device that failed.
	/// </summary>
	[Fact]
	public async Task FleetBackup_IncludeText_ReturnsTheTextOfEachDevice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").Running.Add("hostname r1");
		harness.Fleet.Device("r2").Running.Add("hostname r2");
		harness.Fleet.Device("r3").OnGetConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.AUTH_FAILED, "Authentication was rejected.");
		FleetBackupInputV2 input = new(OrchestrationTestData.Targets(3)) { IncludeText = true, Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_BACKUP_NAME, ORCH_FLEET_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.Equal("hostname r1", Entry(summary, "r1").Text);
		Assert.Equal("hostname r2", Entry(summary, "r2").Text);
		Assert.Equal(Sha("hostname r1"), Entry(summary, "r1").AfterSha256);
		Assert.Null(Entry(summary, "r3").Text);
		Assert.True(Entry(summary, "r3").Failed);
	}

	/// <summary>
	/// Verifies that a fleet backup returns no text unless it is asked to, so the entries stay as small as they were.
	/// </summary>
	[Fact]
	public async Task FleetBackup_WithoutIncludeText_ReturnsNoText()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").Running.Add("hostname r1");
		FleetBackupInputV2 input = new(OrchestrationTestData.Targets(1));

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_BACKUP_NAME, ORCH_FLEET_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.False(input.IncludeText);
		Assert.Null(Entry(run.Result.Summary, "r1").Text);
		Assert.False(Entry(run.Result.Summary, "r1").Uncertain);
	}

	/// <summary>
	/// Verifies that the text survives a continue-as-new of the fleet backup: the entries of the first part are carried as progress with their text.
	/// </summary>
	[Fact]
	public async Task FleetBackup_IncludeTextAcrossContinueAsNew_KeepsTheTextOfEveryDevice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2[] targets = OrchestrationTestData.Targets(4);
		foreach (DeviceTargetV2 target in targets)
		{
			harness.Fleet.Device(target.Name).Running.Add("hostname " + target.Name);
		}

		FleetBackupInputV2 input = new(targets) { IncludeText = true, MaxParallel = 1, ContinueAsNewEvery = 2 };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_BACKUP_NAME, ORCH_FLEET_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(targets.Select(static target => "hostname " + target.Name), run.Result.Summary.Devices.Select(static entry => entry.Text));
	}

	/// <summary>
	/// Verifies that the scheduled backup passes the request for text to the fleet backup it runs, so its result carries the text of the iteration.
	/// </summary>
	[Fact]
	public async Task ScheduledBackup_IncludeText_ReturnsTheTextOfEachDevice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").Running.Add("hostname r1");
		harness.Fleet.Device("r2").Running.Add("hostname r2");
		FleetScheduledBackupInputV2 input = new(OrchestrationTestData.Targets(2)) { IncludeText = true, Interval = TimeSpan.FromHours(1), MaxIterations = 1 };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_SCHEDULED_BACKUP_NAME, ORCH_FLEET_SCHEDULED_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("hostname r1", Entry(run.Result.Summary, "r1").Text);
		Assert.Equal("hostname r2", Entry(run.Result.Summary, "r2").Text);
	}

	/// <summary>
	/// Verifies that a fleet backup that asks for the text of more devices than the text limit fails before any device is contacted, with a message that names the limit.
	/// </summary>
	[Fact]
	public async Task FleetBackup_IncludeTextAboveTheLimit_FailsBeforeAnyDevice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FleetBackupInputV2 input = new(OrchestrationTestData.Targets(MAX_FLEET_TEXT_TARGETS + 1)) { IncludeText = true };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_BACKUP_NAME, ORCH_FLEET_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("accepts at most 25 targets", run.State.Output, StringComparison.Ordinal);
		Assert.Empty(harness.Fleet.Log);
	}

	/// <summary>
	/// Verifies that a scheduled backup that asks for the text of more devices than the text limit fails before anything is scheduled.
	/// </summary>
	[Fact]
	public async Task ScheduledBackup_IncludeTextAboveTheLimit_FailsBeforeAnyDevice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FleetScheduledBackupInputV2 input = new(OrchestrationTestData.Targets(MAX_FLEET_TEXT_TARGETS + 1)) { IncludeText = true, Interval = TimeSpan.FromHours(1), MaxIterations = 1 };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_SCHEDULED_BACKUP_NAME, ORCH_FLEET_SCHEDULED_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("accepts at most 25 targets", run.State.Output, StringComparison.Ordinal);
		Assert.Empty(harness.Fleet.Log);
	}

	#endregion
}

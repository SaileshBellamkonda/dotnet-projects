// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

public sealed partial class PushOutputLimitAndRollbackTests
{
	#region Guard on cut output

	/// <summary>
	/// Verifies that a guard whose command output was cut never fails its precondition in the orchestration: the pattern may lie beyond the cut, and the
	/// applying activity repeats the guard over the full output, so the push goes on and the activity decides (here it finds the pattern and applies).
	/// </summary>
	[Fact]
	public async Task Push_GuardOutputCutAndTheRequirementNotInWhatIsLeft_LeavesTheDecisionToTheApplyingActivity()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Running.Add("hostname r1");
		device.OutputCut = static command => command == "show version";
		int guardReads = 0;

		// The first read is the orchestration's (cut); the second is the activity's own check over the full output.
		device.OnCommand = (_, command) => command == "show version" ? (++guardReads == 1 ? "version 1" : "version 1\nmarker present") : device.ConfigText(DeviceConfigSource.Running);
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with
		{
			Guard = new DeviceConfigGuardV2("show version", RequireMatches: "marker present"),
			BackupBeforeChange = false,
			Verify = null,
			SaveMode = ConfigPushSaveMode.None,
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.Equal(2, guardReads);
		Assert.Equal(1, device.Calls("Send"));
	}

	/// <summary>
	/// Verifies that the same cut guard still ends the push when the applying activity, over the full output, does not find the requirement:
	/// nothing is applied, and the failure is the activity's VerifyFailed.
	/// </summary>
	[Fact]
	public async Task Push_GuardOutputCutAndTheActivityAlsoFailsTheRequirement_FailsWithoutChangingTheDevice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Running.Add("hostname r1");
		device.OutputCut = static command => command == "show version";
		device.OnCommand = (_, command) => command == "show version" ? "version 1" : device.ConfigText(DeviceConfigSource.Running);
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with
		{
			Guard = new DeviceConfigGuardV2("show version", RequireMatches: "marker present"),
			BackupBeforeChange = false,
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.VERIFY_FAILED, run.Result.ErrorCode);
		Assert.Equal(["hostname r1"], device.Running);
	}

	/// <summary>
	/// Verifies that a skip pattern that matches what is left of a cut guard output does not end the push in the orchestration (the verdict is final, and the
	/// match can be an artifact of the cut): the push goes on to the applying activity, which repeats the guard over the full output and, finding the pattern
	/// there, skips the change itself.
	/// </summary>
	[Fact]
	public async Task Push_GuardOutputCutButTheSkipPatternMatches_LeavesTheSkipToTheApplyingActivity()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Running.Add("ntp server 10.0.0.1");
		device.OutputCut = static command => command == "show running-config";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Guard = new DeviceConfigGuardV2("show running-config", SkipIfMatches: "ntp server 10\\.0\\.0\\.1") };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.AlreadyApplied, run.Result.Outcome);
		Assert.Equal(1, device.Calls("Send"));
		Assert.Equal(["ntp server 10.0.0.1"], device.Running);
	}

	/// <summary>
	/// Verifies what a skip that the applying activity reports after a cut guard output does and does not do: the push ends as already applied, and nothing is verified,
	/// saved, or rolled back. When the change was on the device before the push, the hash read before it equals the one read after it, which is how the result tells this
	/// from the redelivery case below.
	/// </summary>
	[Fact]
	public async Task Push_SkipAfterACutGuardWhenTheChangeWasThereBeforeThePush_EndsAlreadyAppliedWithEqualHashes()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Running.Add("ntp server 10.0.0.1");
		device.OutputCut = static command => command == "show running-config";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Guard = new DeviceConfigGuardV2("show running-config", SkipIfMatches: "ntp server 10\\.0\\.0\\.1") };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.AlreadyApplied, result.Outcome);
		Assert.False(result.ChangeApplied);
		Assert.False(result.Saved);
		Assert.False(result.Committed);
		Assert.Equal(0, result.VerifyAttempts);
		Assert.Equal(0, device.Calls("Save"));
		Assert.NotNull(result.BeforeSha256);
		Assert.Equal(result.BeforeSha256, result.AfterSha256);
	}

	/// <summary>
	/// Verifies the trade-off of that ending: when the applying activity is a redelivery of one that already applied the change (the worker crashed before it returned)
	/// and the guard check was cut, the push cannot tell that from a change that was there before, so it ends as already applied without verifying or saving the change,
	/// which leaves the device changed and unsaved. The two hashes differ, which is the evidence that the device changed during the push.
	/// </summary>
	[Fact]
	public async Task Push_SkipAfterACutGuardWhenAnEarlierDeliveryAppliedTheChange_EndsAlreadyAppliedUnsavedWithDifferentHashes()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Running.Add("hostname r1");
		device.OutputCut = static command => command == "show running-config";

		// The earlier delivery of the activity applied the lines and was lost before it returned; this delivery finds them with its own guard and skips.
		device.OnSendConfig = (_, lines) =>
		{
			Assert.Null(device.Apply(lines));
			return new DeviceConfigResultV2(Applied: false, Skipped: true);
		};
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Guard = new DeviceConfigGuardV2("show running-config", SkipIfMatches: "ntp server 10\\.0\\.0\\.1") };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.AlreadyApplied, result.Outcome);
		Assert.False(result.ChangeApplied);
		Assert.False(result.Saved);
		Assert.Equal(0, result.VerifyAttempts);
		Assert.Equal(0, device.Calls("Save"));
		Assert.Contains("ntp server 10.0.0.1", device.Running);
		Assert.Empty(device.Startup);
		Assert.NotNull(result.BeforeSha256);
		Assert.NotNull(result.AfterSha256);
		Assert.NotEqual(result.BeforeSha256, result.AfterSha256);
	}

	/// <summary>
	/// Verifies that the same skip after a guard check that read its whole output continues like a success (it is a redelivery, or a change that landed after the
	/// check): the change is verified and saved, so a redelivered activity leaves a verified, saved device.
	/// </summary>
	[Fact]
	public async Task Push_SkipAfterAGuardThatDecidedWhenAnEarlierDeliveryAppliedTheChange_ContinuesToVerifyAndSave()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Running.Add("hostname r1");
		device.OnSendConfig = (_, lines) =>
		{
			Assert.Null(device.Apply(lines));
			return new DeviceConfigResultV2(Applied: false, Skipped: true);
		};
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Guard = new DeviceConfigGuardV2("show running-config", SkipIfMatches: "ntp server 10\\.0\\.0\\.1") };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Applied, result.Outcome);
		Assert.True(result.ChangeApplied);
		Assert.True(result.Saved);
		Assert.Equal(1, result.VerifyAttempts);
		Assert.Equal(1, device.Calls("Save"));
		Assert.Contains("ntp server 10.0.0.1", device.Startup);
	}

	/// <summary>
	/// Verifies the scenario of the finding through the whole orchestration: the device prints <c>ntp server 10.0.0.12</c>, the worker cuts the guard's output to
	/// <c>ntp server 10.0.0.1</c>, and the skip pattern ends in <c>$</c>. The pattern matches only because of the cut, so the change must still be applied
	/// (the applying activity reads the whole output, where the pattern does not match).
	/// </summary>
	[Fact]
	public async Task Push_GuardOutputCutWhereAnAnchoredSkipPatternMatchesOnlyBecauseOfTheCut_StillAppliesTheChange()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Running.Add("ntp server 10.0.0.12");
		device.OutputCut = static command => command == "show running-config";
		int guardReads = 0;

		// The first read is the orchestration's (cut inside the address); the second is the activity's own check over the full output.
		device.OnCommand = (_, _) => ++guardReads == 1 ? "ntp server 10.0.0.1" : "ntp server 10.0.0.12";
		ConfigChangeV2 change = new(["ntp server 10.0.0.9"])
		{
			Guard = new DeviceConfigGuardV2("show running-config", SkipIfMatches: "ntp server 10\\.0\\.0\\.1$"),
			BackupBeforeChange = false,
			SaveMode = ConfigPushSaveMode.None,
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.Equal(2, guardReads);
		Assert.Contains("ntp server 10.0.0.9", device.Running);
	}

	#endregion

	#region Read-back of an unconfirmed commit on cut output

	/// <summary>
	/// Verifies that the read-back of an unconfirmed commit does not take a verification that could not be judged (its output was cut, and it has a
	/// forbidden pattern) as proof that the commit landed: the push ends as unknown, never as applied, although the commit did land.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownAndTheReadBackOutputIsCut_EndsUnknownNotApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Platform = FakePlatform.CiscoXr;
		device.Running.Add("hostname r1");
		device.OutputCut = static command => command == "show running-config";
		device.OnCommand = (_, _) => "ntp server 10.0.0.1";
		device.OnCommit = _ =>
		{
			device.CommitCandidate();
			return FakeCommitResult.Unconfirmed;
		};
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with
		{
			CommitAfter = true,
			SaveMode = ConfigPushSaveMode.None,
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			CommitReconcileTimeout = _window,
			Verify = Verify(["ntp server 10\\.0\\.0\\.1"], ["shutdown"]),
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Unknown, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, run.Result.ErrorCode);
		Assert.True(run.Result.CommitReconciled);
		Assert.False(run.Result.Committed);
	}

	/// <summary>
	/// Verifies that a read-back whose expected pattern matches only because the output was cut (it ends in <c>$</c>) does not prove that the commit landed:
	/// the push ends as unknown, never as applied.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownAndTheReadBackMatchesAnAnchoredPatternOnlyBecauseOfTheCut_EndsUnknown()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Platform = FakePlatform.CiscoXr;
		device.Running.Add("hostname r1");
		device.OutputCut = static command => command == "show running-config";
		device.OnCommand = (_, _) => "ntp server 10.0.0.1";
		device.OnCommit = _ => FakeCommitResult.Unconfirmed;
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with
		{
			CommitAfter = true,
			SaveMode = ConfigPushSaveMode.None,
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			CommitReconcileTimeout = _window,
			Verify = Verify(["ntp server 10\\.0\\.0\\.1$"]),
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Unknown, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, run.Result.ErrorCode);
		Assert.False(run.Result.Committed);
	}

	/// <summary>
	/// Verifies the control: the same read-back on output that is not cut proves the commit and ends the push as applied.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownAndTheReadBackOutputIsComplete_EndsApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Platform = FakePlatform.CiscoXr;
		device.Running.Add("hostname r1");
		device.OnCommit = _ =>
		{
			device.CommitCandidate();
			return FakeCommitResult.Unconfirmed;
		};
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with
		{
			CommitAfter = true,
			SaveMode = ConfigPushSaveMode.None,
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			CommitReconcileTimeout = _window,
			Verify = Verify(["ntp server 10\\.0\\.0\\.1"], ["shutdown"]),
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.True(run.Result.Committed);
	}

	#endregion
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs the safe configuration push on the real in-process engine for two safety rules of its verdicts: a check that read output the worker
/// cut is never judged as if it had read everything (guard, verification, and the read-back of an unconfirmed commit), and what the applying
/// activity did in its own session (its rollback, the number of lines it sent) reaches the result structurally.
/// </summary>
/// <remarks>
/// Every run's history is replayed offline by the harness, so each branch is also proven deterministic.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PushOutputLimitAndRollbackTests
{
	private static readonly TimeSpan _window = TimeSpan.FromMilliseconds(300);

	private static Task<HarnessRun<ConfigPushResultV2>> PushAsync(NetTillerOrchestrationHarness harness, string device, ConfigChangeV2 change)
		=> harness.RunAsync<ConfigPushResultV2>(ORCH_CONFIG_PUSH_NAME, ORCH_CONFIG_PUSH_VERSION, new ConfigPushInputV2(OrchestrationTestData.Target(device), change) { Retry = OrchestrationTestData.FastRetry }, TestContext.Current.CancellationToken);

	private static ConfigVerifyV2 Verify(IReadOnlyList<string> expect, IReadOnlyList<string>? forbid = null, TimeSpan? timeout = null)
		=> OrchestrationTestData.NtpVerify with { ExpectPatterns = expect, ForbidPatterns = forbid, Timeout = timeout ?? _window };

	#region Verification on cut output

	/// <summary>
	/// Verifies that a verification whose output was cut and does not show the expected pattern is not judged a mismatch that is worth re-checking: it is a
	/// non-retriable Unsupported fault, so there is no waiting, the change is rolled back, and the reason says the output was cut. (An output cut before the
	/// pattern would otherwise roll back a correct change.)
	/// </summary>
	[Fact]
	public async Task Push_VerifyOutputCutAndTheExpectedPatternMissing_FailsClosedWithoutRepeatingAndRollsBack()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Running.Add("hostname r1");
		device.OutputCut = static command => command == "show running-config";
		device.OnCommand = (_, _) => "hostname r1";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Verify = Verify(["ntp server 10\\.0\\.0\\.1"], timeout: TimeSpan.FromSeconds(30)) };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.RolledBack, result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, result.ErrorCode);
		Assert.Contains("cut", result.Error, StringComparison.Ordinal);
		Assert.Equal(1, result.VerifyAttempts);
		Assert.True(result.RollbackAttempted);
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that an output that was cut never passes a verification that has forbidden patterns: none matched what is left, but one may lie beyond the
	/// cut, so the push fails closed (and, with no rollback commands, keeps the change flagged as applied) instead of ending as applied and saved.
	/// </summary>
	[Fact]
	public async Task Push_VerifyOutputCutWithForbidPatterns_NeverPasses()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OutputCut = static command => command == "show running-config";
		device.OnCommand = (_, _) => "ntp server 10.0.0.1";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with
		{
			RollbackCommands = null,
			Verify = Verify(["ntp server 10\\.0\\.0\\.1"], ["shutdown"]),
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Result.ErrorCode);
		Assert.True(run.Result.ChangeApplied);
		Assert.False(run.Result.Saved);
		Assert.Equal(0, device.Calls("Save"));
	}

	/// <summary>
	/// Verifies that a forbidden pattern that matches what is left of a cut output is not a definite mismatch either (a pattern that ends in a boundary matches
	/// where the text was cut, and a mismatch would roll a good change back): the check cannot be judged, and it is the same fault, with no re-check.
	/// </summary>
	[Fact]
	public async Task Push_VerifyOutputCutButAForbiddenPatternMatches_IsNotJudgedEither()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OutputCut = static command => command == "show running-config";
		device.OnCommand = (_, _) => "ntp server 10.0.0.1\nshutdown";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with
		{
			RollbackCommands = null,
			Verify = Verify(["ntp server 10\\.0\\.0\\.1"], ["shutdown"], TimeSpan.FromSeconds(30)),
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Result.ErrorCode);
		Assert.Equal(1, run.Result.VerifyAttempts);
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a cut output does not pass a verification even when every expected pattern matched what is left and nothing is forbidden: the match can
	/// be an artifact of the cut, so the change is rolled back as unverified, never called applied.
	/// </summary>
	[Fact]
	public async Task Push_VerifyOutputCutButEveryExpectedPatternMatchesAndNothingIsForbidden_IsNotJudgedEither()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OutputCut = static command => command == "show running-config";
		device.OnCommand = (_, _) => "ntp server 10.0.0.1";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Verify = Verify(["ntp server 10\\.0\\.0\\.1"]), SaveMode = ConfigPushSaveMode.None };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.RolledBack, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Result.ErrorCode);
		Assert.False(run.Result.ChangeApplied);
	}

	/// <summary>
	/// Verifies the scenario of the finding through the whole orchestration: the device prints <c>ntp server 10.0.0.12</c>, the worker cuts it to <c>ntp server
	/// 10.0.0.1</c>, and the verification expects <c>ntp server 10.0.0.1$</c>. The pattern matches only because of the cut, so the push must not end as applied
	/// and saved.
	/// </summary>
	[Fact]
	public async Task Push_VerifyOutputCutWhereAnAnchoredExpectedPatternMatchesOnlyBecauseOfTheCut_DoesNotPassAndIsNotSaved()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OutputCut = static command => command == "show running-config";
		device.OnCommand = (_, _) => "ntp server 10.0.0.1";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with
		{
			RollbackCommands = null,
			Verify = Verify(["ntp server 10\\.0\\.0\\.1$"]),
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Result.ErrorCode);
		Assert.False(run.Result.Saved);
		Assert.Equal(0, device.Calls("Save"));
	}

	/// <summary>
	/// Verifies the mirror image: a forbidden pattern that ends in a word boundary matches the cut text only because of the cut, and must not be the definite
	/// mismatch that waits for the verification timeout and then rolls the change back as a verification failure.
	/// </summary>
	[Fact]
	public async Task Push_VerifyOutputCutWhereAForbiddenAnchoredPatternMatchesOnlyBecauseOfTheCut_IsNotAMismatch()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OutputCut = static command => command == "show running-config";
		device.OnCommand = (_, _) => "hostname r1\nntp server 10.0.0.1";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with
		{
			RollbackCommands = null,
			Verify = Verify(["hostname r1"], ["ntp server 10\\.0\\.0\\.1\\b"], TimeSpan.FromSeconds(30)),
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Result.ErrorCode);
		Assert.Equal(1, run.Result.VerifyAttempts);
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	#endregion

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

	#region Rollback reported by the activity

	/// <summary>
	/// Verifies that an activity that raised after it rolled back in its own session (a lost prompt, a read timeout) ends the push as rolled back: the device is restored, as it is
	/// after a rejected line that the session rolled back, and the outcome carries the failure's own code. The orchestration reads the rollback from the failure's structured token (the
	/// engine delivers only the reason) and sends nothing more.
	/// </summary>
	[Fact]
	public async Task Push_ApplyFailsAfterTheActivityRolledBack_EndsRolledBackWithTheCodeOfTheFailure()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The device stopped answering.", NetTillerRollbackOutcome.RolledBack);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", OrchestrationTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.RolledBack, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, run.Result.ErrorCode);
		Assert.True(run.Result.RollbackAttempted);
		Assert.False(run.Result.ChangeApplied);
		Assert.False(run.Result.PartiallyApplied);
		Assert.Equal(1, device.Calls("Send"));
		Assert.DoesNotContain("pre-change state", run.Result.Error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an activity whose own rollback was sent and did not succeed (the token reads as a failed rollback) is reported with <c>RollbackAttempted</c> and as a failed push that
	/// may have left part of the change on the device, even when the reason carries no partial token: an unknown rollback is an unknown device, never a clean one.
	/// </summary>
	[Fact]
	public async Task Push_ApplyFailsAfterARollbackThatFailed_ReportsTheAttemptAndAnUnknownDevice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The device stopped answering.", NetTillerRollbackOutcome.Unknown, partiallyApplied: false, rollbackAttempted: true);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", OrchestrationTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, run.Result.ErrorCode);
		Assert.True(run.Result.RollbackAttempted);
		Assert.True(run.Result.PartiallyApplied);
		Assert.False(run.Result.ChangeApplied);
		Assert.Equal(1, device.Calls("Send"));
	}

	/// <summary>
	/// Verifies that an activity that raised without a rollback (nothing was sent, or none was configured) is reported without one.
	/// </summary>
	[Fact]
	public async Task Push_ApplyFailsWithoutARollback_DoesNotReportRollbackAttempted()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The device stopped answering.");

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", OrchestrationTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.False(run.Result.RollbackAttempted);
	}

	/// <summary>
	/// Verifies that an activity that raised after it had accepted lines and could not roll them back says so in its reason, and the orchestration flags the
	/// result as partially applied while <c>ChangeApplied</c> stays false: the device is not in its pre-change state, and the complete change is not in effect.
	/// </summary>
	/// <param name="attempted">Whether the activity sent rollback lines that did not succeed.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Push_ApplyFailsAndTheReasonSaysTheDeviceMayHoldPartOfTheChange_IsPartiallyApplied(bool attempted)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.CONFIG_REJECTED, "The device rejected the configuration line.", NetTillerRollbackOutcome.Unknown, partiallyApplied: true, rollbackAttempted: attempted);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", OrchestrationTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, run.Result.ErrorCode);
		Assert.True(run.Result.PartiallyApplied);
		Assert.False(run.Result.ChangeApplied);
		Assert.Equal(attempted, run.Result.RollbackAttempted);
	}

	/// <summary>
	/// Verifies what a push that commits ends as when the applying activity was cut off by its deadline while a line was still to be written: the activity raises
	/// a plain timeout with the partial token (nothing was committed, because the commit follows the last line), so the push ends as failed and flagged, with the
	/// reason as the code, and does not go to the read-back of an unconfirmed commit (no timer, no reconcile), which would find the device unchanged and end as
	/// not applied without saying that lines may be pending in the candidate.
	/// </summary>
	[Fact]
	public async Task Push_CommitPushWhoseApplyTimedOutBeforeTheLastLine_EndsFailedAndFlaggedWithoutAReadBack()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Platform = FakePlatform.Junos;
		device.Running.Add("hostname r1");
		device.OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The activity exceeded its timeout.", NetTillerRollbackOutcome.Unknown, partiallyApplied: true);
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with
		{
			CommitAfter = true,
			SaveMode = ConfigPushSaveMode.None,
			CommitReconcileTimeout = _window,
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, result.ErrorCode);
		Assert.True(result.PartiallyApplied);
		Assert.False(result.ChangeApplied);
		Assert.False(result.Committed);
		Assert.False(result.CommitReconciled);
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a raised failure that reports nothing to undo (no token: nothing was accepted, the failure came before the first line) is not flagged, and that its text carries no advice
	/// about the state of the device.
	/// </summary>
	[Fact]
	public async Task Push_ApplyFailsWithNothingToUndo_IsNotPartiallyApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The device stopped answering.", NetTillerRollbackOutcome.NotNeeded);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", OrchestrationTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.False(run.Result.PartiallyApplied);
		Assert.DoesNotContain("pre-change state", run.Result.Error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a failure of the apply step that carries no code of the activity (the worker was lost, the activity crashed) is an unknown device, not an untouched one: the code is
	/// unknown, the push is flagged as partially applied, and the operator is told to read the device. Nothing here says that the device was not changed, so nothing may claim it.
	/// </summary>
	[Fact]
	public async Task Push_ApplyFailsWithoutACodeOfTheActivity_IsAnUnknownDevice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSendConfig = (_, _) => throw new InvalidOperationException("The worker went away.");

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", OrchestrationTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNKNOWN, run.Result.ErrorCode);
		Assert.True(run.Result.PartiallyApplied);
		Assert.False(run.Result.ChangeApplied);
		Assert.StartsWith("The device may not be in its pre-change state.", run.Result.Error, StringComparison.Ordinal);
	}

	#endregion

	#region Partially applied

	/// <summary>
	/// Verifies that a rejected line after earlier lines, with no rollback, is flagged as partially applied while <c>ChangeApplied</c> stays false: the
	/// device is not in its pre-change state, and the complete change is not in effect.
	/// </summary>
	[Fact]
	public async Task Push_LineRejectedAfterEarlierLinesWithoutARollback_IsPartiallyApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		ConfigChangeV2 change = new(["ntp server 10.0.0.1", FakeDevice.REJECT_MARKER + " bad line"]) { SaveMode = ConfigPushSaveMode.None, BackupBeforeChange = false };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, run.Result.ErrorCode);
		Assert.False(run.Result.ChangeApplied);
		Assert.True(run.Result.PartiallyApplied);
		Assert.Contains("ntp server 10.0.0.1", device.Running);
	}

	/// <summary>
	/// Verifies that a rejection of the very first line, after which the device holds none of the change, is not flagged.
	/// </summary>
	[Fact]
	public async Task Push_FirstLineRejected_IsNotPartiallyApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		ConfigChangeV2 change = new([FakeDevice.REJECT_MARKER + " bad line", "ntp server 10.0.0.1"]) { SaveMode = ConfigPushSaveMode.None, BackupBeforeChange = false };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.False(run.Result.ChangeApplied);
		Assert.False(run.Result.PartiallyApplied);
	}

	/// <summary>
	/// Verifies that a rejected line that the session rolled back is not flagged: the rollback restored the device.
	/// </summary>
	[Fact]
	public async Task Push_LineRejectedAndRolledBack_IsNotPartiallyApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Commands = ["ntp server 10.0.0.1", FakeDevice.REJECT_MARKER + " bad line"], BackupBeforeChange = false };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.RolledBack, run.Result.Outcome);
		Assert.False(run.Result.PartiallyApplied);
		Assert.True(run.Result.RollbackAttempted);
	}

	/// <summary>
	/// Verifies that a worker that predates the line count (it reports zero) is read as "earlier lines may be there", the safe reading of an unknown.
	/// </summary>
	[Fact]
	public async Task Push_LineRejectedByAWorkerThatDoesNotReportTheLineCount_IsFlaggedAsPartiallyApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSendConfig = (_, _) => new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: "bad line");
		ConfigChangeV2 change = new(["ntp server 10.0.0.1"]) { SaveMode = ConfigPushSaveMode.None, BackupBeforeChange = false };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.True(run.Result.PartiallyApplied);
		Assert.False(run.Result.ChangeApplied);
	}

	#endregion
}

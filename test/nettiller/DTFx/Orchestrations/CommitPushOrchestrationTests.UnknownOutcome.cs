// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.History;

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

public sealed partial class CommitPushOrchestrationTests
{
	#region Commit whose outcome is unknown: applying

	/// <summary>
	/// Verifies that a commit that landed but was not confirmed is found by the read-back (the configuration changed and the verification passes), and the push continues as if it had been confirmed: no retry of the apply, no rollback.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownButLanded_EndsAppliedAfterTheReadBack()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommit = _ => Landed(device);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", CommitChange());

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Applied, result.Outcome);
		Assert.True(result.CommitReconciled);
		Assert.True(result.Committed);
		Assert.True(result.ChangeApplied);
		Assert.Null(result.ErrorCode);
		Assert.Equal(1, result.VerifyAttempts);
		Assert.Equal(1, device.Calls("Send"));
		Assert.Equal(["Get", "Send", "Get", "Batch"], harness.Fleet.Operations("r1"));
		Assert.Equal([DeviceCommandIntent.ReadOnly], device.CommandIntents);
		Assert.NotEqual(result.BeforeSha256, result.AfterSha256);
		Assert.NotNull(result.AfterSha256);
		Assert.Equal(1, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a commit that completed and was followed by a failing step in the same call (the activity reports it as an unknown outcome
	/// whose reason says the commit completed) is reconciled by the read-back like any other unknown outcome: the change is found on the device,
	/// the push ends as applied, and the apply is neither retried nor rolled back, although the activity itself failed.
	/// </summary>
	[Fact]
	public async Task Push_CommitConfirmedButALaterStepFailed_EndsAppliedAfterTheReadBack()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommit = _ => FakeCommitResult.ConfirmedThenLaterStepFailed;

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", CommitChange());

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Applied, result.Outcome);
		Assert.True(result.CommitReconciled);
		Assert.True(result.Committed);
		Assert.True(result.ChangeApplied);
		Assert.False(result.RollbackAttempted);
		Assert.Null(result.ErrorCode);
		Assert.Equal(1, device.Calls("Send"));
		Assert.Equal(["Get", "Send", "Get", "Batch"], harness.Fleet.Operations("r1"));
		Assert.Equal(["hostname r1", "ntp server 10.0.0.1"], device.Running);
		IEnumerable<HistoryEvent> history = await harness.GetHistoryAsync(run.Instance);
		TaskFailedEvent failed = Assert.Single(history.OfType<TaskFailedEvent>(), failure => failure.Reason!.Contains("[NT:CommitOutcomeUnknown]", StringComparison.Ordinal));
		Assert.Contains("The commit completed but a later step failed", failed.Reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a commit that landed but was not confirmed continues to the save like any verified change.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownButLandedOnVyOs_SavesAfterTheReadBack()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.VyOs, "hostname r1");
		device.OnCommit = _ => Landed(device);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", CommitChange() with { SaveMode = ConfigPushSaveMode.Save });

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.True(run.Result.Saved);
		Assert.Equal(["Get", "Send", "Get", "Batch", "Save"], harness.Fleet.Operations("r1"));
		Assert.Equal(["hostname r1", "ntp server 10.0.0.1"], device.Startup);
	}

	/// <summary>
	/// Verifies that a commit that did not land is reported as not applied only when the read-back window ends with the configuration still equal to the one before the change, after several reads on durable timers, with no rollback, no retry of the apply, and no save.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownAndNeverLanded_EndsNotAppliedWhenTheWindowEnds()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		// A platform that can save: the push asks to save, and one that cannot is refused before the commit.
		FakeDevice device = Device(harness, "r1", FakePlatform.VyOs, "hostname r1");
		device.OnCommit = _ => FakeCommitResult.Unconfirmed;

		// A window of a second, so that a slow machine still gets to read the device more than once before the push decides.
		ConfigChangeV2 change = CommitChange() with { SaveMode = ConfigPushSaveMode.Save, CommitReconcileTimeout = TimeSpan.FromSeconds(1) };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.NotApplied, result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, result.ErrorCode);
		Assert.False(result.ChangeApplied);
		Assert.False(result.Committed);
		Assert.True(result.CommitReconciled);
		Assert.False(result.RollbackAttempted);
		Assert.False(result.Saved);
		Assert.Equal(1, device.Calls("Send"));
		Assert.Equal(0, device.Calls("Save"));
		Assert.Equal(0, device.Calls("Batch"));
		Assert.True(device.Calls("Get") >= 3, "The window must be read more than once before the push decides.");
		Assert.Equal(result.BeforeSha256, result.AfterSha256);
		Assert.Contains("not applied", result.Error, StringComparison.Ordinal);
		Assert.True(OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)) >= 2);
		Assert.Equal(["hostname r1"], device.Running);
	}

	/// <summary>
	/// Verifies that a commit that is still running when the device stops answering is not mistaken for one that did not happen: the first reads see the old configuration, a later read sees the change, and the push ends as applied.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownThatLandsLate_EndsAppliedInsteadOfNotApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.Junos, "hostname r1");
		device.OnCommit = _ =>
		{
			device.CommitCandidateAfterReads(2);
			return FakeCommitResult.Unconfirmed;
		};
		ConfigChangeV2 change = CommitChange() with { CommitReconcileTimeout = TimeSpan.FromSeconds(10) };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.True(run.Result.CommitReconciled);
		Assert.Equal(4, device.Calls("Get"));
		Assert.Equal(1, device.Calls("Send"));
	}

	/// <summary>
	/// Verifies that a configuration that changed for another reason, without the verification passing, is not guessed at: the push ends as unknown for an operator, and nothing is rolled back or sent again.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownAndAnotherChangeLanded_EndsUnknownWithoutRollback()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommit = _ =>
		{
			device.Running.Add("hostname changed-elsewhere");
			return FakeCommitResult.Unconfirmed;
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", CommitChange() with { CommitReconcileTimeout = TimeSpan.FromSeconds(1) });

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Unknown, result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, result.ErrorCode);
		Assert.False(result.ChangeApplied);
		Assert.False(result.Committed);
		Assert.False(result.RollbackAttempted);
		Assert.Equal(1, device.Calls("Send"));
		Assert.Equal(0, device.Calls("Save"));
		Assert.True(result.VerifyAttempts >= 2);
		Assert.Contains("Review the device", result.Error, StringComparison.Ordinal);
		Assert.Equal(["hostname r1", "hostname changed-elsewhere"], device.Running);
	}

	/// <summary>
	/// Verifies that a device that cannot be read during the window leaves the outcome unknown, after the reads were retried, instead of guessing.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownAndTheReadBackFails_EndsUnknown()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommit = _ => FakeCommitResult.Unconfirmed;
		device.OnGetConfig = (index, _) => index == 0 ? "hostname r1" : throw NetTillerFailure.Create(DeviceErrorCodes.CONNECT_FAILED, "The connection failed.");

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", CommitChange());

		// Assert
		Assert.Equal(ConfigPushOutcome.Unknown, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, run.Result.ErrorCode);
		Assert.Null(run.Result.AfterSha256);
		Assert.Equal(1, device.Calls("Send"));
		Assert.Equal(0, device.Calls("Batch"));
	}

	/// <summary>
	/// Verifies that without a backup hash and without a verification there is nothing to read back: the push ends as unknown at once, with the device contacted only for the apply.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownWithoutBackupAndVerify_EndsUnknownWithoutReading()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommit = _ => Landed(device);
		ConfigChangeV2 change = new(["ntp server 10.0.0.1"])
		{
			CommitAfter = true,
			SaveMode = ConfigPushSaveMode.None,
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			RollbackCommands = ["no ntp server 10.0.0.1"],
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Unknown, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, run.Result.ErrorCode);
		Assert.False(run.Result.RollbackAttempted);
		Assert.Equal(["Send"], harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that without a backup hash a passing verification is the only evidence, and it decides: applied when it passes, and unknown (never not applied) when it does not.
	/// </summary>
	/// <param name="landed">Whether the commit landed on the device.</param>
	/// <param name="expected">The expected outcome.</param>
	[Theory]
	[InlineData(true, ConfigPushOutcome.Applied)]
	[InlineData(false, ConfigPushOutcome.Unknown)]
	public async Task Push_CommitUnknownWithoutBackup_IsDecidedByTheVerification(bool landed, ConfigPushOutcome expected)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommit = _ => landed ? Landed(device) : FakeCommitResult.Unconfirmed;
		ConfigChangeV2 change = CommitChange() with { BackupBeforeChange = false, CaptureAfterChange = false };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(expected, run.Result.Outcome);
		Assert.Equal(0, device.Calls("Get"));
		Assert.Equal(1, device.Calls("Send"));
		Assert.Null(run.Result.BeforeSha256);
	}

	/// <summary>
	/// Verifies that without a verification a changed configuration cannot be proven to be the change (unknown at once), while an unchanged one is still proven not to be applied when the window ends.
	/// </summary>
	/// <param name="landed">Whether the commit landed on the device.</param>
	/// <param name="expected">The expected outcome.</param>
	[Theory]
	[InlineData(true, ConfigPushOutcome.Unknown)]
	[InlineData(false, ConfigPushOutcome.NotApplied)]
	public async Task Push_CommitUnknownWithoutVerify_IsDecidedByTheBackupHash(bool landed, ConfigPushOutcome expected)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommit = _ => landed ? Landed(device) : FakeCommitResult.Unconfirmed;
		ConfigChangeV2 change = CommitChange() with { Verify = null, CommitReconcileTimeout = TimeSpan.FromMilliseconds(200) };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(expected, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, run.Result.ErrorCode);
		Assert.Equal(1, device.Calls("Send"));
		Assert.Equal(0, device.Calls("Batch"));
	}

	/// <summary>
	/// Verifies that an unchanged configuration outweighs a verification that passes: a verification that the old configuration also satisfies cannot tell the two states apart, so the push is not applied.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownAndTheVerificationAlsoPassesBeforeTheChange_EndsNotApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommit = _ => FakeCommitResult.Unconfirmed;
		device.OnCommand = (_, _) => "ntp server 10.0.0.1";

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", CommitChange());

		// Assert
		Assert.Equal(ConfigPushOutcome.NotApplied, run.Result.Outcome);
		Assert.Equal(0, device.Calls("Batch"));
	}

	#endregion

	#region Commit whose outcome is unknown: rolling back

	/// <summary>
	/// Verifies that a rollback commit that landed but was not confirmed is found by the read-back (the configuration equals the one before the change again) and the push ends as rolled back with the reason of the verification failure.
	/// </summary>
	[Fact]
	public async Task Push_RollbackCommitUnknownButLanded_EndsRolledBack()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommand = (_, _) => "not converged";
		device.OnCommit = index => index == 0 ? FakeCommitResult.Confirmed : Landed(device);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", NeverConvergingVerify(CommitChange()));

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.RolledBack, result.Outcome);
		Assert.Equal(DeviceErrorCodes.VERIFY_FAILED, result.ErrorCode);
		Assert.True(result.CommitReconciled);
		Assert.True(result.RollbackAttempted);
		Assert.False(result.ChangeApplied);
		Assert.Equal(2, device.Calls("Send"));
		Assert.Equal(["hostname r1"], device.Running);
		Assert.Equal(result.BeforeSha256, result.AfterSha256);
		Assert.Contains("Verification did not pass", result.Error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a rollback commit that did not land leaves the push unknown (the change may still be in effect), with no second rollback attempt.
	/// </summary>
	[Fact]
	public async Task Push_RollbackCommitUnknownAndNotLanded_EndsUnknown()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommand = (_, _) => "not converged";
		device.OnCommit = index => index == 0 ? FakeCommitResult.Confirmed : FakeCommitResult.Unconfirmed;

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", NeverConvergingVerify(CommitChange()));

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Unknown, result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, result.ErrorCode);
		Assert.True(result.RollbackAttempted);
		Assert.False(result.ChangeApplied);
		Assert.True(result.Committed);
		Assert.Equal(2, device.Calls("Send"));
		Assert.Equal(["hostname r1", "ntp server 10.0.0.1"], device.Running);
	}

	#endregion
}

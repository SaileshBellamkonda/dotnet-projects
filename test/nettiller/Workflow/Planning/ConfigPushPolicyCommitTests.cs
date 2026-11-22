// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Unit tests for the part of <see cref="ConfigPushPolicy"/> that handles commit-model platforms: the save that a platform may not
/// support, and the read-back after a commit that the device did not confirm (<c>CommitOutcomeUnknown</c>), as a pure function of the step
/// results.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigPushPolicyCommitTests
{
	private static ConfigPushPlan Plan(bool backup = true, bool verify = true, bool rollback = true, bool save = false, bool saveIfSupported = false, int reconcileTimeoutSeconds = 60, bool reconcileSchedule = true)
		=> new(
			HasGuard: false,
			BackupBeforeChange: backup,
			HasVerify: verify,
			HasRollback: rollback,
			SaveAfterVerify: save || saveIfSupported,
			VerifyTimeout: TimeSpan.FromSeconds(60),
			VerifySchedule: verify ? new BackoffSchedule(TimeSpan.FromSeconds(5), 2.0, TimeSpan.FromSeconds(30)) : null,
			SaveIfSupported: saveIfSupported,
			ReconcileTimeout: TimeSpan.FromSeconds(reconcileTimeoutSeconds),
			ReconcileSchedule: reconcileSchedule ? new BackoffSchedule(TimeSpan.FromSeconds(5), 2.0, TimeSpan.FromSeconds(30)) : null);

	private static ConfigPushDecision Advance(ConfigPushPlan plan, ConfigPushPhase phase, ConfigPushStepResult result, ConfigPushDecision? state = null)
		=> ConfigPushPolicy.Advance(plan, (state ?? new ConfigPushDecision(phase)) with { Next = phase }, result);

	private static ConfigPushStepResult Step(ConfigPushStepKind kind, string? errorCode = null, int attempt = 0, int elapsedSeconds = 0)
		=> new(kind, errorCode, Attempt: attempt, Elapsed: TimeSpan.FromSeconds(elapsedSeconds));

	private static ConfigPushStepResult Step(string kind, string? errorCode = null, int attempt = 0, int elapsedSeconds = 0)
		=> Step(Enum.Parse<ConfigPushStepKind>(kind), errorCode, attempt, elapsedSeconds);

	private static void AssertCompleted(ConfigPushDecision decision, ConfigPushOutcome outcome, string? errorCode, bool changeApplied, bool rollbackAttempted)
	{
		Assert.True(decision.IsCompleted);
		Assert.Equal(outcome, decision.Outcome);
		Assert.Equal(errorCode, decision.ErrorCode);
		Assert.Equal(changeApplied, decision.ChangeApplied);
		Assert.Equal(rollbackAttempted, decision.RollbackAttempted);
		Assert.Equal(TimeSpan.Zero, decision.Wait);
	}

	#region Apply with an unconfirmed commit

	/// <summary>
	/// Verifies that a commit that was not confirmed asks for a read-back when there is evidence to read (a backup hash, a verification, or both), after the first wait of the schedule, and without claiming that the change is applied.
	/// </summary>
	/// <param name="backup">Whether the configuration was read before the change.</param>
	/// <param name="verify">Whether the change has a verification.</param>
	[Theory]
	[InlineData(true, true)]
	[InlineData(true, false)]
	[InlineData(false, true)]
	public void Apply_CommitUnknownWithEvidence_ReadsTheDeviceBack(bool backup, bool verify)
	{
		// Act
		ConfigPushDecision decision = Advance(Plan(backup: backup, verify: verify), ConfigPushPhase.Apply, Step(ConfigPushStepKind.CommitUnknown, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN));

		// Assert
		Assert.False(decision.IsCompleted);
		Assert.Equal(ConfigPushPhase.ReconcileApply, decision.Next);
		Assert.Equal(TimeSpan.FromSeconds(5), decision.Wait);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, decision.ErrorCode);
		Assert.False(decision.ChangeApplied);
		Assert.False(decision.RollbackAttempted);
	}

	/// <summary>
	/// Verifies that without a backup hash and without a verification there is nothing to read back, so the push ends as unknown at once and is neither rolled back nor retried.
	/// </summary>
	[Fact]
	public void Apply_CommitUnknownWithoutAnyEvidence_EndsAsUnknown()
	{
		// Act
		ConfigPushDecision decision = Advance(Plan(backup: false, verify: false), ConfigPushPhase.Apply, Step(ConfigPushStepKind.CommitUnknown, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN));

		// Assert
		AssertCompleted(decision, ConfigPushOutcome.Unknown, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, changeApplied: false, rollbackAttempted: false);
	}

	/// <summary>
	/// Verifies that the first wait never overshoots the read-back window: it is cut to the window, and there is none when the window is zero.
	/// </summary>
	/// <param name="timeoutSeconds">The read-back window in seconds.</param>
	/// <param name="expectedWaitSeconds">The expected first wait in seconds.</param>
	[Theory]
	[InlineData(60, 5)]
	[InlineData(3, 3)]
	[InlineData(0, 0)]
	public void Apply_CommitUnknown_FirstWaitIsClampedToTheWindow(int timeoutSeconds, int expectedWaitSeconds)
	{
		// Act
		ConfigPushDecision decision = Advance(Plan(reconcileTimeoutSeconds: timeoutSeconds), ConfigPushPhase.Apply, Step(ConfigPushStepKind.CommitUnknown));

		// Assert
		Assert.Equal(ConfigPushPhase.ReconcileApply, decision.Next);
		Assert.Equal(TimeSpan.FromSeconds(expectedWaitSeconds), decision.Wait);
	}

	#endregion

	#region Read-back after the apply

	/// <summary>
	/// Verifies that a read-back that finds the post-change state continues like a verified change: to the save when one is wanted, otherwise it ends as applied. The change counts as applied and the error code is cleared.
	/// </summary>
	/// <param name="save">Whether a save is wanted.</param>
	/// <param name="expectedNext">The expected next phase, or Completed.</param>
	[Theory]
	[InlineData(true, "Save")]
	[InlineData(false, "Completed")]
	public void ReconcileApply_StateApplied_ContinuesLikeAVerifiedChange(bool save, string expectedNext)
	{
		// Arrange
		ConfigPushDecision reconciling = new(ConfigPushPhase.ReconcileApply, ErrorCode: DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN);

		// Act
		ConfigPushDecision decision = Advance(Plan(save: save), ConfigPushPhase.ReconcileApply, Step(ConfigPushStepKind.StateApplied, elapsedSeconds: 5), reconciling);

		// Assert
		Assert.Equal(expectedNext, decision.Next.ToString());
		Assert.True(decision.ChangeApplied);
		Assert.Null(decision.ErrorCode);
		if (!save)
		{
			Assert.Equal(ConfigPushOutcome.Applied, decision.Outcome);
		}
	}

	/// <summary>
	/// Verifies the decision table for an inconclusive or negative read-back after the apply: while time remains it waits and reads again (a commit that is still running must not be mistaken for one that did not happen), and only when the window ends does it decide, NotApplied for a configuration that still equals the one before the change and Unknown for everything else.
	/// </summary>
	/// <param name="kind">The step kind of the read.</param>
	/// <param name="attempt">The zero-based index of the read.</param>
	/// <param name="elapsedSeconds">The time since the first read.</param>
	/// <param name="hasVerify">Whether the change has a verification.</param>
	/// <param name="expectedWaitSeconds">The expected wait, or -1 when the push ends.</param>
	/// <param name="expectedOutcome">The expected outcome when the push ends.</param>
	[Theory]
	[InlineData("StateUnchanged", 0, 0, true, 5, null)]
	[InlineData("StateUnchanged", 1, 5, true, 10, null)]
	[InlineData("StateUnchanged", 3, 35, true, 25, null)]
	[InlineData("StateUnchanged", 4, 60, true, -1, ConfigPushOutcome.NotApplied)]
	[InlineData("StateUnchanged", 4, 60, false, -1, ConfigPushOutcome.NotApplied)]
	[InlineData("StateUnproven", 0, 0, true, 5, null)]
	[InlineData("StateUnproven", 4, 60, true, -1, ConfigPushOutcome.Unknown)]
	[InlineData("StateUnreadable", 0, 0, true, 5, null)]
	[InlineData("StateUnreadable", 4, 60, true, -1, ConfigPushOutcome.Unknown)]
	[InlineData("StateUnreadable", 0, 0, false, 5, null)]
	[InlineData("Faulted", 0, 0, true, 5, null)]
	[InlineData("Faulted", 4, 60, true, -1, ConfigPushOutcome.Unknown)]
	public void ReconcileApply_NotConclusive_WaitsUntilTheWindowEnds(string kind, int attempt, int elapsedSeconds, bool hasVerify, int expectedWaitSeconds, ConfigPushOutcome? expectedOutcome)
	{
		// Arrange
		ConfigPushDecision reconciling = new(ConfigPushPhase.ReconcileApply, ErrorCode: DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN);

		// Act
		ConfigPushDecision decision = Advance(Plan(verify: hasVerify), ConfigPushPhase.ReconcileApply, Step(kind, attempt: attempt, elapsedSeconds: elapsedSeconds), reconciling);

		// Assert
		if (expectedOutcome is null)
		{
			Assert.False(decision.IsCompleted);
			Assert.Equal(ConfigPushPhase.ReconcileApply, decision.Next);
			Assert.Equal(TimeSpan.FromSeconds(expectedWaitSeconds), decision.Wait);
			Assert.False(decision.ChangeApplied);
		}
		else
		{
			AssertCompleted(decision, expectedOutcome.Value, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, changeApplied: false, rollbackAttempted: false);
		}
	}

	/// <summary>
	/// Verifies that a configuration that differs from the one before the change cannot be proven to be the change without a verification, so the push ends as unknown at once even though time remains.
	/// </summary>
	[Fact]
	public void ReconcileApply_StateUnprovenWithoutVerification_EndsAsUnknownAtOnce()
	{
		// Arrange
		ConfigPushDecision reconciling = new(ConfigPushPhase.ReconcileApply, ErrorCode: DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN);

		// Act
		ConfigPushDecision decision = Advance(Plan(verify: false), ConfigPushPhase.ReconcileApply, Step(ConfigPushStepKind.StateUnproven, attempt: 0, elapsedSeconds: 0), reconciling);

		// Assert
		AssertCompleted(decision, ConfigPushOutcome.Unknown, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, changeApplied: false, rollbackAttempted: false);
	}

	/// <summary>
	/// Verifies that a window of zero decides on the first read: an unchanged configuration is NotApplied, a changed one that fails its verification is Unknown.
	/// </summary>
	[Fact]
	public void ReconcileApply_ZeroWindow_DecidesOnTheFirstRead()
	{
		// Arrange
		ConfigPushPlan plan = Plan(reconcileTimeoutSeconds: 0);
		ConfigPushDecision reconciling = new(ConfigPushPhase.ReconcileApply, ErrorCode: DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN);

		// Act & Assert
		AssertCompleted(Advance(plan, ConfigPushPhase.ReconcileApply, Step(ConfigPushStepKind.StateUnchanged), reconciling), ConfigPushOutcome.NotApplied, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, changeApplied: false, rollbackAttempted: false);
		AssertCompleted(Advance(plan, ConfigPushPhase.ReconcileApply, Step(ConfigPushStepKind.StateUnproven), reconciling), ConfigPushOutcome.Unknown, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, changeApplied: false, rollbackAttempted: false);
	}

	#endregion

	#region Rollback with an unconfirmed commit

	/// <summary>
	/// Verifies that a rollback whose commit was not confirmed reads the device back against the backup hash and keeps the reason of the rollback, and that without a backup hash it ends as unknown at once.
	/// </summary>
	[Fact]
	public void Rollback_CommitUnknown_ReadsBackOnlyWithABackupHash()
	{
		// Arrange
		ConfigPushDecision rollingBack = new(ConfigPushPhase.Rollback, ErrorCode: DeviceErrorCodes.VERIFY_FAILED, ChangeApplied: true, RollbackAttempted: true);

		// Act
		ConfigPushDecision withBackup = Advance(Plan(backup: true), ConfigPushPhase.Rollback, Step(ConfigPushStepKind.CommitUnknown, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN), rollingBack);
		ConfigPushDecision withoutBackup = Advance(Plan(backup: false), ConfigPushPhase.Rollback, Step(ConfigPushStepKind.CommitUnknown, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN), rollingBack);

		// Assert
		Assert.Equal(ConfigPushPhase.ReconcileRollback, withBackup.Next);
		Assert.Equal(DeviceErrorCodes.VERIFY_FAILED, withBackup.ErrorCode);
		Assert.Equal(TimeSpan.FromSeconds(5), withBackup.Wait);
		Assert.True(withBackup.RollbackAttempted);
		AssertCompleted(withoutBackup, ConfigPushOutcome.Unknown, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, changeApplied: false, rollbackAttempted: true);
	}

	/// <summary>
	/// Verifies the read-back after a rollback: only a configuration equal to the one before the change proves the rollback (and ends the read-back at once, with the original reason), every other result waits for the window to end and then ends as unknown.
	/// </summary>
	/// <param name="kind">The step kind of the read.</param>
	/// <param name="elapsedSeconds">The time since the first read.</param>
	/// <param name="expectedOutcome">The expected outcome, or <see langword="null"/> when the read-back continues.</param>
	[Theory]
	[InlineData("StateUnchanged", 0, ConfigPushOutcome.RolledBack)]
	[InlineData("StateUnproven", 0, null)]
	[InlineData("StateUnproven", 60, ConfigPushOutcome.Unknown)]
	[InlineData("StateUnreadable", 0, null)]
	[InlineData("StateUnreadable", 60, ConfigPushOutcome.Unknown)]
	[InlineData("Faulted", 60, ConfigPushOutcome.Unknown)]
	public void ReconcileRollback_Table_DecidesTheOutcome(string kind, int elapsedSeconds, ConfigPushOutcome? expectedOutcome)
	{
		// Arrange
		ConfigPushDecision reconciling = new(ConfigPushPhase.ReconcileRollback, ErrorCode: DeviceErrorCodes.VERIFY_FAILED, ChangeApplied: true, RollbackAttempted: true);

		// Act
		ConfigPushDecision decision = Advance(Plan(), ConfigPushPhase.ReconcileRollback, Step(kind, elapsedSeconds: elapsedSeconds), reconciling);

		// Assert
		switch (expectedOutcome)
		{
			case null:
				Assert.False(decision.IsCompleted);
				Assert.Equal(ConfigPushPhase.ReconcileRollback, decision.Next);
				Assert.True(decision.Wait > TimeSpan.Zero);
				break;
			case ConfigPushOutcome.RolledBack:
				AssertCompleted(decision, ConfigPushOutcome.RolledBack, DeviceErrorCodes.VERIFY_FAILED, changeApplied: false, rollbackAttempted: true);
				break;
			default:
				AssertCompleted(decision, ConfigPushOutcome.Unknown, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, changeApplied: false, rollbackAttempted: true);
				break;
		}
	}

	#endregion

	#region Save

	/// <summary>
	/// Verifies the save that a device type may not support: it is accepted and flagged only for the mode that says so, and only for the Unsupported code; a plain save mode keeps failing, so a requested save is never skipped silently.
	/// </summary>
	/// <param name="saveIfSupported">Whether the plan accepts a device type without a save command.</param>
	/// <param name="kind">The step kind of the save.</param>
	/// <param name="errorCode">The code of a faulted save.</param>
	/// <param name="expectedOutcome">The expected outcome.</param>
	/// <param name="expectedSaveUnsupported">Whether the decision reports that the save was unsupported.</param>
	[Theory]
	[InlineData(false, "Succeeded", null, ConfigPushOutcome.Applied, false)]
	[InlineData(true, "Succeeded", null, ConfigPushOutcome.Applied, false)]
	[InlineData(true, "Faulted", DeviceErrorCodes.UNSUPPORTED, ConfigPushOutcome.Applied, true)]
	[InlineData(false, "Faulted", DeviceErrorCodes.UNSUPPORTED, ConfigPushOutcome.Failed, false)]
	[InlineData(true, "Faulted", DeviceErrorCodes.TIMEOUT, ConfigPushOutcome.Failed, false)]
	[InlineData(true, "Faulted", DeviceErrorCodes.CONFIG_REJECTED, ConfigPushOutcome.Failed, false)]
	public void Save_Table_AcceptsAnUnsupportedSaveOnlyWhenAsked(bool saveIfSupported, string kind, string? errorCode, ConfigPushOutcome expectedOutcome, bool expectedSaveUnsupported)
	{
		// Arrange
		ConfigPushDecision saving = new(ConfigPushPhase.Save, ChangeApplied: true);

		// Act
		ConfigPushDecision decision = Advance(Plan(save: true, saveIfSupported: saveIfSupported), ConfigPushPhase.Save, Step(kind, errorCode), saving);

		// Assert
		Assert.True(decision.IsCompleted);
		Assert.Equal(expectedOutcome, decision.Outcome);
		Assert.Equal(expectedSaveUnsupported, decision.SaveUnsupported);
		Assert.True(decision.ChangeApplied);
		Assert.Equal(expectedOutcome == ConfigPushOutcome.Failed ? errorCode : null, decision.ErrorCode);
	}

	#endregion

	#region Without a reconcile schedule

	/// <summary>
	/// Verifies that a plan without a reconcile schedule reads the device back at once, with no wait, after a commit that was not confirmed.
	/// </summary>
	[Fact]
	public void Apply_CommitUnknownWithoutAReconcileSchedule_ReadsTheDeviceBackWithoutWaiting()
	{
		// Act
		ConfigPushDecision decision = Advance(Plan(reconcileSchedule: false), ConfigPushPhase.Apply, Step(ConfigPushStepKind.CommitUnknown, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN));

		// Assert
		Assert.False(decision.IsCompleted);
		Assert.Equal(ConfigPushPhase.ReconcileApply, decision.Next);
		Assert.Equal(TimeSpan.Zero, decision.Wait);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, decision.ErrorCode);
	}

	/// <summary>
	/// Verifies that without a reconcile schedule the first read after the apply is the last one: an unchanged configuration ends as not applied, and every other result that does not prove the change ends as unknown.
	/// </summary>
	/// <param name="kind">The result of the read-back.</param>
	/// <param name="expectedOutcome">The expected outcome.</param>
	[Theory]
	[InlineData("StateUnchanged", ConfigPushOutcome.NotApplied)]
	[InlineData("StateUnproven", ConfigPushOutcome.Unknown)]
	[InlineData("StateUnreadable", ConfigPushOutcome.Unknown)]
	[InlineData("Faulted", ConfigPushOutcome.Unknown)]
	public void ReconcileApply_WithoutAReconcileSchedule_EndsAtTheFirstInconclusiveRead(string kind, ConfigPushOutcome expectedOutcome)
	{
		// Arrange
		ConfigPushDecision reconciling = new(ConfigPushPhase.ReconcileApply, ErrorCode: DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN);

		// Act
		ConfigPushDecision decision = Advance(Plan(reconcileSchedule: false), ConfigPushPhase.ReconcileApply, Step(kind), reconciling);

		// Assert
		AssertCompleted(decision, expectedOutcome, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, changeApplied: false, rollbackAttempted: false);
	}

	/// <summary>
	/// Verifies that without a reconcile schedule the first read after the rollback is the last one: the configuration of before the change ends as rolled back, and anything else ends as unknown with the rollback marked as attempted.
	/// </summary>
	/// <param name="kind">The result of the read-back.</param>
	/// <param name="expectedOutcome">The expected outcome.</param>
	/// <param name="expectedCode">The expected code.</param>
	[Theory]
	[InlineData("StateUnchanged", ConfigPushOutcome.RolledBack, DeviceErrorCodes.VERIFY_FAILED)]
	[InlineData("StateUnreadable", ConfigPushOutcome.Unknown, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN)]
	[InlineData("StateUnproven", ConfigPushOutcome.Unknown, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN)]
	public void ReconcileRollback_WithoutAReconcileSchedule_EndsAtTheFirstRead(string kind, ConfigPushOutcome expectedOutcome, string expectedCode)
	{
		// Arrange
		ConfigPushDecision reconciling = new(ConfigPushPhase.ReconcileRollback, ErrorCode: DeviceErrorCodes.VERIFY_FAILED, ChangeApplied: true, RollbackAttempted: true);

		// Act
		ConfigPushDecision decision = Advance(Plan(reconcileSchedule: false), ConfigPushPhase.ReconcileRollback, Step(kind), reconciling);

		// Assert
		AssertCompleted(decision, expectedOutcome, expectedCode, changeApplied: false, rollbackAttempted: true);
	}

	#endregion

	#region Whole paths

	private static (List<string> Phases, ConfigPushDecision Final, List<TimeSpan> Waits) Drive(ConfigPushPlan plan, Func<ConfigPushPhase, int, TimeSpan, ConfigPushStepResult> script)
	{
		List<string> phases = [];
		List<TimeSpan> waits = [];
		ConfigPushDecision decision = ConfigPushPolicy.Start(plan);
		TimeSpan elapsed = TimeSpan.Zero;
		int attempt = 0;
		ConfigPushPhase previous = decision.Next;
		while (!decision.IsCompleted)
		{
			// Like the workflow, the time of a polling phase is measured from its first read, so the wait before that read is not part of it.
			if (decision.Next != previous)
			{
				attempt = 0;
				elapsed = TimeSpan.Zero;
				previous = decision.Next;
			}
			else
			{
				elapsed += decision.Wait;
			}

			if (decision.Wait > TimeSpan.Zero)
			{
				waits.Add(decision.Wait);
			}

			phases.Add(decision.Next.ToString());
			ConfigPushStepResult step = script(decision.Next, attempt, elapsed);
			attempt++;
			decision = ConfigPushPolicy.Advance(plan, decision, step);
		}

		return (phases, decision, waits);
	}

	/// <summary>
	/// Verifies the read-back of a commit that never landed: reads on the schedule (whose waits add up to exactly the window) with the same answer every time, and only at the end NotApplied, with no rollback and no save.
	/// </summary>
	[Fact]
	public void Path_UnconfirmedCommitThatNeverLands_ReadsUntilTheWindowEndsThenNotApplied()
	{
		// Act
		(List<string> phases, ConfigPushDecision final, List<TimeSpan> waits) = Drive(Plan(save: true), static (phase, attempt, elapsed) => phase switch
		{
			ConfigPushPhase.Apply => new ConfigPushStepResult(ConfigPushStepKind.CommitUnknown),
			ConfigPushPhase.ReconcileApply => new ConfigPushStepResult(ConfigPushStepKind.StateUnchanged, Attempt: attempt, Elapsed: elapsed),
			_ => new ConfigPushStepResult(ConfigPushStepKind.Succeeded),
		});

		// Assert
		Assert.Equal("Backup", phases[0]);
		Assert.Equal("Apply", phases[1]);
		Assert.All(phases.Skip(2), static phase => Assert.Equal("ReconcileApply", phase));
		Assert.True(phases.Count > 3);
		Assert.DoesNotContain("Rollback", phases);
		Assert.DoesNotContain("Save", phases);
		Assert.Equal(TimeSpan.FromSeconds(5), waits[0]);
		Assert.Equal(TimeSpan.FromSeconds(60), waits.Skip(1).Aggregate(TimeSpan.Zero, static (sum, wait) => sum + wait));
		AssertCompleted(final, ConfigPushOutcome.NotApplied, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, changeApplied: false, rollbackAttempted: false);
	}

	/// <summary>
	/// Verifies a commit that lands late: the first reads see the old configuration and wait, a later read proves the change, and the push saves.
	/// </summary>
	[Fact]
	public void Path_UnconfirmedCommitThatLandsLate_IsAppliedAndSaved()
	{
		// Act
		(List<string> phases, ConfigPushDecision final, _) = Drive(Plan(save: true), static (phase, attempt, elapsed) =>
		{
			if (phase == ConfigPushPhase.ReconcileApply)
			{
				ConfigPushStepKind kind = attempt < 2 ? ConfigPushStepKind.StateUnchanged : ConfigPushStepKind.StateApplied;
				return new ConfigPushStepResult(kind, Attempt: attempt, Elapsed: elapsed);
			}

			return phase == ConfigPushPhase.Apply ? new ConfigPushStepResult(ConfigPushStepKind.CommitUnknown) : new ConfigPushStepResult(ConfigPushStepKind.Succeeded);
		});

		// Assert
		Assert.Equal(["Backup", "Apply", "ReconcileApply", "ReconcileApply", "ReconcileApply", "Save"], phases);
		AssertCompleted(final, ConfigPushOutcome.Applied, null, changeApplied: true, rollbackAttempted: false);
	}

	/// <summary>
	/// Verifies a failed verification after a confirmed commit whose rollback commit is not confirmed: the rollback is read back against the backup hash and ends as rolled back with the reason of the verification failure.
	/// </summary>
	[Fact]
	public void Path_VerificationFailsAndTheRollbackCommitIsUnconfirmed_EndsRolledBackAfterTheReadBack()
	{
		// Act
		(List<string> phases, ConfigPushDecision final, _) = Drive(Plan(), static (phase, attempt, elapsed) => phase switch
		{
			ConfigPushPhase.Verify => new ConfigPushStepResult(ConfigPushStepKind.VerifyMismatch, Attempt: attempt, Elapsed: elapsed),
			ConfigPushPhase.Rollback => new ConfigPushStepResult(ConfigPushStepKind.CommitUnknown),
			ConfigPushPhase.ReconcileRollback => new ConfigPushStepResult(ConfigPushStepKind.StateUnchanged),
			_ => new ConfigPushStepResult(ConfigPushStepKind.Succeeded),
		});

		// Assert
		Assert.Equal("Rollback", phases[^2]);
		Assert.Equal("ReconcileRollback", phases[^1]);
		AssertCompleted(final, ConfigPushOutcome.RolledBack, DeviceErrorCodes.VERIFY_FAILED, changeApplied: false, rollbackAttempted: true);
	}

	#endregion
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Unit tests for <see cref="ConfigPushPolicy"/>: every transition of the guard, backup, apply, verify, rollback, and
/// save state machine, as a pure function of the step results.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ConfigPushPolicyTests
{
	private static ConfigPushPlan Plan(bool guard = false, bool backup = true, bool verify = true, bool rollback = true, bool save = true, int verifyTimeoutSeconds = 60)
		=> new(guard, backup, verify, rollback, save, TimeSpan.FromSeconds(verifyTimeoutSeconds), verify ? new BackoffSchedule(TimeSpan.FromSeconds(5), 2.0, TimeSpan.FromSeconds(30)) : null);

	private static ConfigPushDecision Advance(ConfigPushPlan plan, ConfigPushPhase phase, ConfigPushStepResult result, ConfigPushDecision? state = null)
		=> ConfigPushPolicy.Advance(plan, (state ?? new ConfigPushDecision(phase)) with { Next = phase }, result);

	private static ConfigPushStepResult Step(string kind, string? errorCode = null, bool rollbackAttempted = false, bool rolledBack = false, int attempt = 0, int elapsedSeconds = 0)
		=> new(Enum.Parse<ConfigPushStepKind>(kind), errorCode, rollbackAttempted, rolledBack, attempt, TimeSpan.FromSeconds(elapsedSeconds));

	private static void AssertNext(ConfigPushDecision decision, string expectedNext)
	{
		Assert.Equal(expectedNext, decision.Next.ToString());
		Assert.False(decision.IsCompleted);
		Assert.Null(decision.Outcome);
	}

	private static void AssertCompleted(ConfigPushDecision decision, string outcome, string? errorCode, bool changeApplied, bool rollbackAttempted)
	{
		Assert.True(decision.IsCompleted);
		Assert.Equal(outcome, decision.Outcome?.ToString());
		Assert.Equal(errorCode, decision.ErrorCode);
		Assert.Equal(changeApplied, decision.ChangeApplied);
		Assert.Equal(rollbackAttempted, decision.RollbackAttempted);
		Assert.Equal(TimeSpan.Zero, decision.Wait);
	}

	#region Start

	/// <summary>
	/// Verifies the first step for every combination of guard and backup.
	/// </summary>
	[Theory]
	[InlineData(true, true, "Guard")]
	[InlineData(true, false, "Guard")]
	[InlineData(false, true, "Backup")]
	[InlineData(false, false, "Apply")]
	public void Start_Table_PicksTheFirstStep(bool guard, bool backup, string expected)
	{
		// Act
		ConfigPushDecision decision = ConfigPushPolicy.Start(Plan(guard: guard, backup: backup));

		// Assert
		AssertNext(decision, expected);
	}

	#endregion

	#region Guard

	/// <summary>
	/// Verifies the guard step: a satisfied guard continues to the backup (or the apply), a skip match ends as already applied, an unmet precondition ends as a verification failure without any change, and a fault ends as failed.
	/// </summary>
	[Theory]
	[InlineData("Succeeded", null, true, "Backup", null, null)]
	[InlineData("Succeeded", null, false, "Apply", null, null)]
	[InlineData("GuardSkip", null, true, "Completed", "AlreadyApplied", null)]
	[InlineData("GuardRejected", null, true, "Completed", "Failed", DeviceErrorCodes.VERIFY_FAILED)]
	[InlineData("Faulted", DeviceErrorCodes.CONNECT_FAILED, true, "Completed", "Failed", DeviceErrorCodes.CONNECT_FAILED)]
	[InlineData("Faulted", null, true, "Completed", "Failed", DeviceErrorCodes.UNKNOWN)]
	public void Guard_Table_DecidesTheNextStep(string kind, string? errorCode, bool backup, string expectedNext, string? expectedOutcome, string? expectedCode)
	{
		// Act
		ConfigPushDecision decision = Advance(Plan(guard: true, backup: backup), ConfigPushPhase.Guard, Step(kind, errorCode));

		// Assert
		if (expectedOutcome is null)
		{
			AssertNext(decision, expectedNext);
		}
		else
		{
			AssertCompleted(decision, expectedOutcome, expectedCode, changeApplied: false, rollbackAttempted: false);
		}
	}

	#endregion

	#region Backup

	/// <summary>
	/// Verifies that a backup continues to the apply, and that a failed backup ends the push before the device is changed.
	/// </summary>
	[Fact]
	public void Backup_SuccessContinuesAndFaultFails()
	{
		// Arrange
		ConfigPushPlan plan = Plan();

		// Act & Assert
		AssertNext(Advance(plan, ConfigPushPhase.Backup, Step("Succeeded")), "Apply");
		AssertCompleted(Advance(plan, ConfigPushPhase.Backup, Step("Faulted", DeviceErrorCodes.AUTH_FAILED)), "Failed", DeviceErrorCodes.AUTH_FAILED, changeApplied: false, rollbackAttempted: false);
	}

	#endregion

	#region Apply

	/// <summary>
	/// Verifies the apply step for the plans with and without a verification and a save: success (or an in-session guard skip) continues, a fault fails, and a rejected line ends as rolled back only when the session rolled it back.
	/// </summary>
	[Theory]
	[InlineData("Succeeded", null, false, false, true, true, "Verify", null, null, true, false)]
	[InlineData("GuardSkip", null, false, false, true, true, "Verify", null, null, true, false)]
	[InlineData("GuardSkipAfterUndecidedGuard", null, false, false, true, true, "Completed", "AlreadyApplied", null, false, false)]
	[InlineData("GuardSkipAfterUndecidedGuard", null, false, false, false, false, "Completed", "AlreadyApplied", null, false, false)]
	[InlineData("Succeeded", null, false, false, false, true, "Save", null, null, true, false)]
	[InlineData("Succeeded", null, false, false, false, false, "Completed", "Applied", null, true, false)]
	[InlineData("Faulted", DeviceErrorCodes.TIMEOUT, false, false, true, true, "Completed", "Failed", DeviceErrorCodes.TIMEOUT, false, false)]
	[InlineData("Faulted", null, false, false, true, true, "Completed", "Failed", DeviceErrorCodes.UNKNOWN, false, false)]
	[InlineData("ApplyRejected", null, true, true, true, true, "Completed", "RolledBack", DeviceErrorCodes.CONFIG_REJECTED, false, true)]
	[InlineData("ApplyRejected", null, true, false, true, true, "Completed", "Failed", DeviceErrorCodes.CONFIG_REJECTED, false, true)]
	[InlineData("ApplyRejected", null, false, false, true, true, "Completed", "Failed", DeviceErrorCodes.CONFIG_REJECTED, false, false)]
	public void Apply_Table_DecidesTheNextStep(string kind, string? errorCode, bool rollbackAttempted, bool rolledBack, bool hasVerify, bool save, string expectedNext, string? expectedOutcome, string? expectedCode, bool expectedChangeApplied, bool expectedRollbackAttempted)
	{
		// Arrange
		ConfigPushPlan plan = Plan(verify: hasVerify, save: save);

		// Act
		ConfigPushDecision decision = Advance(plan, ConfigPushPhase.Apply, Step(kind, errorCode, rollbackAttempted, rolledBack));

		// Assert
		if (expectedOutcome is null)
		{
			AssertNext(decision, expectedNext);
			Assert.Equal(expectedChangeApplied, decision.ChangeApplied);
		}
		else
		{
			AssertCompleted(decision, expectedOutcome, expectedCode, expectedChangeApplied, expectedRollbackAttempted);
		}
	}

	/// <summary>
	/// Verifies that an apply that faulted after the step rolled back in its own session reports the rollback (the flag comes from the failure), and that a fault without one does not.
	/// </summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Apply_FaultedStep_ReportsTheRollbackTheActivityRan(bool rollbackAttempted)
	{
		// Act
		ConfigPushDecision decision = Advance(Plan(), ConfigPushPhase.Apply, Step("Faulted", DeviceErrorCodes.TIMEOUT, rollbackAttempted));

		// Assert
		AssertCompleted(decision, "Failed", DeviceErrorCodes.TIMEOUT, changeApplied: false, rollbackAttempted);
		Assert.False(decision.PartiallyApplied);
	}

	/// <summary>
	/// Verifies that a faulted apply fills in the code Unknown when the failure carries none, for a failure that was rolled back as well as for one that was not, and that a rollback attempt already on the decision
	/// or reported by the failure survives into the result, whichever side reports it.
	/// </summary>
	/// <param name="rollback">What the failure reports about the rollback.</param>
	/// <param name="errorCode">The code of the failure, or <see langword="null"/> when it carries none.</param>
	/// <param name="decisionRollbackAttempted">Whether the decision the step ran under already reports a rollback attempt.</param>
	/// <param name="stepRollbackAttempted">Whether the failure reports a rollback attempt.</param>
	/// <param name="expectedOutcome">The expected outcome.</param>
	/// <param name="expectedCode">The expected code.</param>
	/// <param name="expectedRollbackAttempted">Whether the decision reports a rollback attempt.</param>
	[Theory]
	[InlineData(NetTillerRollbackOutcome.RolledBack, null, false, false, ConfigPushOutcome.RolledBack, DeviceErrorCodes.UNKNOWN, true)]
	[InlineData(NetTillerRollbackOutcome.RolledBack, DeviceErrorCodes.TIMEOUT, true, false, ConfigPushOutcome.RolledBack, DeviceErrorCodes.TIMEOUT, true)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, null, false, false, ConfigPushOutcome.Failed, DeviceErrorCodes.UNKNOWN, false)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, null, true, false, ConfigPushOutcome.Failed, DeviceErrorCodes.UNKNOWN, true)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, DeviceErrorCodes.TIMEOUT, true, true, ConfigPushOutcome.Failed, DeviceErrorCodes.TIMEOUT, true)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, DeviceErrorCodes.TIMEOUT, false, true, ConfigPushOutcome.Failed, DeviceErrorCodes.TIMEOUT, true)]
	public void Apply_FaultedStep_FillsAMissingCodeAndKeepsARollbackAttempt(NetTillerRollbackOutcome rollback, string? errorCode, bool decisionRollbackAttempted, bool stepRollbackAttempted, ConfigPushOutcome expectedOutcome, string expectedCode, bool expectedRollbackAttempted)
	{
		// Arrange
		ConfigPushDecision state = new(ConfigPushPhase.Apply, RollbackAttempted: decisionRollbackAttempted);
		ConfigPushStepResult step = new(ConfigPushStepKind.Faulted, errorCode, RollbackAttempted: stepRollbackAttempted, Rollback: rollback);

		// Act
		ConfigPushDecision decision = Advance(Plan(), ConfigPushPhase.Apply, step, state);

		// Assert
		Assert.True(decision.IsCompleted);
		Assert.Equal(expectedOutcome, decision.Outcome);
		Assert.Equal(expectedCode, decision.ErrorCode);
		Assert.Equal(expectedRollbackAttempted, decision.RollbackAttempted);
		Assert.False(decision.ChangeApplied);
	}

	/// <summary>
	/// Verifies that the apply goes on to the verification for every step kind it does not handle itself, and counts the change as applied: only a fault, an unconfirmed commit, a rejected line, and a skip
	/// after an undecided guard have a meaning of their own in this phase.
	/// </summary>
	/// <param name="kind">The step kind.</param>
	[Theory]
	[InlineData("GuardRejected")]
	[InlineData("VerifyMismatch")]
	[InlineData("StateApplied")]
	[InlineData("StateUnchanged")]
	[InlineData("StateUnproven")]
	[InlineData("StateUnreadable")]
	public void Apply_AnyOtherStepKind_GoesOnToTheVerification(string kind)
	{
		// Act
		ConfigPushDecision decision = Advance(Plan(verify: true), ConfigPushPhase.Apply, Step(kind));

		// Assert
		AssertNext(decision, "Verify");
		Assert.True(decision.ChangeApplied);
	}

	/// <summary>
	/// Verifies that an apply that faulted with a failure that says the device may hold part of the change (lines were accepted and no rollback is confirmed)
	/// is flagged as partially applied, never as applied, and that a fault that does not say so is not.
	/// </summary>
	/// <param name="partiallyApplied">Whether the failure carries the token.</param>
	/// <param name="rollbackAttempted">Whether the failure reports a rollback.</param>
	[Theory]
	[InlineData(true, false)]
	[InlineData(true, true)]
	[InlineData(false, false)]
	[InlineData(false, true)]
	public void Apply_FaultedStep_FlagsAPartialChangeOnlyWhenTheFailureSaysSo(bool partiallyApplied, bool rollbackAttempted)
	{
		// Arrange
		ConfigPushStepResult step = new(ConfigPushStepKind.Faulted, DeviceErrorCodes.CONFIG_REJECTED, RollbackAttempted: rollbackAttempted, PartiallyApplied: partiallyApplied);

		// Act
		ConfigPushDecision decision = Advance(Plan(), ConfigPushPhase.Apply, step);

		// Assert
		AssertCompleted(decision, "Failed", DeviceErrorCodes.CONFIG_REJECTED, changeApplied: false, rollbackAttempted);
		Assert.Equal(partiallyApplied, decision.PartiallyApplied);
	}

	/// <summary>
	/// Verifies that a rejected line is flagged as partially applied when it was not the only line sent (or the count is unknown), never as applied, and is not flagged when the rejected line was the first, or when the session rolled it back.
	/// </summary>
	/// <param name="linesSent">The number of lines the applying session wrote, the rejected one included; zero when the worker did not report it.</param>
	/// <param name="rolledBack">Whether the session's rollback succeeded.</param>
	/// <param name="expectedPartiallyApplied">Whether the decision flags a partial change.</param>
	[Theory]
	[InlineData(1, false, false)]
	[InlineData(2, false, true)]
	[InlineData(7, false, true)]
	[InlineData(0, false, true)]
	[InlineData(3, true, false)]
	[InlineData(0, true, false)]
	public void Apply_RejectedLine_FlagsAPartialChangeOnlyWhenEarlierLinesMayBeOnTheDevice(int linesSent, bool rolledBack, bool expectedPartiallyApplied)
	{
		// Arrange
		ConfigPushStepResult step = new(ConfigPushStepKind.ApplyRejected, RollbackAttempted: rolledBack, RolledBack: rolledBack, LinesSent: linesSent);

		// Act
		ConfigPushDecision decision = Advance(Plan(), ConfigPushPhase.Apply, step);

		// Assert
		Assert.True(decision.IsCompleted);
		Assert.Equal(expectedPartiallyApplied, decision.PartiallyApplied);
		Assert.False(decision.ChangeApplied);
		Assert.Equal(rolledBack ? ConfigPushOutcome.RolledBack : ConfigPushOutcome.Failed, decision.Outcome);
	}

	/// <summary>
	/// Verifies that a worker that reports what the device still holds after a rejected line is believed over the line count: zero means that none of the earlier
	/// lines is there (a discarded candidate, a FortiOS block that was aborted), so the change is not partial although several lines were written; a positive count
	/// is partial; a worker that does not report it (<see langword="null"/>) is read by the line count, as it always was. Zero is believed whatever the line count says,
	/// the count of a refused commit of the only line of a private-candidate platform included (the worker reports zero lines sent there: the lines went into a candidate that is
	/// discarded).
	/// </summary>
	/// <param name="linesSent">The number of lines the applying session wrote, the rejected one included.</param>
	/// <param name="retained">The count the worker reports, or <see langword="null"/>.</param>
	/// <param name="expectedPartiallyApplied">Whether the decision flags a partial change.</param>
	[Theory]
	[InlineData(3, 0, false)]
	[InlineData(3, 1, true)]
	[InlineData(3, 2, true)]
	[InlineData(1, 0, false)]
	[InlineData(0, 0, false)]
	[InlineData(3, null, true)]
	[InlineData(1, null, false)]
	[InlineData(0, null, true)]
	public void Apply_RejectedLineWithAReportedRetainedCount_IsBelievedOverTheLineCount(int linesSent, int? retained, bool expectedPartiallyApplied)
	{
		// Arrange
		ConfigPushStepResult step = new(ConfigPushStepKind.ApplyRejected, LinesSent: linesSent, RetainedLineCount: retained);

		// Act
		ConfigPushDecision decision = Advance(Plan(), ConfigPushPhase.Apply, step);

		// Assert
		Assert.True(decision.IsCompleted);
		Assert.Equal(expectedPartiallyApplied, decision.PartiallyApplied);
		Assert.Equal(ConfigPushOutcome.Failed, decision.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, decision.ErrorCode);
		Assert.False(decision.RollbackAttempted);
	}


	/// <summary>
	/// Verifies how a fault of the apply step is read in the three states of a rollback: a rollback that is in effect ends the push as rolled back with the code of the failure, a rollback that is unknown (or that
	/// the failure flags as partial) ends it as failed and partially applied, and a rollback that was not needed leaves the flag as the failure reported it, so that "not needed" never clears evidence of a partial change.
	/// </summary>
	/// <param name="rollback">What the failure reports about the rollback.</param>
	/// <param name="partiallyApplied">Whether the failure carries the partial token.</param>
	/// <param name="rollbackAttempted">Whether the failure reports a rollback attempt.</param>
	/// <param name="expectedOutcome">The expected outcome.</param>
	/// <param name="expectedPartiallyApplied">Whether the decision flags a partial change.</param>
	/// <param name="expectedRollback">What the decision says the device holds.</param>
	[Theory]
	[InlineData(NetTillerRollbackOutcome.RolledBack, false, true, ConfigPushOutcome.RolledBack, false, NetTillerRollbackOutcome.RolledBack)]
	[InlineData(NetTillerRollbackOutcome.RolledBack, true, true, ConfigPushOutcome.RolledBack, false, NetTillerRollbackOutcome.RolledBack)]
	[InlineData(NetTillerRollbackOutcome.Unknown, false, true, ConfigPushOutcome.Failed, true, NetTillerRollbackOutcome.Unknown)]
	[InlineData(NetTillerRollbackOutcome.Unknown, false, false, ConfigPushOutcome.Failed, true, NetTillerRollbackOutcome.Unknown)]
	[InlineData(NetTillerRollbackOutcome.Unknown, true, true, ConfigPushOutcome.Failed, true, NetTillerRollbackOutcome.Unknown)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false, false, ConfigPushOutcome.Failed, false, NetTillerRollbackOutcome.NotNeeded)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, true, false, ConfigPushOutcome.Failed, true, NetTillerRollbackOutcome.Unknown)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, true, true, ConfigPushOutcome.Failed, true, NetTillerRollbackOutcome.Unknown)]
	public void Apply_FaultedStep_ReadsTheRollbackInThreeStates(NetTillerRollbackOutcome rollback, bool partiallyApplied, bool rollbackAttempted, ConfigPushOutcome expectedOutcome, bool expectedPartiallyApplied, NetTillerRollbackOutcome expectedRollback)
	{
		// Arrange
		ConfigPushStepResult step = new(ConfigPushStepKind.Faulted, DeviceErrorCodes.TIMEOUT, RollbackAttempted: rollbackAttempted, PartiallyApplied: partiallyApplied, Rollback: rollback);

		// Act
		ConfigPushDecision decision = Advance(Plan(), ConfigPushPhase.Apply, step);

		// Assert
		Assert.True(decision.IsCompleted);
		Assert.Equal(expectedOutcome, decision.Outcome);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, decision.ErrorCode);
		Assert.Equal(expectedPartiallyApplied, decision.PartiallyApplied);
		Assert.Equal(expectedRollback, decision.Rollback);
		Assert.False(decision.ChangeApplied);
		Assert.Equal(rollbackAttempted || rollback == NetTillerRollbackOutcome.RolledBack, decision.RollbackAttempted);
	}

	/// <summary>
	/// Verifies how a rejected line is read in the three states of a rollback, with the worker's counts: the rollback outcome and the counts are two answers and the more cautious one wins. Unknown is partial whatever the
	/// counts say; "not needed" never clears what the counts say; a rollback in effect restores the device whatever the counts say; the legacy flag never overrules an unknown rollback.
	/// </summary>
	/// <param name="rollback">What the worker reports about the rollback.</param>
	/// <param name="rolledBackFlag">The legacy flag of the step.</param>
	/// <param name="linesSent">The lines the session wrote.</param>
	/// <param name="retained">The retained count, or <see langword="null"/>.</param>
	/// <param name="expectedOutcome">The expected outcome.</param>
	/// <param name="expectedPartiallyApplied">Whether the decision flags a partial change.</param>
	/// <param name="expectedRollback">What the decision says the device holds.</param>
	[Theory]
	[InlineData(NetTillerRollbackOutcome.RolledBack, false, 3, 0, ConfigPushOutcome.RolledBack, false, NetTillerRollbackOutcome.RolledBack)]
	[InlineData(NetTillerRollbackOutcome.RolledBack, false, 3, 2, ConfigPushOutcome.RolledBack, false, NetTillerRollbackOutcome.RolledBack)]
	[InlineData(NetTillerRollbackOutcome.RolledBack, true, 0, null, ConfigPushOutcome.RolledBack, false, NetTillerRollbackOutcome.RolledBack)]
	[InlineData(NetTillerRollbackOutcome.Unknown, false, 1, 0, ConfigPushOutcome.Failed, true, NetTillerRollbackOutcome.Unknown)]
	[InlineData(NetTillerRollbackOutcome.Unknown, false, 3, 0, ConfigPushOutcome.Failed, true, NetTillerRollbackOutcome.Unknown)]
	[InlineData(NetTillerRollbackOutcome.Unknown, true, 3, null, ConfigPushOutcome.Failed, true, NetTillerRollbackOutcome.Unknown)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false, 1, null, ConfigPushOutcome.Failed, false, NetTillerRollbackOutcome.NotNeeded)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false, 0, 0, ConfigPushOutcome.Failed, false, NetTillerRollbackOutcome.NotNeeded)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false, 3, 0, ConfigPushOutcome.Failed, false, NetTillerRollbackOutcome.NotNeeded)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false, 3, null, ConfigPushOutcome.Failed, true, NetTillerRollbackOutcome.Unknown)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false, 0, null, ConfigPushOutcome.Failed, true, NetTillerRollbackOutcome.Unknown)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false, 3, 2, ConfigPushOutcome.Failed, true, NetTillerRollbackOutcome.Unknown)]
	public void Apply_RejectedLine_ReadsTheRollbackInThreeStatesAndTheMostCautiousReadingWins(NetTillerRollbackOutcome rollback, bool rolledBackFlag, int linesSent, int? retained, ConfigPushOutcome expectedOutcome, bool expectedPartiallyApplied, NetTillerRollbackOutcome expectedRollback)
	{
		// Arrange
		ConfigPushStepResult step = new(ConfigPushStepKind.ApplyRejected, RolledBack: rolledBackFlag, LinesSent: linesSent, RetainedLineCount: retained, Rollback: rollback);

		// Act
		ConfigPushDecision decision = Advance(Plan(), ConfigPushPhase.Apply, step);

		// Assert
		Assert.True(decision.IsCompleted);
		Assert.Equal(expectedOutcome, decision.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, decision.ErrorCode);
		Assert.Equal(expectedPartiallyApplied, decision.PartiallyApplied);
		Assert.Equal(expectedRollback, decision.Rollback);
		Assert.False(decision.ChangeApplied);
	}

	/// <summary>
	/// Verifies that the legacy "rolled back" flag of a step never overrules an unknown rollback: a step that says both is a device that may hold part of the change.
	/// </summary>
	[Fact]
	public void Apply_RejectedLine_AnUnknownRollbackBeatsTheLegacyRolledBackFlag()
	{
		// Arrange
		ConfigPushStepResult step = new(ConfigPushStepKind.ApplyRejected, RollbackAttempted: true, RolledBack: true, LinesSent: 3, Rollback: NetTillerRollbackOutcome.Unknown);

		// Act
		ConfigPushDecision decision = Advance(Plan(), ConfigPushPhase.Apply, step);

		// Assert
		Assert.False(step.IsRolledBack);
		Assert.Equal(ConfigPushOutcome.Failed, decision.Outcome);
		Assert.True(decision.PartiallyApplied);
		Assert.True(decision.RollbackAttempted);
		Assert.Equal(NetTillerRollbackOutcome.Unknown, decision.Rollback);
	}

	/// <summary>
	/// Verifies what a completed decision says the device holds, for every outcome: only a rolled-back push is restored, a push that left the change or part of it (or whose commit was not confirmed) is unknown, and a push
	/// that did not touch the device, or proved it unchanged, needed no rollback.
	/// </summary>
	/// <param name="outcome">The outcome.</param>
	/// <param name="changeApplied">Whether the change is on the device.</param>
	/// <param name="partiallyApplied">Whether part of the change may be on the device.</param>
	/// <param name="expected">The expected rollback state.</param>
	[Theory]
	[InlineData(ConfigPushOutcome.RolledBack, false, false, NetTillerRollbackOutcome.RolledBack)]
	[InlineData(ConfigPushOutcome.Unknown, false, false, NetTillerRollbackOutcome.Unknown)]
	[InlineData(ConfigPushOutcome.Failed, true, false, NetTillerRollbackOutcome.Unknown)]
	[InlineData(ConfigPushOutcome.Failed, false, true, NetTillerRollbackOutcome.Unknown)]
	[InlineData(ConfigPushOutcome.Failed, false, false, NetTillerRollbackOutcome.NotNeeded)]
	[InlineData(ConfigPushOutcome.Applied, true, false, NetTillerRollbackOutcome.NotNeeded)]
	[InlineData(ConfigPushOutcome.AlreadyApplied, false, false, NetTillerRollbackOutcome.NotNeeded)]
	[InlineData(ConfigPushOutcome.NotApplied, false, false, NetTillerRollbackOutcome.NotNeeded)]
	public void Decision_Rollback_IsDerivedFromTheOutcomeAndWhatItLeftOnTheDevice(ConfigPushOutcome outcome, bool changeApplied, bool partiallyApplied, NetTillerRollbackOutcome expected)
	{
		// Arrange
		ConfigPushDecision decision = new(ConfigPushPhase.Completed, outcome, ChangeApplied: changeApplied, PartiallyApplied: partiallyApplied);

		// Act & Assert
		Assert.Equal(expected, decision.Rollback);
	}
	#endregion
}

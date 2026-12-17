// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

public sealed partial class ConfigPushPolicyTests
{
	#region Verify

	/// <summary>
	/// Verifies that a passing verification continues to the save, or ends as applied when the save is not wanted.
	/// </summary>
	[Fact]
	public void Verify_Success_SavesOrCompletes()
	{
		// Arrange
		ConfigPushDecision applied = new(ConfigPushPhase.Verify, ChangeApplied: true);

		// Act & Assert
		ConfigPushDecision toSave = Advance(Plan(save: true), ConfigPushPhase.Verify, Step("Succeeded"), applied);
		AssertNext(toSave, "Save");
		Assert.True(toSave.ChangeApplied);
		AssertCompleted(Advance(Plan(save: false), ConfigPushPhase.Verify, Step("Succeeded"), applied), "Applied", null, changeApplied: true, rollbackAttempted: false);
	}

	/// <summary>
	/// Verifies the waiting rule: a mismatch or a retriable fault waits for the schedule's delay, clamped to the time left, and stays in the verify step; a non-retriable fault or an exhausted timeout does not wait.
	/// </summary>
	[Theory]
	[InlineData("VerifyMismatch", null, 0, 0, 60, 5)]
	[InlineData("VerifyMismatch", null, 1, 5, 60, 10)]
	[InlineData("VerifyMismatch", null, 2, 15, 60, 20)]
	[InlineData("VerifyMismatch", null, 3, 35, 60, 25)]
	[InlineData("VerifyMismatch", null, 4, 60, 60, -1)]
	[InlineData("VerifyMismatch", null, 0, 0, 0, -1)]
	[InlineData("Faulted", DeviceErrorCodes.CONNECT_FAILED, 0, 0, 60, 5)]
	[InlineData("Faulted", DeviceErrorCodes.TIMEOUT, 1, 5, 60, 10)]
	[InlineData("Faulted", null, 0, 0, 60, 5)]
	[InlineData("Faulted", DeviceErrorCodes.COMMAND_REJECTED, 0, 0, 60, -1)]
	[InlineData("Faulted", DeviceErrorCodes.AUTH_FAILED, 0, 0, 60, -1)]
	[InlineData("Faulted", DeviceErrorCodes.UNSUPPORTED, 2, 15, 60, -1)]
	public void Verify_NotPassed_WaitsWhileTimeRemainsAndTheFaultIsRetriable(string kind, string? errorCode, int attempt, int elapsedSeconds, int timeoutSeconds, int expectedWaitSeconds)
	{
		// Arrange
		ConfigPushPlan plan = Plan(rollback: true, verifyTimeoutSeconds: timeoutSeconds);
		ConfigPushDecision applied = new(ConfigPushPhase.Verify, ChangeApplied: true);

		// Act
		ConfigPushDecision decision = Advance(plan, ConfigPushPhase.Verify, Step(kind, errorCode, attempt: attempt, elapsedSeconds: elapsedSeconds), applied);

		// Assert
		if (expectedWaitSeconds > 0)
		{
			AssertNext(decision, "Verify");
			Assert.Equal(TimeSpan.FromSeconds(expectedWaitSeconds), decision.Wait);
			Assert.True(decision.ChangeApplied);
		}
		else
		{
			AssertNext(decision, "Rollback");
			Assert.Equal(TimeSpan.Zero, decision.Wait);
		}
	}

	/// <summary>
	/// Verifies that the verification's own statement about the failure decides whether it is checked again: a failure the step calls retriable waits whatever its code, a failure it calls final
	/// stops the re-checking whatever its code, and one that says nothing is decided by its code.
	/// </summary>
	/// <param name="errorCode">The code of the failure.</param>
	/// <param name="isRetriable">What the result reports, or <see langword="null"/>.</param>
	/// <param name="expectedWait">Whether the step waits and checks again.</param>
	[Theory]
	[InlineData(DeviceErrorCodes.CONNECT_FAILED, true, true)]
	[InlineData(DeviceErrorCodes.CONNECT_FAILED, false, false)]
	[InlineData(DeviceErrorCodes.CONNECT_FAILED, null, true)]
	[InlineData(DeviceErrorCodes.COMMAND_REJECTED, true, true)]
	[InlineData(DeviceErrorCodes.COMMAND_REJECTED, false, false)]
	[InlineData(DeviceErrorCodes.COMMAND_REJECTED, null, false)]
	[InlineData(DeviceErrorCodes.AUTH_FAILED, null, false)]
	public void Verify_Faulted_FollowsWhatTheResultSaysAboutRetrying(string errorCode, bool? isRetriable, bool expectedWait)
	{
		// Arrange
		ConfigPushDecision applied = new(ConfigPushPhase.Verify, ChangeApplied: true);
		ConfigPushStepResult step = new(ConfigPushStepKind.Faulted, errorCode, IsRetriable: isRetriable);

		// Act
		ConfigPushDecision decision = Advance(Plan(rollback: true), ConfigPushPhase.Verify, step, applied);

		// Assert
		AssertNext(decision, expectedWait ? "Verify" : "Rollback");
		Assert.Equal(errorCode, decision.ErrorCode);
		Assert.Equal(expectedWait, decision.Wait > TimeSpan.Zero);
	}

	/// <summary>
	/// Verifies the reason carried into the rollback: a mismatch is a verification failure, a fault keeps its own code (or Unknown).
	/// </summary>
	[Theory]
	[InlineData("VerifyMismatch", null, DeviceErrorCodes.VERIFY_FAILED)]
	[InlineData("Faulted", DeviceErrorCodes.COMMAND_REJECTED, DeviceErrorCodes.COMMAND_REJECTED)]
	[InlineData("Faulted", DeviceErrorCodes.AUTH_FAILED, DeviceErrorCodes.AUTH_FAILED)]
	public void Verify_GivenUp_RollsBackWithTheReasonCode(string kind, string? errorCode, string expectedReason)
	{
		// Arrange
		ConfigPushDecision applied = new(ConfigPushPhase.Verify, ChangeApplied: true);

		// Act
		ConfigPushDecision decision = Advance(Plan(rollback: true, verifyTimeoutSeconds: 0), ConfigPushPhase.Verify, Step(kind, errorCode), applied);

		// Assert
		AssertNext(decision, "Rollback");
		Assert.Equal(expectedReason, decision.ErrorCode);
		Assert.True(decision.RollbackAttempted);
		Assert.True(decision.ChangeApplied);
	}

	/// <summary>
	/// Verifies that without rollback commands a verification that gave up ends as failed with the change still applied and no rollback attempted.
	/// </summary>
	[Fact]
	public void Verify_GivenUpWithoutRollbackCommands_FailsAndKeepsTheChange()
	{
		// Arrange
		ConfigPushDecision applied = new(ConfigPushPhase.Verify, ChangeApplied: true);

		// Act
		ConfigPushDecision decision = Advance(Plan(rollback: false, verifyTimeoutSeconds: 0), ConfigPushPhase.Verify, Step("VerifyMismatch"), applied);

		// Assert
		AssertCompleted(decision, "Failed", DeviceErrorCodes.VERIFY_FAILED, changeApplied: true, rollbackAttempted: false);
	}

	#endregion

	#region Rollback

	/// <summary>
	/// Verifies that a successful rollback ends as rolled back with the reason and no change applied, and that a failed rollback ends as failed with the change still applied.
	/// </summary>
	[Fact]
	public void Rollback_SuccessAndFault()
	{
		// Arrange
		ConfigPushDecision rollingBack = new(ConfigPushPhase.Rollback, ErrorCode: DeviceErrorCodes.VERIFY_FAILED, ChangeApplied: true, RollbackAttempted: true);

		// Act & Assert
		AssertCompleted(Advance(Plan(), ConfigPushPhase.Rollback, Step("Succeeded"), rollingBack), "RolledBack", DeviceErrorCodes.VERIFY_FAILED, changeApplied: false, rollbackAttempted: true);
		AssertCompleted(Advance(Plan(), ConfigPushPhase.Rollback, Step("Faulted", DeviceErrorCodes.CONFIG_REJECTED), rollingBack), "Failed", DeviceErrorCodes.VERIFY_FAILED, changeApplied: true, rollbackAttempted: true);
	}

	#endregion

	#region Save

	/// <summary>
	/// Verifies that a successful save ends as applied, and that a failed save ends as failed with the change applied but not saved.
	/// </summary>
	[Fact]
	public void Save_SuccessAndFault()
	{
		// Arrange
		ConfigPushDecision saving = new(ConfigPushPhase.Save, ChangeApplied: true);

		// Act & Assert
		AssertCompleted(Advance(Plan(), ConfigPushPhase.Save, Step("Succeeded"), saving), "Applied", null, changeApplied: true, rollbackAttempted: false);
		AssertCompleted(Advance(Plan(), ConfigPushPhase.Save, Step("Faulted", DeviceErrorCodes.TIMEOUT), saving), "Failed", DeviceErrorCodes.TIMEOUT, changeApplied: true, rollbackAttempted: false);
	}

	#endregion

	#region Completed

	/// <summary>
	/// Verifies that advancing a finished push is a programming error.
	/// </summary>
	[Fact]
	public void Advance_AfterCompletion_Throws()
	{
		// Arrange
		ConfigPushDecision completed = new(ConfigPushPhase.Completed, ConfigPushOutcome.Applied);

		// Act & Assert
		Assert.Throws<InvalidOperationException>(() => ConfigPushPolicy.Advance(Plan(), completed, Step("Succeeded")));
	}

	/// <summary>
	/// Verifies that a phase the policy does not know is refused the same way as a completed push, since no step follows it.
	/// </summary>
	[Fact]
	public void Advance_AnUndefinedPhase_Throws()
	{
		// Arrange
		ConfigPushDecision undefined = new((ConfigPushPhase)99);

		// Act & Assert
		Assert.Throws<InvalidOperationException>(() => ConfigPushPolicy.Advance(Plan(), undefined, Step("Succeeded")));
	}

	#endregion

	#region Whole paths

	private static (List<string> Phases, ConfigPushDecision Final, List<TimeSpan> Waits) Drive(ConfigPushPlan plan, Func<ConfigPushPhase, int, TimeSpan, ConfigPushStepResult> script)
	{
		List<string> phases = [];
		List<TimeSpan> waits = [];
		ConfigPushDecision decision = ConfigPushPolicy.Start(plan);
		TimeSpan verifyElapsed = TimeSpan.Zero;
		int verifyAttempt = 0;
		while (!decision.IsCompleted)
		{
			if (decision.Wait > TimeSpan.Zero)
			{
				waits.Add(decision.Wait);
				verifyElapsed += decision.Wait;
			}

			phases.Add(decision.Next.ToString());
			ConfigPushStepResult step = script(decision.Next, verifyAttempt, verifyElapsed);
			if (decision.Next == ConfigPushPhase.Verify)
			{
				verifyAttempt++;
			}

			decision = ConfigPushPolicy.Advance(plan, decision, step);
		}

		return (phases, decision, waits);
	}

	/// <summary>
	/// Verifies the happy path from the first step to the end.
	/// </summary>
	[Fact]
	public void Path_HappyPath_RunsEveryStepOnce()
	{
		// Act
		(List<string> phases, ConfigPushDecision final, List<TimeSpan> waits) = Drive(Plan(guard: true), static (_, attempt, elapsed) => new ConfigPushStepResult(ConfigPushStepKind.Succeeded, Attempt: attempt, Elapsed: elapsed));

		// Assert
		Assert.Equal(["Guard", "Backup", "Apply", "Verify", "Save"], phases);
		Assert.Empty(waits);
		AssertCompleted(final, "Applied", null, changeApplied: true, rollbackAttempted: false);
	}

	/// <summary>
	/// Verifies a verification that never passes: five checks whose waits add up to exactly the timeout, then a rollback.
	/// </summary>
	[Fact]
	public void Path_VerificationNeverPasses_WaitsExactlyTheTimeoutThenRollsBack()
	{
		// Act
		(List<string> phases, ConfigPushDecision final, List<TimeSpan> waits) = Drive(Plan(), static (phase, attempt, elapsed) => phase switch
		{
			ConfigPushPhase.Verify => new ConfigPushStepResult(ConfigPushStepKind.VerifyMismatch, Attempt: attempt, Elapsed: elapsed),
			_ => new ConfigPushStepResult(ConfigPushStepKind.Succeeded),
		});

		// Assert
		Assert.Equal(["Backup", "Apply", "Verify", "Verify", "Verify", "Verify", "Verify", "Rollback"], phases);
		Assert.Equal([5, 10, 20, 25], waits.Select(static wait => (int)wait.TotalSeconds));
		Assert.Equal(TimeSpan.FromSeconds(60), waits.Aggregate(TimeSpan.Zero, static (sum, wait) => sum + wait));
		AssertCompleted(final, "RolledBack", DeviceErrorCodes.VERIFY_FAILED, changeApplied: false, rollbackAttempted: true);
	}

	/// <summary>
	/// Verifies a verification that passes on the third check: two waits, then the save.
	/// </summary>
	[Fact]
	public void Path_VerificationPassesOnThirdCheck_WaitsTwiceThenSaves()
	{
		// Act
		(List<string> phases, ConfigPushDecision final, List<TimeSpan> waits) = Drive(Plan(), static (phase, attempt, elapsed) => phase == ConfigPushPhase.Verify && attempt < 2
			? new ConfigPushStepResult(ConfigPushStepKind.VerifyMismatch, Attempt: attempt, Elapsed: elapsed)
			: new ConfigPushStepResult(ConfigPushStepKind.Succeeded, Attempt: attempt, Elapsed: elapsed));

		// Assert
		Assert.Equal(["Backup", "Apply", "Verify", "Verify", "Verify", "Save"], phases);
		Assert.Equal([5, 10], waits.Select(static wait => (int)wait.TotalSeconds));
		AssertCompleted(final, "Applied", null, changeApplied: true, rollbackAttempted: false);
	}

	/// <summary>
	/// Verifies that a device that already has the change is left alone after a single guard check.
	/// </summary>
	[Fact]
	public void Path_GuardSkip_StopsAfterTheGuard()
	{
		// Act
		(List<string> phases, ConfigPushDecision final, _) = Drive(Plan(guard: true), static (_, _, _) => new ConfigPushStepResult(ConfigPushStepKind.GuardSkip));

		// Assert
		Assert.Equal(["Guard"], phases);
		AssertCompleted(final, "AlreadyApplied", null, changeApplied: false, rollbackAttempted: false);
	}

	#endregion
}

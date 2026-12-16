// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

public sealed partial class NetTillerFailureTests
{
	#region Rollback token

	/// <summary>
	/// Verifies the reason format with a rollback token: right after the code, before the message, and unchanged when nothing needs undoing; a rollback that was sent and did not succeed writes the failed token.
	/// </summary>
	/// <param name="rollback">What is left on the device.</param>
	/// <param name="attempted">Whether rollback lines were sent and did not succeed.</param>
	/// <param name="expected">The expected reason.</param>
	[Theory]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false, "[NT:Timeout] no prompt")]
	[InlineData(NetTillerRollbackOutcome.RolledBack, false, "[NT:Timeout] [NT:Rollback=RolledBack] no prompt")]
	[InlineData(NetTillerRollbackOutcome.Unknown, false, "[NT:Timeout] [NT:Rollback=Unknown] no prompt")]
	[InlineData(NetTillerRollbackOutcome.Unknown, true, "[NT:Timeout] [NT:Rollback=Failed] no prompt")]
	public void FormatReason_WithARollbackOutcome_PutsTheTokenRightAfterTheCode(NetTillerRollbackOutcome rollback, bool attempted, string expected)
	{
		// Act
		string reason = NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "no prompt", rollback, partiallyApplied: false, rollbackAttempted: attempted);

		// Assert
		Assert.Equal(expected, reason);
	}

	/// <summary>
	/// Verifies that an attempt flag has no effect on the outcomes that need none: a rollback in effect is an attempt by definition, and nothing is attempted when nothing needs undoing.
	/// </summary>
	/// <param name="rollback">What is left on the device.</param>
	/// <param name="expected">The expected reason.</param>
	[Theory]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, "[NT:Timeout] no prompt")]
	[InlineData(NetTillerRollbackOutcome.RolledBack, "[NT:Timeout] [NT:Rollback=RolledBack] no prompt")]
	public void FormatReason_WithAnAttemptFlagOnAnOutcomeThatNeedsNone_IgnoresIt(NetTillerRollbackOutcome rollback, string expected)
		=> Assert.Equal(expected, NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "no prompt", rollback, partiallyApplied: false, rollbackAttempted: true));

	/// <summary>
	/// Verifies that a reason without a message still gets its token, and that an undefined outcome is refused.
	/// </summary>
	[Fact]
	public void FormatReason_WithoutAMessageOrWithAnUndefinedOutcome_BehavesAsDocumented()
	{
		// Act & Assert
		Assert.Equal("[NT:Timeout] [NT:Rollback=Unknown]", NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, null, NetTillerRollbackOutcome.Unknown));
		Assert.Throws<ArgumentOutOfRangeException>(() => NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "x", (NetTillerRollbackOutcome)9));
		Assert.Throws<ArgumentException>(() => NetTillerFailure.FormatReason("Bad Code", "x", NetTillerRollbackOutcome.RolledBack));
	}

	/// <summary>
	/// Verifies that the token does not disturb the code: a reader that predates the token, and <see cref="NetTillerFailure.TryGetCode"/>, still find the code and the retry class.
	/// </summary>
	[Fact]
	public void TryGetCode_ReasonWithARollbackToken_StillFindsTheCode()
	{
		// Arrange
		StepFailureException failure = NetTillerFailure.Create(DeviceErrorCodes.CONFIG_REJECTED, "rejected", NetTillerRollbackOutcome.RolledBack, "System.Exception");

		// Act
		bool found = NetTillerFailure.TryGetCode(failure, out string? code);

		// Assert
		Assert.True(found);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, code);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.False(NetTillerFailure.TryParseReason("[NT:Rollback=RolledBack] only a token", out _));
		Assert.Equal("System.Exception", failure.FailureDetails!.ErrorType);
	}

	/// <summary>
	/// Verifies that the rollback outcome is read from every shape a failure takes: the message, the structured failure details with an inner failure, a step
	/// failure exception, an aggregate, and an inner exception.
	/// </summary>
	[Fact]
	public void GetRollbackOutcome_ReadsEveryShapeOfAFailure()
	{
		// Arrange
		string rolledBack = NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "x", NetTillerRollbackOutcome.RolledBack);
		string failed = NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "x", NetTillerRollbackOutcome.Unknown, partiallyApplied: false, rollbackAttempted: true);
		FailureDetails inner = new("System.Exception", failed, null, null, isNonRetriable: false);
		FailureDetails outer = new("System.Exception", "The step failed.", null, inner, isNonRetriable: false);

		// Act & Assert
		Assert.Equal(NetTillerRollbackOutcome.RolledBack, NetTillerFailure.GetRollbackOutcome(StepFailed(rolledBack)));
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(StepFailed("plain", outer)));
		Assert.Equal(NetTillerRollbackOutcome.RolledBack, NetTillerFailure.GetRollbackOutcome(new StepFailureException(rolledBack, (FailureDetails?)null)));
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(new AggregateException(new InvalidOperationException("no"), StepFailed(failed))));
		Assert.Equal(NetTillerRollbackOutcome.RolledBack, NetTillerFailure.GetRollbackOutcome(new InvalidOperationException("outer", StepFailed(rolledBack))));
	}

	/// <summary>
	/// Verifies that a failure without a token, a null exception, and a reason that quotes the token's words without its exact shape all read as nothing to undo, and that the cautious token wins when a reason
	/// carries several: failed over unknown over rolled back, so a reason is never read as a rollback in effect when it also says that one failed.
	/// </summary>
	[Fact]
	public void GetRollbackOutcome_WithoutAToken_IsNotNeeded_AndTheMostCautiousTokenWins()
	{
		// Act & Assert
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(null));
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(StepFailed("[NT:Timeout] no prompt")));
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(StepFailed("[NT:Timeout] Rollback=RolledBack without brackets")));
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(StepFailed("[NT:Timeout] [NT:Rollback=RolledBack] [NT:Rollback=Failed] both")));
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(StepFailed("[NT:Timeout] [NT:Rollback=RolledBack] [NT:Rollback=Unknown] both")));
	}

	/// <summary>
	/// Verifies that the token of the earlier contract version, which reported a successful rollback as <c>Applied</c>, is not recognized: such a reason reads as nothing to undo and as no attempt, never
	/// as a rollback in effect, so a history written under that version is not mistaken for one written under the current three-state contract.
	/// </summary>
	[Fact]
	public void GetRollbackOutcome_WithTheLegacyAppliedToken_IsNotRecognized()
	{
		// Arrange
		StepFailedException legacy = StepFailed("[NT:Timeout] [NT:Rollback=Applied] no prompt");

		// Act & Assert
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(legacy));
		Assert.False(NetTillerFailure.IsRollbackAttempted(legacy));
		Assert.True(NetTillerFailure.TryGetCode(legacy, out string? code));
		Assert.Equal(DeviceErrorCodes.TIMEOUT, code);
	}

	/// <summary>
	/// Verifies, for every shape of a failure, that an attempt is told from the other cases: a rollback in effect and one that was sent and failed are attempts, one that was never sent and a failure without a token are not.
	/// </summary>
	/// <param name="rollback">What is left on the device.</param>
	/// <param name="attempted">Whether rollback lines were sent and did not succeed.</param>
	/// <param name="expected">Whether the failure reads as an attempt.</param>
	[Theory]
	[InlineData(NetTillerRollbackOutcome.RolledBack, false, true)]
	[InlineData(NetTillerRollbackOutcome.Unknown, true, true)]
	[InlineData(NetTillerRollbackOutcome.Unknown, false, false)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false, false)]
	public void IsRollbackAttempted_SaysWhetherRollbackLinesWereSent(NetTillerRollbackOutcome rollback, bool attempted, bool expected)
	{
		// Arrange
		StepFailureException failure = NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "x", rollback, partiallyApplied: false, rollbackAttempted: attempted);

		// Act & Assert
		Assert.Equal(expected, NetTillerFailure.IsRollbackAttempted(failure));
		Assert.Equal(expected, NetTillerFailure.IsRollbackAttempted(StepFailed(failure.Message)));
		Assert.False(NetTillerFailure.IsRollbackAttempted(null));
	}

	/// <summary>
	/// Verifies that the rollback outcome of a failure is one of three states that tell the cases apart which two booleans could not, and that each survives the reason format. Nothing had been applied
	/// (<see cref="NetTillerRollbackOutcome.NotNeeded"/>), the rollback is in effect (<see cref="NetTillerRollbackOutcome.RolledBack"/>), and the device state could not be established
	/// (<see cref="NetTillerRollbackOutcome.Unknown"/>, whether a rollback was sent and failed or none was possible). The step layer fills the states from what the library reports; the same cases run through the
	/// steps in the step tests.
	/// </summary>
	/// <param name="rollback">The outcome written into the reason.</param>
	/// <param name="attempted">Whether rollback lines were sent.</param>
	[Theory]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false)]
	[InlineData(NetTillerRollbackOutcome.RolledBack, true)]
	[InlineData(NetTillerRollbackOutcome.Unknown, true)]
	[InlineData(NetTillerRollbackOutcome.Unknown, false)]
	public void RollbackOutcome_ThreeState_SurvivesTheReasonFormat(NetTillerRollbackOutcome rollback, bool attempted)
	{
		// Arrange
		StepFailureException failure = NetTillerFailure.Create(DeviceErrorCodes.CONFIG_REJECTED, "rejected", rollback, partiallyApplied: rollback == NetTillerRollbackOutcome.Unknown, rollbackAttempted: attempted);

		// Act
		NetTillerRollbackOutcome read = NetTillerFailure.GetRollbackOutcome(StepFailed(failure.Message));

		// Assert
		Assert.Equal(rollback, read);
		Assert.Equal(rollback == NetTillerRollbackOutcome.Unknown, NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, NetTillerFailure.TryGetCode(failure, out string? code) ? code : null);
	}

	#endregion

	#region Output limit code

	/// <summary>
	/// Verifies the additive code for a read that hit the worker's buffer limit: its PascalCase value, that it is a known code, that it is non-retriable,
	/// and that a reason that carries it is read back as such in every shape a failure takes.
	/// </summary>
	[Fact]
	public void OutputLimitExceeded_IsAKnownNonRetriableCode()
	{
		// Arrange
		StepFailureException failure = NetTillerFailure.Create(DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED, "The device sent more than 16777216 characters.");

		// Act
		bool found = NetTillerFailure.TryGetCode(failure, out string? code);

		// Assert
		Assert.Equal("OutputLimitExceeded", DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED);
		Assert.True(DeviceErrorCodes.IsKnown("OutputLimitExceeded"));
		Assert.True(found);
		Assert.Equal(DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED, code);
		Assert.True(NetTillerFailure.IsNonRetriableCode(code));
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.True(NetTillerFailure.IsNonRetriable(StepFailed("[NT:OutputLimitExceeded] flood")));
	}

	#endregion

	#region Partial token

	/// <summary>
	/// Verifies the reason format with the partial token: after the rollback token, before the message, and exactly the older formats when the flag is off.
	/// </summary>
	[Theory]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false, false, "[NT:Timeout] no prompt")]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, true, false, "[NT:Timeout] [NT:Partial=Yes] no prompt")]
	[InlineData(NetTillerRollbackOutcome.RolledBack, false, false, "[NT:Timeout] [NT:Rollback=RolledBack] no prompt")]
	[InlineData(NetTillerRollbackOutcome.RolledBack, true, false, "[NT:Timeout] [NT:Rollback=RolledBack] [NT:Partial=Yes] no prompt")]
	[InlineData(NetTillerRollbackOutcome.Unknown, true, true, "[NT:Timeout] [NT:Rollback=Failed] [NT:Partial=Yes] no prompt")]
	[InlineData(NetTillerRollbackOutcome.Unknown, true, false, "[NT:Timeout] [NT:Rollback=Unknown] [NT:Partial=Yes] no prompt")]
	public void FormatReason_WithThePartialFlag_PutsTheTokenAfterTheRollbackToken(NetTillerRollbackOutcome rollback, bool partiallyApplied, bool attempted, string expected)
	{
		// Act
		string reason = NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "no prompt", rollback, partiallyApplied, attempted);

		// Assert
		Assert.Equal(expected, reason);
		Assert.Equal(NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "no prompt", rollback), NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "no prompt", rollback, partiallyApplied: false));
	}

	/// <summary>
	/// Verifies that a reason that is only tokens, a null message, and the argument guards behave as documented.
	/// </summary>
	[Fact]
	public void FormatReason_WithThePartialFlagAndNoMessageOrABadArgument_BehavesAsDocumented()
	{
		// Act & Assert
		Assert.Equal("[NT:Timeout] [NT:Partial=Yes]", NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, null, NetTillerRollbackOutcome.NotNeeded, partiallyApplied: true));
		Assert.Throws<ArgumentOutOfRangeException>(() => NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "x", (NetTillerRollbackOutcome)9, partiallyApplied: true));
		Assert.Throws<ArgumentException>(() => NetTillerFailure.FormatReason("Bad Code", "x", NetTillerRollbackOutcome.RolledBack, partiallyApplied: true));
	}

	/// <summary>
	/// Verifies that the token does not disturb the code, the retry class, the rollback outcome, or the error type, and that a reader that predates it still finds them.
	/// </summary>
	[Fact]
	public void Create_WithThePartialFlag_KeepsTheCodeTheRollbackAndTheErrorType()
	{
		// Act
		StepFailureException failure = NetTillerFailure.Create(DeviceErrorCodes.CONFIG_REJECTED, "rejected", NetTillerRollbackOutcome.Unknown, partiallyApplied: true, rollbackAttempted: true, "System.Exception");

		// Assert
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, code);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Equal(NetTillerRollbackOutcome.Unknown, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.True(NetTillerFailure.IsRollbackAttempted(failure));
		Assert.True(NetTillerFailure.IsPartiallyApplied(failure));
		Assert.Equal("System.Exception", failure.FailureDetails!.ErrorType);
		Assert.False(NetTillerFailure.TryParseReason("[NT:Partial=Yes] only a token", out _));
		Assert.False(NetTillerFailure.IsPartiallyApplied(NetTillerFailure.Create(DeviceErrorCodes.CONFIG_REJECTED, "rejected", NetTillerRollbackOutcome.Unknown)));
	}

	/// <summary>
	/// Verifies that the flag is read from every shape a failure takes: the message, the structured failure details with an inner failure, a step failure
	/// exception, an aggregate, and an inner exception.
	/// </summary>
	[Fact]
	public void IsPartiallyApplied_ReadsEveryShapeOfAFailure()
	{
		// Arrange
		string partial = NetTillerFailure.FormatReason(DeviceErrorCodes.TIMEOUT, "x", NetTillerRollbackOutcome.Unknown, partiallyApplied: true, rollbackAttempted: true);
		FailureDetails inner = new("System.Exception", partial, null, null, isNonRetriable: false);
		FailureDetails outer = new("System.Exception", "The step failed.", null, inner, isNonRetriable: false);

		// Act & Assert
		Assert.True(NetTillerFailure.IsPartiallyApplied(StepFailed(partial)));
		Assert.True(NetTillerFailure.IsPartiallyApplied(StepFailed("plain", outer)));
		Assert.True(NetTillerFailure.IsPartiallyApplied(new StepFailureException(partial, (FailureDetails?)null)));
		Assert.True(NetTillerFailure.IsPartiallyApplied(new AggregateException(new InvalidOperationException("no"), StepFailed(partial))));
		Assert.True(NetTillerFailure.IsPartiallyApplied(new InvalidOperationException("outer", StepFailed(partial))));
	}

	/// <summary>
	/// Verifies that no token, a null exception, and a reason that quotes the token's words without its exact shape all read as not partial (the absence of
	/// the token is not a statement about the device).
	/// </summary>
	[Fact]
	public void IsPartiallyApplied_WithoutAToken_IsFalse()
	{
		// Act & Assert
		Assert.False(NetTillerFailure.IsPartiallyApplied(null));
		Assert.False(NetTillerFailure.IsPartiallyApplied(StepFailed("[NT:Timeout] no prompt")));
		Assert.False(NetTillerFailure.IsPartiallyApplied(StepFailed("[NT:Timeout] Partial=Yes without brackets")));
		Assert.False(NetTillerFailure.IsPartiallyApplied(new InvalidOperationException("[NT:Timeout] [NT:Rollback=Failed] rolled back")));
	}

	#endregion
}

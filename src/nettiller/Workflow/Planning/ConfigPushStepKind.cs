// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Classifies what happened when a step of a configuration push ran.
/// </summary>
internal enum ConfigPushStepKind
{
	/// <summary>The step ran and did what was asked.</summary>
	Succeeded = 0,

	/// <summary>The step's activity failed; the step result carries the error code.</summary>
	Faulted = 1,

	/// <summary>The guard found the change already in place (at the guard step or inside the applying session).</summary>
	GuardSkip = 2,

	/// <summary>The guard's precondition was not met.</summary>
	GuardRejected = 3,

	/// <summary>The device rejected a configuration line while applying it.</summary>
	ApplyRejected = 4,

	/// <summary>The verification commands ran but the output did not satisfy the patterns.</summary>
	VerifyMismatch = 5,

	/// <summary>The commit of the applying or rollback activity ended with <c>CommitOutcomeUnknown</c>: it may or may not have taken effect.</summary>
	CommitUnknown = 6,

	/// <summary>A reconcile read showed the post-change state: the configuration differs from the one before the change (or there was none to compare) and the verification passed.</summary>
	StateApplied = 7,

	/// <summary>A reconcile read showed the configuration equal to the one read before the change.</summary>
	StateUnchanged = 8,

	/// <summary>A reconcile read showed a configuration that is not the one before the change, but the verification did not pass (or there is no verification to prove the change with).</summary>
	StateUnproven = 9,

	/// <summary>A reconcile read failed, so the state of the device is not known.</summary>
	StateUnreadable = 10,

	/// <summary>
	/// The applying session's guard found the change already in place, and the guard step before it could not decide because its output was cut, so the
	/// session's answer, made on the whole output, is taken as the guard's: the push ends as <see cref="ConfigPushOutcome.AlreadyApplied"/>, with no verification and no save.
	/// </summary>
	/// <remarks>
	/// The answer cannot tell a change that was present before the push from one that an earlier delivery of the same activity applied; the trade-off is described
	/// on <see cref="ConfigPushOutcome.AlreadyApplied"/>. A skip after a guard step that decided is <see cref="GuardSkip"/> and continues like a success instead.
	/// </remarks>
	GuardSkipAfterUndecidedGuard = 11,
}

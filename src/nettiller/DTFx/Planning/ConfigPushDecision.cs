// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Planning;

/// <summary>
/// Tells the orchestration what to do next in a configuration push.
/// </summary>
/// <param name="Next">The step to run next (after <paramref name="Wait"/>), or <see cref="ConfigPushPhase.Completed"/> when the push is finished.</param>
/// <param name="Outcome">The final outcome; set only when <paramref name="Next"/> is <see cref="ConfigPushPhase.Completed"/>.</param>
/// <param name="ErrorCode">
/// The <see cref="DeviceErrorCodes"/> value explaining a failed or rolled-back outcome. On a decision to run
/// <see cref="ConfigPushPhase.Rollback"/> it is the reason for the rollback.
/// </param>
/// <param name="Wait">A durable wait to perform before running <paramref name="Next"/>; <see cref="TimeSpan.Zero"/> for none.</param>
/// <param name="ChangeApplied">Whether the change is in the device's running configuration and was not rolled back.</param>
/// <param name="RollbackAttempted">Whether rollback commands ran, in the applying session or afterwards.</param>
/// <param name="SaveUnsupported">Whether a requested save was unsupported by the device type and accepted as such; set only on an applied outcome.</param>
/// <param name="PartiallyApplied">
/// Whether the device may hold part of the change without <paramref name="ChangeApplied"/>: a line was rejected after earlier lines were
/// sent and no rollback was confirmed. Set only on a completed decision.
/// </param>
internal readonly record struct ConfigPushDecision(
	ConfigPushPhase Next,
	ConfigPushOutcome? Outcome = null,
	string? ErrorCode = null,
	TimeSpan Wait = default,
	bool ChangeApplied = false,
	bool RollbackAttempted = false,
	bool SaveUnsupported = false,
	bool PartiallyApplied = false)
{
	/// <summary>
	/// Gets whether the push is finished.
	/// </summary>
	/// <value><see langword="true"/> when <see cref="Next"/> is <see cref="ConfigPushPhase.Completed"/>.</value>
	public bool IsCompleted => Next == ConfigPushPhase.Completed;

	/// <summary>
	/// Gets what the push left on the device, in the three states of a rollback: the answer to "is the device in the state it was in before the change?".
	/// </summary>
	/// <value>
	/// <see cref="NetTillerRollbackOutcome.RolledBack"/> for <see cref="ConfigPushOutcome.RolledBack"/>; <see cref="NetTillerRollbackOutcome.Unknown"/> for <see cref="ConfigPushOutcome.Unknown"/> and for a
	/// <see cref="ConfigPushOutcome.Failed"/> push that left the change, or part of it, on the device (<see cref="ChangeApplied"/> or <see cref="PartiallyApplied"/>); <see cref="NetTillerRollbackOutcome.NotNeeded"/>
	/// otherwise, including a push that succeeded, one that never touched the device, and one that proved the device unchanged (<see cref="ConfigPushOutcome.NotApplied"/>). Meaningful only when the decision is
	/// completed.
	/// </value>
	/// <remarks>
	/// <see cref="NetTillerRollbackOutcome.Unknown"/> is a failed and uncertain end, never a success: the orchestration reports it as <see cref="ConfigPushOutcome.Failed"/> with
	/// <see cref="PartiallyApplied"/> or <see cref="ChangeApplied"/> (or <see cref="ConfigPushOutcome.Unknown"/> after a commit that was not confirmed) and tells the operator that the device may not be in its pre-change state.
	/// </remarks>
	public NetTillerRollbackOutcome Rollback => Outcome switch
	{
		ConfigPushOutcome.RolledBack => NetTillerRollbackOutcome.RolledBack,
		ConfigPushOutcome.Unknown => NetTillerRollbackOutcome.Unknown,
		ConfigPushOutcome.Failed when PartiallyApplied || ChangeApplied => NetTillerRollbackOutcome.Unknown,
		_ => NetTillerRollbackOutcome.NotNeeded,
	};
}

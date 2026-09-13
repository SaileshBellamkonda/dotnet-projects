// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Planning;

/// <summary>
/// Reports what happened when a step of a configuration push ran.
/// </summary>
/// <param name="Kind">The classification of the step's result.</param>
/// <param name="ErrorCode">The <see cref="DeviceErrorCodes"/> value of a <see cref="ConfigPushStepKind.Faulted"/> step.</param>
/// <param name="RollbackAttempted">
/// For an <see cref="ConfigPushStepKind.ApplyRejected"/> or an apply <see cref="ConfigPushStepKind.Faulted"/> step: whether the applying
/// session ran rollback commands (the failure of a faulted activity reports it, see <see cref="NetTillerFailure.IsRollbackAttempted"/>).
/// </param>
/// <param name="RolledBack">
/// For an <see cref="ConfigPushStepKind.ApplyRejected"/> step: whether the applying session's rollback succeeded. It is the same fact as <paramref name="Rollback"/> being
/// <see cref="NetTillerRollbackOutcome.RolledBack"/>, kept so that a step can be described with either (see <see cref="IsRolledBack"/>).
/// </param>
/// <param name="Attempt">For a verify step: the zero-based index of the check that just ran.</param>
/// <param name="Elapsed">For a verify step: the time since the first check started.</param>
/// <param name="LinesSent">
/// For an <see cref="ConfigPushStepKind.ApplyRejected"/> step: how many configuration lines the applying session wrote, the rejected one
/// included (<see cref="DeviceConfigResultV2.LinesSent"/>); <c>0</c> when unknown.
/// </param>
/// <param name="PartiallyApplied">
/// For an apply <see cref="ConfigPushStepKind.Faulted"/> step: whether the failure reports that the device may hold part of the change (lines were
/// accepted, the device still holds them, and no rollback is confirmed; see <see cref="NetTillerFailure.IsPartiallyApplied"/>).
/// </param>
/// <param name="RetainedLineCount">
/// For an <see cref="ConfigPushStepKind.ApplyRejected"/> step: how many of the leading lines the device still holds, when the worker reports it
/// (<see cref="DeviceConfigResultV2.RetainedLineCount"/>: a discarded candidate, an aborted FortiOS block, a private candidate that is discarded when the session ends); <see langword="null"/> when it does not, and <paramref name="LinesSent"/> is read instead.
/// </param>
/// <param name="Rollback">
/// For an <see cref="ConfigPushStepKind.ApplyRejected"/> or an apply <see cref="ConfigPushStepKind.Faulted"/> step: what the applying session left on the device, in three states
/// (<see cref="DeviceConfigResultV2.Rollback"/> of a returned rejection, <see cref="NetTillerFailure.GetRollbackOutcome"/> of a raised failure). The most cautious reading wins: <see cref="NetTillerRollbackOutcome.NotNeeded"/>
/// never clears what <paramref name="PartiallyApplied"/> or the line counts say, and <see cref="NetTillerRollbackOutcome.Unknown"/> is a device that may hold part of the change whatever the counts say.
/// </param>
/// <param name="IsRetriable">
/// For a <see cref="ConfigPushStepKind.Faulted"/> step: whether repeating the step can succeed, as the V2 result of the activity says (<see cref="DeviceCommandResultV2.IsRetriable"/> with its
/// <see cref="DeviceCommandResultV2.FailureKind"/>) or as the code of its failure does; <see langword="null"/> to decide from <paramref name="ErrorCode"/> alone.
/// </param>
internal readonly record struct ConfigPushStepResult(
	ConfigPushStepKind Kind,
	string? ErrorCode = null,
	bool RollbackAttempted = false,
	bool RolledBack = false,
	int Attempt = 0,
	TimeSpan Elapsed = default,
	int LinesSent = 0,
	bool PartiallyApplied = false,
	int? RetainedLineCount = null,
	NetTillerRollbackOutcome Rollback = NetTillerRollbackOutcome.NotNeeded,
	bool? IsRetriable = null)
{
	/// <summary>
	/// Gets whether the applying session's rollback is in effect.
	/// </summary>
	/// <value>
	/// <see langword="true"/> when <see cref="Rollback"/> is <see cref="NetTillerRollbackOutcome.RolledBack"/>, or <see cref="RolledBack"/> is set and <see cref="Rollback"/> does not say that the device may hold part of the
	/// change (<see cref="NetTillerRollbackOutcome.Unknown"/>), which wins as the more cautious reading.
	/// </value>
	public bool IsRolledBack => Rollback == NetTillerRollbackOutcome.RolledBack || (RolledBack && Rollback != NetTillerRollbackOutcome.Unknown);

	/// <summary>
	/// Gets whether the step is a failure that a repeat can fix.
	/// </summary>
	/// <value>
	/// <see cref="IsRetriable"/> when the activity said so; otherwise whether <see cref="ErrorCode"/> is not one that a retry cannot fix (<see cref="NetTillerFailure.IsNonRetriableCode"/>), the rule of the
	/// retrying clients.
	/// </value>
	public bool CanBeRepeated => IsRetriable ?? !NetTillerFailure.IsNonRetriableCode(ErrorCode);
}

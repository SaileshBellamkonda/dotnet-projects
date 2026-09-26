// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Says what is left on a device after a configuration step failed, and whether its in-session rollback put the device back: the three-state outcome of a rollback.
/// </summary>
/// <remarks>
/// <para>
/// A configuration step that fails while its lines are being sent (a read timeout, a lost prompt, a connection that closed) raises a failure instead of returning a result, and the engine delivers
/// only the failure's reason to the workflow. The step therefore writes the outcome into the reason as a token right after the <c>[NT:Code]</c> prefix (see
/// <see cref="NetTillerFailure.FormatReason(string, string?, NetTillerRollbackOutcome, bool, bool)"/>), and <see cref="NetTillerFailure.GetRollbackOutcome"/> reads it back. A rejected push that is returned as
/// a result carries the same value in <see cref="DeviceConfigResultV2.Rollback"/>.
/// </para>
/// <para>
/// The three values answer one question, "is the device in the state it was in before the change?", and none of them hides a fourth meaning: <see cref="NotNeeded"/> says yes because the change never
/// reached the device, <see cref="RolledBack"/> says yes because the inverse lines put it back, and <see cref="Unknown"/> says that the device may hold part of the change and nothing confirmed
/// otherwise. Whether rollback lines were sent at all is a separate fact (<see cref="DeviceConfigResultV2.RollbackAttempted"/>, <see cref="NetTillerFailure.IsRollbackAttempted"/>): a rollback that
/// was sent and failed and a rollback that was never requested are both <see cref="Unknown"/>, because in both the device state could not be established.
/// </para>
/// <para>
/// The outcome is derived from what the library reports (how many lines the device accepted and still holds, whether the commit was confirmed, the impact of the failure on the device), never from
/// message text. A reason without the token reports <see cref="NotNeeded"/>: the step made no claim, which is what a failure before anything was sent looks like. The token texts are
/// <c>[NT:Rollback=RolledBack]</c>, <c>[NT:Rollback=Unknown]</c> and <c>[NT:Rollback=Failed]</c> (an attempt that did not succeed, read as <see cref="Unknown"/>); the token of an earlier contract version
/// that reported a successful rollback is not read, so a reason that carries only that token reads as <see cref="NotNeeded"/>.
/// </para>
/// </remarks>
/// <seealso cref="NetTillerFailure"/>
public enum NetTillerRollbackOutcome
{
	/// <summary>Nothing had been applied, so there was nothing to undo: no configuration line was accepted (a failure before the first line, a rejected first line), the device is known to hold none of the lines it accepted (a candidate that was discarded), or the push did not fail.</summary>
	NotNeeded = 0,

	/// <summary>The rollback lines were sent and the device accepted them, and they are in effect.</summary>
	RolledBack = 1,

	/// <summary>
	/// The device state could not be established, so it may hold part of the change: the rollback was sent but did not succeed (the device rejected it, the read failed, the step timed out, or it reached only a candidate
	/// configuration that was not committed), or it could not run (the connection was lost, the driver could not tell what the device holds), or none was requested and accepted lines remain.
	/// </summary>
	Unknown = 2,
}

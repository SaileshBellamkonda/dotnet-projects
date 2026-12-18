// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents the result of a configuration push.
/// </summary>
/// <param name="Applied"><see langword="true"/> if the configuration lines were sent and the device did not reject them.</param>
/// <param name="Skipped"><see langword="true"/> if the guard found the device already in the desired state, so nothing was sent.</param>
/// <param name="ErrorDetected"><see langword="true"/> if the device rejected part of the configuration.</param>
/// <param name="ErrorLine">The configuration line that was rejected, or <see langword="null"/> if unknown or no error was detected.</param>
/// <param name="Output">The device output, or <see langword="null"/> if suppressed by the request's options.</param>
/// <param name="OutputTruncated"><see langword="true"/> if <see cref="Output"/> was truncated to the configured maximum length.</param>
/// <param name="Saved"><see langword="true"/> if the configuration was saved to persistent storage.</param>
/// <param name="Committed"><see langword="true"/> if the candidate configuration was committed.</param>
/// <param name="RolledBack"><see langword="true"/> if rollback commands were sent after a failure and the device accepted them; it is <see cref="Rollback"/> being <see cref="NetTillerRollbackOutcome.RolledBack"/>.</param>
/// <param name="RollbackError">A short diagnostic message if rollback commands were sent after a failure but did not succeed, or <see langword="null"/>.</param>
/// <param name="Duration">The wall-clock time the push took.</param>
/// <remarks>
/// When <see cref="DeviceConfigOptions.OnErrorRaiseException"/> is set, a rejected push raises instead of returning a
/// result with <see cref="ErrorDetected"/> set. Output has been scrubbed of the worker's configured secrets.
/// </remarks>
/// <seealso cref="DeviceConfigRequestV2"/>
public sealed record DeviceConfigResultV2(
	bool Applied,
	bool Skipped = false,
	bool ErrorDetected = false,
	string? ErrorLine = null,
	string? Output = null,
	bool OutputTruncated = false,
	bool Saved = false,
	bool Committed = false,
	bool RolledBack = false,
	string? RollbackError = null,
	TimeSpan Duration = default
	) : BaseResult
{
	/// <summary>
	/// Gets or sets whether rollback commands were sent after a failure, whatever their outcome.
	/// </summary>
	/// <value>
	/// <see langword="true"/> when the applying session ran the request's rollback commands; then <see cref="RolledBack"/> and
	/// <see cref="RollbackError"/> say how they ended. <see langword="false"/> when there was no rollback, or none was needed, or none
	/// was run because no configuration line had been sent when the failure happened, or because the device is known to hold none of the lines it accepted
	/// (<see cref="RetainedLineCount"/> of <c>0</c>): there is nothing to undo, and inverse lines would act on configuration the change never touched, so none are
	/// sent, and <see cref="RolledBack"/> and <see cref="RollbackError"/> stay at their defaults. Also <see langword="false"/> on a shared candidate (Junos, PAN-OS) when a push that commits fails before any commit of it is known to have succeeded
	/// and no discard of its lines is confirmed (a read timeout, a lost prompt, a closed connection, a refusal of the write gate, an automatic rollback that did not apply to the send, or a discard that was not
	/// confirmed): the inverse lines are not sent, the lines may stay pending in the candidate, and <see cref="Rollback"/> is <see cref="NetTillerRollbackOutcome.Unknown"/>.
	/// </value>
	/// <remarks>Added to the contract after its first release; a worker that predates it leaves it <see langword="false"/>.</remarks>
	public bool RollbackAttempted { get; init; }

	/// <summary>
	/// Gets or sets what is left on the device after the push, in three states.
	/// </summary>
	/// <value>
	/// <see cref="NetTillerRollbackOutcome.NotNeeded"/> when nothing had been applied (the push succeeded, no line was accepted, or the device is known to hold none of the lines it accepted),
	/// <see cref="NetTillerRollbackOutcome.RolledBack"/> when the rollback lines were sent and are in effect, and <see cref="NetTillerRollbackOutcome.Unknown"/> when the device may hold part of the change: the rollback
	/// was sent and did not succeed (see <see cref="RollbackError"/>), it could not run, or none was requested and accepted lines remain.
	/// </value>
	/// <remarks>
	/// This is the answer to "is the device in the state it was in before the push?". <see cref="RolledBack"/> is <see langword="true"/> exactly when this is <see cref="NetTillerRollbackOutcome.RolledBack"/>,
	/// and <see cref="RollbackAttempted"/> says whether rollback lines were sent, which <see cref="NetTillerRollbackOutcome.Unknown"/> alone does not. A failure that is raised instead of returned reports the same
	/// value in its reason (see <see cref="NetTillerFailure.GetRollbackOutcome"/>).
	/// </remarks>
	public NetTillerRollbackOutcome Rollback { get; init; }

	/// <summary>
	/// Gets or sets the category of the rejection that <see cref="ErrorDetected"/> reports.
	/// </summary>
	/// <value><see cref="DeviceFailureKind.ConfigRejected"/> when <see cref="ErrorDetected"/> is <see langword="true"/>; otherwise <see langword="null"/>.</value>
	public DeviceFailureKind? FailureKind { get; init; }

	/// <summary>
	/// Gets or sets whether repeating the push can succeed, when <see cref="ErrorDetected"/> is <see langword="true"/>.
	/// </summary>
	/// <value><see langword="false"/> when a line was rejected (the same line is rejected again); <see langword="null"/> when nothing was rejected. Check <see cref="Rollback"/> before repeating a push that changed the device.</value>
	public bool? IsRetriable { get; init; }

	/// <summary>
	/// Gets or sets how many configuration lines the session wrote to the device before the send ended.
	/// </summary>
	/// <value>
	/// A count. The rejected line counts (the device received it); entering or leaving configuration mode, the commit, and the save do
	/// not. <c>0</c> when the worker did not report it (a worker that predates this member), when no line was sent, or when the worker cannot say what
	/// the count means: a commit or a save that the device refused after the only line of the change was accepted would read as <c>1</c>, which is how a
	/// rejected first line reads, so it is reported as <c>0</c> (unknown).
	/// </value>
	/// <remarks>
	/// It is the number of lines the session <em>wrote</em>, not of lines the device still holds. An orchestration reads it to tell a rejection of the first line
	/// (a count of <c>1</c>), after which the device holds none of the change, from a rejection later on, after which earlier lines may be on the device (live, or
	/// staged in the candidate configuration on a platform with a commit model); <see cref="RetainedLineCount"/> is the exact answer when the worker reports it (a
	/// worker that predates it does not, and this count is then all there is). It is only a count; it says nothing about which lines the device accepted. The worker also
	/// uses it, without the orchestration: the in-session rollback runs only when the device accepted a line, which is this count less the rejected line.
	/// A commit that the device refused after the only line of the change was accepted reports <c>0</c> here; where the worker also reports <see cref="RetainedLineCount"/>
	/// (a private candidate that is discarded on exit), that count is what is read, and this one is only informational.
	/// </remarks>
	public int LinesSent { get; init; }

	/// <summary>
	/// Gets or sets how many of the leading configuration lines the device still holds after a rejected line, when the worker knows.
	/// </summary>
	/// <value>
	/// A count from <c>0</c> to <see cref="LinesSent"/> less one, reported only for a rejected line (<see cref="ErrorDetected"/>) when the worker could establish it, and
	/// <c>0</c> also for a commit that the device refused, on a platform with a private candidate or after a confirmed discard of a shared one (see the remarks), otherwise
	/// <see langword="null"/>: for a push that was not rejected, for a rejection that came from the commit or the save in any other case, for a worker that predates this member, and
	/// whenever what the device holds is not known, so <see langword="null"/> is never read as <c>0</c>. After a discard of the candidate that could not be confirmed it is the number of lines
	/// that came before the rejected one (they may still be pending).
	/// </value>
	/// <remarks>
	/// <para>
	/// <c>0</c> says that the device holds none of the lines that came before the rejected one, although some were accepted: the worker discarded the candidate configuration and
	/// confirmed it (<see cref="DeviceConfigOptions.DiscardCandidateOnError"/> or the automatic rollback, Junos and PAN-OS), or the platform dropped an open block (FortiOS leaves a <c>config</c> block with
	/// <c>abort</c>, which discards the lines of the block). A positive count is the number of lines that came before the outermost block that was still open (FortiOS) or before the rejected
	/// line. The worker sends no inverse-line rollback after a rejection with <c>0</c> (<see cref="RollbackAttempted"/> is <see langword="false"/>), because the inverse lines would act on
	/// configuration the change never touched.
	/// </para>
	/// <para>
	/// On the platforms whose private candidate is discarded when the session leaves configuration mode (IOS-XR, VyOS, Huawei VRPv8, Nokia SR Linux) the earlier lines were accepted
	/// into a candidate that no longer exists, so the worker reports <c>0</c> after a rejected line and after a refused commit, and sends no inverse lines (<see cref="RollbackAttempted"/> is
	/// <see langword="false"/>). The exception is a push that has a commit line of its own among the lines written (the rejected line included): a commit makes the lines before it live,
	/// so the worker keeps the conservative reading there (no count is reported, <see cref="LinesSent"/> is read, and the rollback runs without a commit). The zero is inferred from what the
	/// platform does with an uncommitted candidate, not confirmed against the device the way a discard on Junos or PAN-OS is.
	/// </para>
	/// </remarks>
	public int? RetainedLineCount { get; init; }
}

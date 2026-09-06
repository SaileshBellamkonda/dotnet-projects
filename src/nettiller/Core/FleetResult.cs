// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The result of one target of a <see cref="FleetRunner"/> run.
/// </summary>
/// <typeparam name="T">The type the operation returns.</typeparam>
/// <remarks>
/// <para>
/// A run reports every target, whatever happened to it: a failure, a timeout, a cancellation and a target that was never started are results, not exceptions. <see cref="FleetRunner.RunAsync{T}"/> returns the results in the order
/// of the targets; <see cref="FleetRunner.RunStreamingAsync{T}"/> yields them in the order the targets ended, and <see cref="Index"/> says which target a result belongs to.
/// </para>
/// <para>
/// <see cref="Value"/> is set only for <see cref="FleetOutcome.Succeeded"/>, and <see cref="Error"/> only for <see cref="FleetOutcome.Failed"/> and <see cref="FleetOutcome.TimedOut"/>. The times come from the clock of the
/// runner, and are not set for a target that was never started.
/// </para>
/// <para>
/// A <see cref="FleetOutcome.Cancelled"/> result that has a <see cref="StartedAt"/> is not a promise that nothing happened on the device: the operation was running, or was cut short by the cancellation, and may have changed the
/// device. A caller that runs operations which change devices treats such a target as unknown and checks the device.
/// </para>
/// <para>
/// A cancellation that arrives after the operation of a target returned, while its call is still ending, does not turn the target into <see cref="FleetOutcome.Cancelled"/>: the run reports it at once as <see cref="FleetOutcome.Succeeded"/> with
/// the value the operation returned, and sets <see cref="CloseCancelled"/>. The flag covers everything between the return of the operation and the end of its call, that is the close of the session and the steps the client takes after the operation, not
/// the close alone. The run does not wait for those steps: they go on in the background, bounded by <see cref="NetTillerOptions.SessionCloseTimeout"/> for the close, and how they end is not reported. A close that fails after the cancellation is read
/// and dropped, so the flag says that the close was not awaited, never that it failed or that it succeeded. The <see cref="Duration"/> of such a target ends at the cancellation, not at the return of the operation.
/// </para>
/// <para>
/// Two neighbouring cases come out differently. A target whose call ended well, and whose result the worker had not recorded yet when the cancellation arrived (nothing was left to close), is reported as
/// <see cref="FleetOutcome.Succeeded"/> with the value the call returned and without the flag. A target whose call ended badly at that moment (the operation threw, a step after it failed, or the call was cut short) is reported as
/// <see cref="FleetOutcome.Cancelled"/> with no value and no error, even when its operation had returned before, because the call did not deliver that value. When the steps after the operation observe the token of the run, which of the
/// three a target is reported as depends on whether its call ended before the run reported it, so the same cancellation can report such targets either way.
/// </para>
/// <para>
/// What the flagged result does not say: <see cref="Value"/> is what the operation returned, as the run saw it. A host filter of the client (<see cref="INetTillerOperationFilter"/>) can replace the value after the operation returned,
/// can fail after the cancellation, and can run the operation again; the run reports none of that, so the value of a flagged target is not a promise of what the call would have returned, and a failure after the cancellation is never reported.
/// </para>
/// </remarks>
public sealed record FleetResult<T>
{
	/// <summary>Gets the position of the target in the list the run was given.</summary>
	/// <value>An index from 0.</value>
	public required int Index { get; init; }

	/// <summary>Gets the target this result is for.</summary>
	/// <value>The target as it was passed to the run.</value>
	public required DeviceTarget Target { get; init; }

	/// <summary>Gets how the target ended.</summary>
	/// <value>One of the <see cref="FleetOutcome"/> values.</value>
	public required FleetOutcome Outcome { get; init; }

	/// <summary>Gets what the operation returned.</summary>
	/// <value>The value of the operation when <see cref="Outcome"/> is <see cref="FleetOutcome.Succeeded"/>, including a target whose run was cancelled while its call was ending (<see cref="CloseCancelled"/>); the default value of <typeparamref name="T"/> otherwise.</value>
	public T? Value { get; init; }

	/// <summary>Gets why the target failed.</summary>
	/// <value>The exception of a call that failed (<see cref="FleetOutcome.Failed"/>), or a <see cref="TimeoutException"/> for <see cref="FleetOutcome.TimedOut"/>; <see langword="null"/> for every other outcome.</value>
	public Exception? Error { get; init; }

	/// <summary>Gets when the call for the target was started.</summary>
	/// <value>The time on the clock of the runner, or <see langword="null"/> when the target was never started (<see cref="FleetOutcome.Skipped"/>, or a <see cref="FleetOutcome.Cancelled"/> target the run had not reached).</value>
	public DateTimeOffset? StartedAt { get; init; }

	/// <summary>Gets how long the call for the target took.</summary>
	/// <value>The time from the start of the call to the result, or <see cref="TimeSpan.Zero"/> when the target was never started. For a target whose call was still running or ending when the run was cancelled (<see cref="CloseCancelled"/> included), the time up to the cancellation.</value>
	public TimeSpan Duration { get; init; }

	/// <summary>Gets whether the run was cancelled after the operation of the target returned and before its call ended.</summary>
	/// <value><see langword="true"/> only for a <see cref="FleetOutcome.Succeeded"/> result that the cancellation reported
	/// while the call was still ending (the session closing, and the steps the client takes after the operation), with the
	/// value the operation returned; <see langword="false"/> for every other result, including a target whose call ended
	/// before the cancellation. The name is shorter than what happens: the close is abandoned, not cancelled. The run stops
	/// waiting for it, and it goes on in the background, bounded by <see cref="NetTillerOptions.SessionCloseTimeout"/>. A
	/// close that fails after the cancellation is never reported, so the flag says that the close was not awaited, not how
	/// it ended. See the remarks of <see cref="FleetResult{T}"/>.</value>
	public bool CloseCancelled { get; init; }

	/// <summary>Gets whether the operation ran to the end on the target.</summary>
	/// <value><see langword="true"/> when <see cref="Outcome"/> is <see cref="FleetOutcome.Succeeded"/>.</value>
	public bool Succeeded => Outcome == FleetOutcome.Succeeded;
}

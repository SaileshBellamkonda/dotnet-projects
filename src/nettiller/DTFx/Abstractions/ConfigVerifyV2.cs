// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Describes how a configuration push proves that the change took effect.
/// </summary>
/// <param name="Commands">The read-only commands whose output is checked, run in one device session.</param>
/// <param name="ExpectPatterns">
/// Regular expressions that must each match the combined output of <paramref name="Commands"/>. Verification passes
/// only when every pattern matches. An entry must not be <see langword="null"/> (an empty one matches any output): a
/// <see langword="null"/> entry fails the orchestration before anything is scheduled, because it could never match and would
/// roll back a change that is in effect.
/// </param>
/// <remarks>
/// <para>
/// A device often needs time to converge after a change (a routing adjacency, a service restart), so a failed check is
/// repeated after a durable timer, with growing delays and no jitter, until <see cref="Timeout"/> passes. The change is
/// then rolled back when rollback commands were supplied.
/// </para>
/// <para>
/// Patterns use <c>RegexOptions.Multiline</c> and are evaluated case-sensitively against the combined output of all
/// commands, separated by newlines, with the linear-time regular expression engine (so an evaluation is the same on every
/// replay of the orchestration). Backreferences, lookarounds, atomic groups, balancing groups, and conditionals are not
/// supported. An invalid or unsupported pattern fails the orchestration before anything is scheduled.
/// </para>
/// <para>
/// The orchestration judges the patterns on the output the command activity returned, which the worker caps
/// (<c>MaxOutputLength</c> per command, <c>MaxBatchOutputLength</c> for the batch); it never sees the rest. A check whose output was cut
/// (<see cref="DeviceCommandResultV2.OutputTruncated"/>) fails closed instead of guessing: a forbidden pattern that matches what is left is
/// still a mismatch, but an expected pattern that is absent, or forbidden patterns that found nothing, cannot be judged, and the verification
/// fails with <see cref="DeviceErrorCodes.UNSUPPORTED"/> (no re-check; the change is rolled back when rollback commands exist). Keep the
/// output of <see cref="Commands"/> small (for example <c>show running-config | include ntp</c>) or raise the worker's limits.
/// </para>
/// </remarks>
public sealed record ConfigVerifyV2(IReadOnlyList<string> Commands, IReadOnlyList<string> ExpectPatterns)
{
	/// <summary>
	/// Gets or sets regular expressions that must not match the combined output.
	/// </summary>
	/// <value>Patterns, or <see langword="null"/> for none.</value>
	public IReadOnlyList<string>? ForbidPatterns { get; init; }

	/// <summary>
	/// Gets or sets how long to keep re-checking before verification fails.
	/// </summary>
	/// <value>A non-negative <see cref="TimeSpan"/> of at most <see cref="NetTillerDTFxConstants.MAX_TIMER_DAYS"/> days (zero checks once). Defaults to 60 seconds.</value>
	public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(60);

	/// <summary>
	/// Gets or sets the delay after the first failed check.
	/// </summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most <see cref="NetTillerDTFxConstants.MAX_TIMER_DAYS"/> days. Defaults to 5 seconds.</value>
	public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(5);

	/// <summary>
	/// Gets or sets the factor by which the delay grows after each failed check.
	/// </summary>
	/// <value>A number of at least 1. Defaults to 1.5.</value>
	public double BackoffCoefficient { get; init; } = 1.5;

	/// <summary>
	/// Gets or sets the longest delay between two checks.
	/// </summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most <see cref="NetTillerDTFxConstants.MAX_TIMER_DAYS"/> days. Defaults to 30 seconds.</value>
	public TimeSpan MaxInterval { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>
	/// Gets or sets the maximum time to wait for each command's output.
	/// </summary>
	/// <value>A non-negative <see cref="TimeSpan"/> of at most <see cref="NetTillerDTFxConstants.MAX_DEVICE_TIMEOUT_MILLISECONDS"/> milliseconds, or <see langword="null"/> to use the worker's configured read timeout. <see cref="TimeSpan.Zero"/> waits without a limit.</value>
	/// <remarks>A negative value (which includes <see cref="Timeout.InfiniteTimeSpan"/>) is rejected: the push orchestration refuses it before any activity is scheduled, and the command activities refuse it as well with <see cref="DeviceErrorCodes.UNSUPPORTED"/> (<c>[NT:Unsupported]</c>, never retried).</remarks>
	public TimeSpan? ReadTimeout { get; init; }
}

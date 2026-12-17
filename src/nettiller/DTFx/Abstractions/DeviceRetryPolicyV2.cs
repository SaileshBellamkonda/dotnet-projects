// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Describes how an orchestration retries a read-only activity that failed with a retriable error.
/// </summary>
/// <remarks>
/// <para>
/// The policy applies only to read-only activities (command runs, connection probes, configuration reads).
/// Configuration-changing activities are never retried by an orchestration. Retries use durable timers, so the wait
/// between attempts survives a worker restart.
/// </para>
/// <para>
/// A failure whose <c>[NT:Code]</c> is non-retriable (see <see cref="NetTillerFailure.IsNonRetriable"/>) is never
/// retried, whatever <see cref="MaxAttempts"/> says.
/// </para>
/// </remarks>
public sealed record DeviceRetryPolicyV2
{
	/// <summary>
	/// Gets or sets the maximum number of attempts, including the first.
	/// </summary>
	/// <value>An integer of at least 1. <c>1</c> disables retries. Defaults to 3.</value>
	public int MaxAttempts { get; init; } = 3;

	/// <summary>
	/// Gets or sets the delay before the first retry.
	/// </summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most <see cref="NetTillerDTFxConstants.MAX_TIMER_DAYS"/> days. Defaults to 5 seconds.</value>
	public TimeSpan FirstInterval { get; init; } = TimeSpan.FromSeconds(5);

	/// <summary>
	/// Gets or sets the factor by which the delay grows after each retry.
	/// </summary>
	/// <value>A number of at least 1. Defaults to 2.</value>
	public double BackoffCoefficient { get; init; } = 2.0;

	/// <summary>
	/// Gets or sets the longest delay between two attempts.
	/// </summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most <see cref="NetTillerDTFxConstants.MAX_TIMER_DAYS"/> days. Defaults to one minute.</value>
	public TimeSpan MaxInterval { get; init; } = TimeSpan.FromMinutes(1);
}

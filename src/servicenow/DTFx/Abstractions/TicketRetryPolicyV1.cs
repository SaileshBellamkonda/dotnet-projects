// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Describes how the ticket-dedup orchestration retries the read-only find activity when it fails.
/// </summary>
/// <remarks>
/// <para>
/// The policy applies only to the find activity. The resolve activity changes tickets and is never retried by the orchestration.
/// Retries use durable timers, so the wait between attempts survives a worker restart.
/// </para>
/// </remarks>
public record TicketRetryPolicyV1
{
	/// <summary>
	/// Gets or sets the maximum number of attempts, including the first.
	/// </summary>
	/// <value>An integer of at least 1. <c>1</c> disables retries. Defaults to 3.</value>
	public int MaxAttempts { get; init; } = 3;

	/// <summary>
	/// Gets or sets the delay before the first retry.
	/// </summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most <see cref="ServiceNowDTFxConstants.MAX_TIMER_DAYS"/> days. Defaults to 5 seconds.</value>
	public TimeSpan FirstInterval { get; init; } = TimeSpan.FromSeconds(5);

	/// <summary>
	/// Gets or sets the factor by which the delay grows after each retry.
	/// </summary>
	/// <value>A number of at least 1. Defaults to 2.</value>
	public double BackoffCoefficient { get; init; } = 2.0;

	/// <summary>
	/// Gets or sets the longest delay between two attempts.
	/// </summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most <see cref="ServiceNowDTFxConstants.MAX_TIMER_DAYS"/> days. Defaults to one minute.</value>
	public TimeSpan MaxInterval { get; init; } = TimeSpan.FromMinutes(1);
}

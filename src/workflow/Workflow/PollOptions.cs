// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>How often, how long and how many times a workflow checks a remote operation on durable timers.</summary>
public sealed record PollOptions
{
	/// <summary>Gets the wait before the second check.</summary>
	/// <value>10 seconds by default; above zero.</value>
	public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(10);

	/// <summary>Gets the longest wait between two checks that the backoff grows to.</summary>
	/// <value>5 minutes by default; at least <see cref="Interval"/>.</value>
	public TimeSpan MaxInterval { get; init; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets the factor by which the wait grows after each check.</summary>
	/// <value>2 by default; 1 keeps the wait.</value>
	public double Backoff { get; init; } = 2;

	/// <summary>Gets the time after the first check at which polling gives up.</summary>
	/// <value>1 hour by default; above zero.</value>
	public TimeSpan Timeout { get; init; } = TimeSpan.FromHours(1);

	/// <summary>Gets the most checks. Each one adds to the history of the instance, which this bounds.</summary>
	/// <value>500 by default; above zero.</value>
	public int MaxAttempts { get; init; } = 500;
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// The deadline of an alert as it was last worked out.
/// </summary>
/// <remarks>
/// All times are UTC. The deadline is computed, never typed in.
/// </remarks>
public sealed record AlertDeadline
{
	/// <summary>Gets the time by which the alert has to be resolved.</summary>
	/// <value>The deadline, or <see langword="null"/> when there is none. A deadline from an SLA target includes <see cref="HeldSeconds"/>, not a hold that still runs.</value>
	public DateTime? ResolveBy { get; init; }

	/// <summary>Gets where the deadline comes from.</summary>
	/// <value>The origin, or <see langword="null"/> without a deadline.</value>
	public AlertDeadlineOrigin? Origin { get; init; }

	/// <summary>Gets since when the ticket has been on hold.</summary>
	/// <value>The time, or <see langword="null"/> when it is not on hold.</value>
	public DateTime? OnHoldSince { get; init; }

	/// <summary>Gets how long the ticket was on hold before.</summary>
	/// <value>The seconds of all holds that ended.</value>
	public long HeldSeconds { get; init; }

	/// <summary>Gets when the deadline source last answered for the ticket.</summary>
	/// <value>The time, or <see langword="null"/> when it never answered.</value>
	public DateTime? SourceAnsweredAt { get; init; }
}

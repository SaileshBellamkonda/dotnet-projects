// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Alerts;

/// <summary>One alert that a delivery opens, updates or resolves.</summary>
public sealed record AlertRouteV1
{
	/// <summary>Gets the dedup key.</summary>
	/// <value>The key that makes later deliveries of the same problem update this alert.</value>
	public required string DedupKey { get; init; }

	/// <summary>Gets the assignment group id.</summary>
	/// <value>The assignment group, or <see langword="null"/> when no rule matched and the source has no default.</value>
	public Guid? AssignmentGroupId { get; init; }

	/// <summary>Gets the signal.</summary>
	/// <value>The part of the delivery that belongs to this alert, with its severity and ticket reference.</value>
	public required AlertSignalV1 Signal { get; init; }

	/// <summary>Gets whether the alert has no group to page.</summary>
	/// <value>
	/// <see langword="true"/> for a firing alert without an assignment group. A resolved alert needs none, because it is
	/// found by <see cref="DedupKey"/>.
	/// </value>
	public bool IsUnroutable => AssignmentGroupId is null && Signal.Status == AlertSignalStatusV1.Firing;
}

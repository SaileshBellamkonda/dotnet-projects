// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Retention;

/// <summary>A placed hold and the months of its range that it cannot cover now.</summary>
public sealed record LogHoldPlacement
{
	/// <summary>Gets the hold.</summary>
	/// <value>The placed hold.</value>
	public required LogLegalHold Hold { get; init; }

	/// <summary>Gets the months that retention has already dropped.</summary>
	/// <value>The first day of each month, in UTC. Their entries are gone.</value>
	public required IReadOnlyList<DateOnly> DroppedMonths { get; init; }

	/// <summary>Gets the months whose partition is detached.</summary>
	/// <value>The first day of each month, in UTC. They are not searchable until they are attached again.</value>
	public required IReadOnlyList<DateOnly> DetachedMonths { get; init; }
}

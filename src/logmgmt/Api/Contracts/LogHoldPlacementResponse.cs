// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Contracts;

/// <summary>A placed hold and the months of its range that it cannot cover now.</summary>
public sealed record LogHoldPlacementResponse
{
	/// <summary>Gets the placed hold.</summary>
	public required LogHoldResponse Hold { get; init; }

	/// <summary>Gets the first day of each month that retention has already dropped.</summary>
	public required IReadOnlyList<DateOnly> DroppedMonths { get; init; }

	/// <summary>Gets the first day of each month that is detached, so not searchable until it is attached again.</summary>
	public required IReadOnlyList<DateOnly> DetachedMonths { get; init; }
}

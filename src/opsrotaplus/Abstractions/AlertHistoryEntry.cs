// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// One entry of the history of an alert, with the time it was added.
/// </summary>
public sealed record AlertHistoryEntry
{
	/// <summary>Gets what was added.</summary>
	/// <value>The entry.</value>
	public required AlertEvent Event { get; init; }

	/// <summary>Gets when the entry was added.</summary>
	/// <value>The time in UTC.</value>
	public required DateTime RecordedAt { get; init; }
}

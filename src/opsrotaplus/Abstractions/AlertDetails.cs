// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// An alert with its history.
/// </summary>
public sealed record AlertDetails
{
	/// <summary>Gets the alert.</summary>
	/// <value>The alert.</value>
	public required Alert Alert { get; init; }

	/// <summary>Gets the history of the alert.</summary>
	/// <value>The entries, the oldest first.</value>
	public required IReadOnlyList<AlertHistoryEntry> History { get; init; }
}

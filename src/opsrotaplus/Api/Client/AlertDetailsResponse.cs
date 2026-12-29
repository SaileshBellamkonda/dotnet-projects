// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Client;

/// <summary>
/// An alert with its history.
/// </summary>
public sealed record AlertDetailsResponse
{
	/// <summary>Gets the alert.</summary>
	/// <value>The alert.</value>
	public required AlertResponse Alert { get; init; }

	/// <summary>Gets the history, oldest first.</summary>
	/// <value>The history, oldest first.</value>
	public required IReadOnlyList<AlertHistoryEntryResponse> History { get; init; }
}

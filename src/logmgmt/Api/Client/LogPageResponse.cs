// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Client;

/// <summary>One page of a search.</summary>
public sealed record LogPageResponse
{
	/// <summary>Gets the entries, newest first. A page can be short, or empty, while there is a next cursor.</summary>
	public required IReadOnlyList<LogEntryResponse> Entries { get; init; }

	/// <summary>Gets the cursor of the next page, absent at the end.</summary>
	public string? NextCursor { get; init; }
}

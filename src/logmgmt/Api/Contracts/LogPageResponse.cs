// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.LogMgmt.Api.Contracts;

/// <summary>One page of a search.</summary>
public sealed record LogPageResponse
{
	/// <summary>Gets the entries, newest first. A page can be short, or empty, while <see cref="NextCursor"/> is set.</summary>
	public required IReadOnlyList<LogEntryResponse> Entries { get; init; }

	/// <summary>Gets the cursor of the next page, absent at the end.</summary>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? NextCursor { get; init; }
}

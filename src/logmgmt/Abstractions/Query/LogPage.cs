// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Query;

/// <summary>One page of a search.</summary>
public sealed record LogPage
{
	/// <summary>Gets the entries, newest first.</summary>
	/// <value>At most <see cref="LogQuery.PageSize"/> entries.</value>
	public required IReadOnlyList<LogRecord> Records { get; init; }

	/// <summary>Gets the cursor of the next page.</summary>
	/// <value><see langword="null"/> when there are no more entries.</value>
	public string? NextCursor { get; init; }
}

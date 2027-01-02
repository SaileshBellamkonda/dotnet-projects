// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Query;

/// <summary>Records that a caller read log entries.</summary>
public sealed record LogQueryAudit
{
	/// <summary>Gets who read.</summary>
	/// <value>The identity of the caller, at most 255 characters.</value>
	public required string Actor { get; init; }

	/// <summary>Gets what was asked for.</summary>
	/// <value>The filter of the search or the id of the entry, as a JSON document.</value>
	public required string Filter { get; init; }

	/// <summary>Gets the number of entries given to the caller.</summary>
	/// <value>Zero or more.</value>
	public required int RowCount { get; init; }
}

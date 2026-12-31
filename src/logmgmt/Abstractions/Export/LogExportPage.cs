// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Export;

/// <summary>Entries in arrival order that one read returned.</summary>
public sealed record LogExportPage
{
	/// <summary>Gets the entries.</summary>
	/// <value>Ordered by arrival time and id.</value>
	public required IReadOnlyList<LogExportEntry> Entries { get; init; }

	/// <summary>Gets whether entries may follow the last one.</summary>
	/// <value><see langword="false"/> when the window holds no further entry.</value>
	public required bool HasMore { get; init; }
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.LogMgmt.Query;

namespace GoldBull.LogMgmt.Export;

/// <summary>An entry to export with the time it arrived.</summary>
public sealed record LogExportEntry
{
	/// <summary>Gets the entry.</summary>
	/// <value>The entry.</value>
	public required LogRecord Record { get; init; }

	/// <summary>Gets when the database received it.</summary>
	/// <value>With the id it is the position of the entry in an export.</value>
	public required DateTimeOffset ReceivedAt { get; init; }
}

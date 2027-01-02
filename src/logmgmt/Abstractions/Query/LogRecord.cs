// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Query;

/// <summary>A stored log entry with its id.</summary>
public sealed record LogRecord : LogEntry
{
	/// <summary>Gets the id of the stored entry.</summary>
	/// <value>With <see cref="LogEntry.Timestamp"/> it identifies the entry.</value>
	public required Guid Id { get; init; }
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Export;

/// <summary>Reads entries in the order they arrived and records what was exported.</summary>
public interface ILogExportStore
{
	/// <summary>Reads the next entries, ordered by arrival time and id.</summary>
	/// <param name="query">The window, the filters and the position.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A task that returns up to <see cref="LogExportQuery.Limit"/> entries, fewer when they are large, and whether more
	/// follow.
	/// </returns>
	Task<LogExportPage> ReadAsync(LogExportQuery query, CancellationToken cancellationToken = default);

	/// <summary>Records a sent batch.</summary>
	/// <param name="record">The batch.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the record is stored.</returns>
	Task RecordAsync(LogExportRecord record, CancellationToken cancellationToken = default);
}

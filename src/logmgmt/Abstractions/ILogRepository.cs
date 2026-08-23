// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// Defines repository operations for persisting structured log entries to the log management store.
/// </summary>
/// <remarks>
/// <para>
/// Provides write-only data access for log entries. Implementations are expected to handle both individual
/// entries and batch writes efficiently, using high-performance I/O strategies such as binary COPY protocols
/// where supported by the backing store.
/// </para>
/// <para>
/// <b>Usage Considerations:</b>
/// <list type="bullet">
/// <item>Use the batch overload (<see cref="WriteAsync(IReadOnlyList{LogEntry}, CancellationToken)"/>) when writing multiple entries at once to reduce round-trips.</item>
/// <item>All operations support cancellation via <see cref="CancellationToken"/>.</item>
/// </list>
/// </para>
/// </remarks>
/// <seealso cref="LogEntry"/>
public interface ILogRepository
{
	/// <summary>
	/// Persists a single structured log entry to the log store.
	/// </summary>
	/// <param name="logEntry">The <see cref="LogEntry"/> to write. Must not be <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous write operation.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="logEntry"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	Task WriteAsync(LogEntry logEntry, CancellationToken cancellationToken = default);

	/// <summary>
	/// Persists a batch of structured log entries to the log store in a single operation.
	/// </summary>
	/// <param name="logEntries">The read-only list of <see cref="LogEntry"/> instances to write. Must not be <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous batch write operation.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="logEntries"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// <para>
	/// Prefer this overload over multiple single-entry calls to minimize round-trips to the backing store.
	/// </para>
	/// </remarks>
	Task WriteAsync(IReadOnlyList<LogEntry> logEntries, CancellationToken cancellationToken = default);
}

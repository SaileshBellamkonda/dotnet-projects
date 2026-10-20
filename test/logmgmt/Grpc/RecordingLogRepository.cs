// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// An in-memory <see cref="ILogRepository"/> that records every write it receives, in order, as an independent copy
/// so a caller reusing its buffer afterwards cannot change what was recorded.
/// </summary>
internal sealed class RecordingLogRepository : ILogRepository
{
	/// <summary>Gets the single-entry writes received, in call order.</summary>
	public List<LogEntry> Singles { get; } = [];

	/// <summary>Gets the batch writes received, in call order; each element is a snapshot of one call's entries.</summary>
	public List<IReadOnlyList<LogEntry>> Batches { get; } = [];

	/// <summary>Gets the cancellation token of every write, in call order.</summary>
	public List<CancellationToken> Tokens { get; } = [];

	/// <inheritdoc/>
	public Task WriteAsync(LogEntry logEntry, CancellationToken cancellationToken = default)
	{
		Tokens.Add(cancellationToken);
		Singles.Add(logEntry);
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task WriteAsync(IReadOnlyList<LogEntry> logEntries, CancellationToken cancellationToken = default)
	{
		Tokens.Add(cancellationToken);
		Batches.Add([.. logEntries]);
		return Task.CompletedTask;
	}
}

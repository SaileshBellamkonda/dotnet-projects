// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Query;

/// <summary>Reads stored log entries.</summary>
/// <remarks>
/// The store does no authorization, redaction or audit. A caller does all three before an entry leaves it.
/// </remarks>
public interface ILogQueryRepository
{
	/// <summary>Returns one page of the entries that match a query.</summary>
	/// <param name="query">The query, which is validated with <see cref="LogQuery.Validate"/> by the caller.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the page, newest first.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="query"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the range is missing, the page size is out of bounds or the cursor belongs to another filter.</exception>
	Task<LogPage> SearchAsync(LogQuery query, CancellationToken cancellationToken = default);

	/// <summary>Returns one entry.</summary>
	/// <param name="id">The id of the entry.</param>
	/// <param name="timestamp">The timestamp of the entry.</param>
	/// <param name="excludeException">Whether the entry is returned without its exception details, which are then not read.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the entry, or <see langword="null"/> when there is none.</returns>
	Task<LogRecord?> GetAsync(Guid id, DateTimeOffset timestamp, bool excludeException = false, CancellationToken cancellationToken = default);

	/// <summary>Tells which of the given texts match a search text, the same way a search matches a message.</summary>
	/// <param name="searchText">The search text, as in <see cref="LogQuery.Text"/>.</param>
	/// <param name="texts">The texts to match, for example redacted messages.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns one value for each text, in the order of <paramref name="texts"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="searchText"/> or <paramref name="texts"/> is <see langword="null"/>.</exception>
	Task<IReadOnlyList<bool>> MatchTextAsync(string searchText, IReadOnlyList<string> texts, CancellationToken cancellationToken = default);
}

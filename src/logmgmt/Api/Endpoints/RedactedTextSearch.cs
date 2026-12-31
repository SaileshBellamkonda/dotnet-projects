// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Endpoints;

/// <summary>
/// The text search of a caller who may not read what redaction hides. The full-text index holds the stored messages, so
/// the text is matched against redacted messages instead: hits, order and cursors then depend on nothing that is hidden.
/// </summary>
internal static class RedactedTextSearch
{
	/// <summary>The most entries one request examines.</summary>
	public const int CANDIDATE_BUDGET = 5000;

	/// <summary>Reads entries by the other filters, newest first, until a page of matches is full or the budget is spent.</summary>
	/// <param name="repository">The store.</param>
	/// <param name="redactor">The redactor.</param>
	/// <param name="query">The validated query, with a text.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the redacted matches. The cursor marks the last entry examined or returned.</returns>
	public static async Task<LogPage> SearchAsync(
		ILogQueryRepository repository,
		ILogRedactor redactor,
		LogQuery query,
		CancellationToken cancellationToken = default)
	{
		string text = query.Text!;
		LogQuery candidates = query with { Text = null, Cursor = null, PageSize = LogQuery.MAXIMUM_PAGE_SIZE };
		string? next = null;
		if (query.Cursor is not null)
		{
			LogQueryCursor position = LogQueryCursor.Decode(query, query.Cursor);
			next = LogQueryCursor.Encode(candidates, position.Timestamp, position.Id);
		}

		List<LogRecord> found = [];
		int examined = 0;
		while (true)
		{
			// The budget is a whole number of batches and counts entries only, never time or bytes.
			LogPage batch = await repository.SearchAsync(candidates with { Cursor = next }, cancellationToken).ConfigureAwait(false);
			List<LogRecord> shown = [.. batch.Records.Select(record => redactor.Redact(record, canReadSensitive: false))];
			IReadOnlyList<bool> matches = await repository.MatchTextAsync(text, [.. shown.Select(static record => record.Message)], cancellationToken)
				.ConfigureAwait(false);
			for (int index = 0; index < shown.Count; index++)
			{
				if (!matches[index])
				{
					continue;
				}

				found.Add(shown[index]);
				if (found.Count == query.PageSize)
				{
					bool more = index < shown.Count - 1 || batch.NextCursor is not null;

					return new LogPage { Records = found, NextCursor = more ? Mark(query, shown[index]) : null };
				}
			}

			examined += shown.Count;
			if (batch.NextCursor is null)
			{
				return new LogPage { Records = found };
			}

			if (examined >= CANDIDATE_BUDGET)
			{
				return new LogPage { Records = found, NextCursor = Mark(query, shown[^1]) };
			}

			next = batch.NextCursor;
		}
	}

	private static string Mark(LogQuery query, LogRecord record) => LogQueryCursor.Encode(query, record.Timestamp, record.Id);
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api;

/// <summary>A query store over a list, with the filters and the keyset order that the API relies on.</summary>
internal sealed class FakeLogQueryRepository : ILogQueryRepository
{
	public List<LogRecord> Records { get; } = [];

	public List<LogQuery> Queries { get; } = [];

	public Task<LogPage> SearchAsync(LogQuery query, CancellationToken cancellationToken = default)
	{
		query.Validate(TimeSpan.MaxValue);
		Queries.Add(query);
		LogQueryCursor? cursor = query.Cursor is null ? null : LogQueryCursor.Decode(query, query.Cursor);
		List<LogRecord> found =
		[
			.. Records
				.Where(record => record.Timestamp >= query.From && record.Timestamp < query.To)
				.Where(record => query.ApplicationIds?.Contains(record.ApplicationId) != false)
				.Where(record => query.Text is null || Matches(query.Text, record.Message)
					|| (query.SearchExceptionText && record.Exception is not null && Matches(query.Text, record.Exception)))
				.Where(record => query.Properties.All(property => record.Properties.TryGetValue(property.Key, out string? value) && value == property.Value))
				.OrderByDescending(static record => record.Timestamp)
				.ThenByDescending(static record => record.Id)
				.Where(record => cursor is null || record.Timestamp < cursor.Timestamp
					|| (record.Timestamp == cursor.Timestamp && record.Id.CompareTo(cursor.Id) < 0))
				.Take(query.PageSize + 1),
		];
		bool more = found.Count > query.PageSize;
		List<LogRecord> page = [.. found.Take(query.PageSize)];

		return Task.FromResult(new LogPage
		{
			Records = page,
			NextCursor = more ? LogQueryCursor.Encode(query, page[^1].Timestamp, page[^1].Id) : null,
		});
	}

	public List<bool> ReadsWithoutException { get; } = [];

	public Task<LogRecord?> GetAsync(Guid id, DateTimeOffset timestamp, bool excludeException = false, CancellationToken cancellationToken = default)
	{
		ReadsWithoutException.Add(excludeException);

		return Task.FromResult(Records.FirstOrDefault(record => record.Id == id && record.Timestamp == timestamp));
	}

	public Task<IReadOnlyList<bool>> MatchTextAsync(string searchText, IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
		=> Task.FromResult<IReadOnlyList<bool>>([.. texts.Select(text => Matches(searchText, text))]);

	// Every word of the search text is a word of the text.
	private static bool Matches(string searchText, string text)
	{
		string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

		return searchText.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word => words.Contains(word, StringComparer.OrdinalIgnoreCase));
	}
}

/// <summary>Keeps the audits, or fails.</summary>
internal sealed class FakeLogQueryAuditStore : ILogQueryAuditStore
{
	public List<LogQueryAudit> Audits { get; } = [];

	public bool Fails { get; set; }

	public Task RecordAsync(LogQueryAudit audit, CancellationToken cancellationToken = default)
	{
		if (Fails)
		{
			throw new InvalidOperationException("The audit cannot be stored.");
		}

		Audits.Add(audit);

		return Task.CompletedTask;
	}
}

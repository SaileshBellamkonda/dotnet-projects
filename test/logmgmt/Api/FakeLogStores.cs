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

	/// <summary>How many records are taken before every later one fails.</summary>
	public int FailsAfter { get; set; } = int.MaxValue;

	public Task RecordAsync(LogQueryAudit audit, CancellationToken cancellationToken = default)
	{
		if (Fails || Audits.Count >= FailsAfter)
		{
			throw new InvalidOperationException("The audit cannot be stored.");
		}

		Audits.Add(audit);

		return Task.CompletedTask;
	}
}

/// <summary>A retention store over lists.</summary>
internal sealed class FakeLogRetentionStore : ILogRetentionStore
{
	public List<LogLegalHold> Holds { get; } = [];

	public List<LogPartitionStatus> Partitions { get; } = [];

	public bool Busy { get; set; }

	public Task<LogHoldPlacement> PlaceHoldAsync(
		Guid? applicationId,
		DateTimeOffset heldFrom,
		DateTimeOffset heldTo,
		string reason,
		string actor,
		CancellationToken cancellationToken = default)
	{
		if (Busy)
		{
			throw new TimeoutException("Retention did not release its lock in time.");
		}

		LogLegalHold hold = new()
		{
			Id = Guid.NewGuid(),
			ApplicationId = applicationId,
			From = heldFrom,
			To = heldTo,
			Reason = reason,
			PlacedBy = actor,
			PlacedAt = DateTimeOffset.UnixEpoch,
		};
		Holds.Add(hold);

		return Task.FromResult(new LogHoldPlacement { Hold = hold, DroppedMonths = [new DateOnly(2020, 1, 1)], DetachedMonths = [] });
	}

	public Task<bool> ReleaseHoldAsync(Guid id, string reason, string actor, CancellationToken cancellationToken = default)
	{
		int index = Holds.FindIndex(hold => hold.Id == id && hold.ReleasedAt is null);
		if (index >= 0)
		{
			Holds[index] = Holds[index] with { ReleasedAt = DateTimeOffset.UnixEpoch, ReleasedBy = actor, ReleaseReason = reason };
		}

		return Task.FromResult(index >= 0);
	}

	public Task<LogLegalHold?> GetHoldAsync(Guid id, CancellationToken cancellationToken = default)
		=> Task.FromResult(Holds.FirstOrDefault(hold => hold.Id == id));

	public Task<IReadOnlyList<LogLegalHold>> ListHoldsAsync(bool includeReleased = false, CancellationToken cancellationToken = default)
		=> Task.FromResult<IReadOnlyList<LogLegalHold>>([.. Holds.Where(hold => includeReleased || hold.ReleasedAt is null)]);

	public Task<IReadOnlyList<LogPartitionStatus>> ListPartitionsAsync(CancellationToken cancellationToken = default)
		=> Task.FromResult<IReadOnlyList<LogPartitionStatus>>(Partitions);

	public Task<IReadOnlyList<LogPartitionHistoryEntry>> ListHistoryAsync(CancellationToken cancellationToken = default)
		=> Task.FromResult<IReadOnlyList<LogPartitionHistoryEntry>>([]);
}

/// <summary>An export store over a list in arrival order.</summary>
internal sealed class FakeLogExportStore : ILogExportStore
{
	public List<LogExportEntry> Entries { get; } = [];

	public List<LogExportRecord> Records { get; } = [];

	public List<LogExportQuery> Queries { get; } = [];

	public bool RecordFails { get; set; }

	public Task<LogExportPage> ReadAsync(LogExportQuery query, CancellationToken cancellationToken = default)
	{
		Queries.Add(query);

		LogExportEntry[] entries =
		[
			.. Entries
				.Where(entry => entry.ReceivedAt >= query.ReceivedFrom && entry.ReceivedAt < query.ReceivedTo)
				.Where(entry => query.ApplicationIds is null || query.ApplicationIds.Contains(entry.Record.ApplicationId))
				.Where(entry => query.AfterReceivedAt is null || entry.ReceivedAt > query.AfterReceivedAt)
				.Take(query.Limit),
		];

		return Task.FromResult(new LogExportPage { Entries = entries, HasMore = entries.Length == query.Limit });
	}

	public Task RecordAsync(LogExportRecord record, CancellationToken cancellationToken = default)
	{
		if (RecordFails)
		{
			throw new InvalidOperationException("The export cannot be recorded.");
		}

		Records.Add(record);

		return Task.CompletedTask;
	}
}

/// <summary>An exporter that takes batches of a given size, or fails.</summary>
internal sealed class FakeLogExporter : ILogExporter
{
	public List<IReadOnlyList<LogExportEntry>> Batches { get; } = [];

	public int BatchSize { get; set; } = 500;

	public int FailingBatch { get; set; } = -1;

	public long Rejected { get; set; }

	/// <summary>Entries that are left out as too large.</summary>
	public HashSet<Guid> TooLarge { get; } = [];

	public TaskCompletionSource? Blocked { get; set; }

	public bool HasDestination(string destination) => destination == "siem";

	public async Task<LogExportSendResult> SendAsync(string destination, IReadOnlyList<LogExportEntry> entries, CancellationToken cancellationToken = default)
	{
		if (Blocked is not null)
		{
			await Blocked.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
		}

		if (Batches.Count == FailingBatch)
		{
			throw new LogExportException("The receiver answered 400.");
		}

		LogExportEntry[] batch = [.. entries.Take(BatchSize)];
		Batches.Add(batch);

		Guid[] left = [.. batch.Select(static entry => entry.Record.Id).Where(TooLarge.Contains)];
		return new LogExportSendResult
		{
			Consumed = batch.Length,
			Sent = batch.Length - left.Length,
			FirstSent = Math.Max(0, Array.FindIndex(batch, entry => !TooLarge.Contains(entry.Record.Id))),
			Rejected = Rejected,
			TooLarge = left,
		};
	}
}


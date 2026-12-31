// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Query;

/// <summary>Describes one page of a search over stored log entries.</summary>
/// <remarks>
/// Entries are returned newest first, ordered by timestamp and then id. Every filter that is set must match.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public sealed record LogQuery
{
	/// <summary>The longest time range a search may cover unless the caller of <see cref="Validate"/> sets another.</summary>
	public static readonly TimeSpan DEFAULT_MAXIMUM_RANGE = TimeSpan.FromDays(31);

	/// <summary>The page size of a query that sets none.</summary>
	public const int DEFAULT_PAGE_SIZE = 100;

	/// <summary>The largest page size.</summary>
	public const int MAXIMUM_PAGE_SIZE = 500;

	/// <summary>The largest number of property filters.</summary>
	public const int MAXIMUM_PROPERTIES = 8;

	/// <summary>The levels, lowest first.</summary>
	private static readonly string[] s_levels = ["Trace", "Debug", "Information", "Warning", "Error", "Critical"];

	/// <summary>Gets the start of the time range, inclusive.</summary>
	/// <value>Required; <see langword="null"/> is refused by <see cref="Validate"/>.</value>
	public DateTimeOffset? From { get; init; }

	/// <summary>Gets the end of the time range, exclusive.</summary>
	/// <value>Required; <see langword="null"/> is refused by <see cref="Validate"/>.</value>
	public DateTimeOffset? To { get; init; }

	/// <summary>Gets the applications to search.</summary>
	/// <value><see langword="null"/> searches every application; an empty list matches no entry.</value>
	public IReadOnlyList<Guid>? ApplicationIds { get; init; }

	/// <summary>Gets the lowest severity to return.</summary>
	/// <value><c>Trace</c>, <c>Debug</c>, <c>Information</c>, <c>Warning</c>, <c>Error</c>, <c>Critical</c>, or <see langword="null"/> for every level.</value>
	public string? MinimumLevel { get; init; }

	/// <summary>Gets the trace id an entry must carry.</summary>
	/// <value>The trace id, or <see langword="null"/> for no filter.</value>
	public string? TraceId { get; init; }

	/// <summary>Gets the span id an entry must carry.</summary>
	/// <value>The span id, or <see langword="null"/> for no filter.</value>
	public string? SpanId { get; init; }

	/// <summary>Gets a value indicating whether the entries are returned without their exception details.</summary>
	/// <value>
	/// <see langword="false"/> by default. Set it for a caller who may not read them, so that they are not read from the
	/// store. It selects no entry, so a cursor does not depend on it.
	/// </value>
	public bool ExcludeException { get; init; }

	/// <summary>Gets the text to search for, in the web search syntax of PostgreSQL.</summary>
	/// <value>Whole words, quoted phrases, <c>or</c> and <c>-</c>; <see langword="null"/> or white space for no filter.</value>
	public string? Text { get; init; }

	/// <summary>Gets a value indicating whether <see cref="Text"/> is also matched against exception text.</summary>
	/// <value>
	/// <see langword="false"/> by default, so that exception text is searched only for a caller who may read it. The message
	/// and the exception are matched separately: all terms must be found in one of the two.
	/// </value>
	public bool SearchExceptionText { get; init; }

	/// <summary>Gets the properties an entry must have, each with an equal value.</summary>
	/// <value>At most <see cref="MAXIMUM_PROPERTIES"/> pairs; empty for no filter.</value>
	public IReadOnlyDictionary<string, string> Properties { get; init; } = new Dictionary<string, string>();

	/// <summary>Gets whether an entry must have exception details.</summary>
	/// <value><see langword="true"/> for entries with an exception, <see langword="false"/> for entries without, <see langword="null"/> for both.</value>
	public bool? HasException { get; init; }

	/// <summary>Gets the number of entries of one page.</summary>
	/// <value>From 1 to <see cref="MAXIMUM_PAGE_SIZE"/>.</value>
	public int PageSize { get; init; } = DEFAULT_PAGE_SIZE;

	/// <summary>Gets the position to continue from.</summary>
	/// <value>The <see cref="LogPage.NextCursor"/> of the previous page of the same filter, or <see langword="null"/> for the first page.</value>
	public string? Cursor { get; init; }

	/// <summary>Checks the time range, the limits and the cursor of the query.</summary>
	/// <param name="maximumRange">The longest time range allowed, or <see langword="null"/> for <see cref="DEFAULT_MAXIMUM_RANGE"/>.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when the range is missing, empty, reversed or too long, the page size or the number of properties is out of
	/// bounds, the level is unknown, a text holds the NUL character, or the cursor belongs to another filter.
	/// </exception>
	public void Validate(TimeSpan? maximumRange = null)
	{
		if (From is not { } from || To is not { } to)
		{
			throw new ArgumentException("A search needs a time range.");
		}

		if (to <= from)
		{
			throw new ArgumentException("The end of the time range must be after its start.");
		}

		TimeSpan limit = maximumRange ?? DEFAULT_MAXIMUM_RANGE;
		if (to - from > limit)
		{
			throw new ArgumentException($"The time range is longer than {limit}.");
		}

		if (PageSize is < 1 or > MAXIMUM_PAGE_SIZE)
		{
			throw new ArgumentException($"The page size must be between 1 and {MAXIMUM_PAGE_SIZE}.");
		}

		if (Properties.Count > MAXIMUM_PROPERTIES)
		{
			throw new ArgumentException($"A search has at most {MAXIMUM_PROPERTIES} property filters.");
		}

		if (MinimumLevel is not null && !s_levels.Contains(MinimumLevel))
		{
			throw new ArgumentException($"The level must be one of {string.Join(", ", s_levels)}.");
		}

		if (HasNul(Text) || HasNul(TraceId) || HasNul(SpanId)
			|| Properties.Any(static property => HasNul(property.Key) || property.Value is null || HasNul(property.Value)))
		{
			throw new ArgumentException("A filter holds the NUL character or no value.");
		}

		if (Cursor is not null)
		{
			_ = LogQueryCursor.Decode(this, Cursor);
		}
	}

	private static bool HasNul(string? value) => value?.Contains('\0', StringComparison.Ordinal) == true;
}

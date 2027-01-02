// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Contracts;

/// <summary>The body of a search.</summary>
public sealed record LogSearchRequest
{
	/// <summary>Gets the start of the time range, inclusive. Required.</summary>
	public DateTimeOffset? From { get; init; }

	/// <summary>Gets the end of the time range, exclusive. Required.</summary>
	public DateTimeOffset? To { get; init; }

	/// <summary>Gets the applications to search. Without them every application the caller may read is searched.</summary>
	public IReadOnlyList<Guid>? ApplicationIds { get; init; }

	/// <summary>Gets the lowest severity to return.</summary>
	public string? MinimumLevel { get; init; }

	/// <summary>Gets the trace id an entry must carry.</summary>
	public string? TraceId { get; init; }

	/// <summary>Gets the span id an entry must carry.</summary>
	public string? SpanId { get; init; }

	/// <summary>Gets the text to search for.</summary>
	public string? Text { get; init; }

	/// <summary>Gets the properties an entry must have.</summary>
	public IReadOnlyDictionary<string, string>? Properties { get; init; }

	/// <summary>Gets whether an entry must have exception details.</summary>
	public bool? HasException { get; init; }

	/// <summary>Gets the number of entries of one page, 100 when not set and at most 500.</summary>
	public int? PageSize { get; init; }

	/// <summary>Gets the cursor of the previous page of the same search.</summary>
	public string? Cursor { get; init; }
}

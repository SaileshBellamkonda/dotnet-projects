// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.LogMgmt.Api.Endpoints;

/// <summary>What a search asked for, as the query audit keeps it.</summary>
internal sealed record LogSearchAuditFilter
{
	public required DateTimeOffset From { get; init; }

	public required DateTimeOffset To { get; init; }

	public IReadOnlyList<Guid>? ApplicationIds { get; init; }

	public string? MinimumLevel { get; init; }

	public string? TraceId { get; init; }

	public string? SpanId { get; init; }

	public string? Text { get; init; }

	public required bool SearchExceptionText { get; init; }

	public IReadOnlyDictionary<string, string>? Properties { get; init; }

	public bool? HasException { get; init; }

	public required int PageSize { get; init; }

	public string? Cursor { get; init; }
}

/// <summary>The entry a read asked for, as the query audit keeps it.</summary>
/// <param name="Id">The id of the entry.</param>
/// <param name="Timestamp">The timestamp of the entry.</param>
internal sealed record LogReadAuditFilter(Guid Id, DateTimeOffset Timestamp);

/// <summary>What an export asked for, as the query audit keeps it.</summary>
internal sealed record LogExportAuditFilter
{
	public required string Export { get; init; }

	public required string Destination { get; init; }

	public required DateTimeOffset ReceivedFrom { get; init; }

	public required DateTimeOffset ReceivedTo { get; init; }

	public IReadOnlyList<Guid>? ApplicationIds { get; init; }

	public string? MinimumLevel { get; init; }

	public string? Cursor { get; init; }

	/// <summary>Gets the entries that the export passed without sending them.</summary>
	public IReadOnlyList<Guid>? TooLarge { get; init; }
}

/// <summary>Writes the audit filters as JSON.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(LogSearchAuditFilter))]
[JsonSerializable(typeof(LogReadAuditFilter))]
[JsonSerializable(typeof(LogExportAuditFilter))]
internal sealed partial class LogAuditJsonContext : JsonSerializerContext;

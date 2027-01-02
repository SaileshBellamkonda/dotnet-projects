// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Client;

/// <summary>A log entry as the caller may see it.</summary>
public sealed record LogEntryResponse
{
	/// <summary>Gets the id of the entry.</summary>
	public required Guid Id { get; init; }

	/// <summary>Gets the application that wrote the entry.</summary>
	public required Guid ApplicationId { get; init; }

	/// <summary>Gets the time of the entry, which with the id identifies it.</summary>
	public required DateTimeOffset Timestamp { get; init; }

	/// <summary>Gets the severity.</summary>
	public required string Level { get; init; }

	/// <summary>Gets the trace id.</summary>
	public string? TraceId { get; init; }

	/// <summary>Gets the span id.</summary>
	public string? SpanId { get; init; }

	/// <summary>Gets the message.</summary>
	public required string Message { get; init; }

	/// <summary>Gets the exception details, absent for a caller who may not read them.</summary>
	public string? Exception { get; init; }

	/// <summary>Gets the properties.</summary>
	public required IReadOnlyDictionary<string, string> Properties { get; init; }
}

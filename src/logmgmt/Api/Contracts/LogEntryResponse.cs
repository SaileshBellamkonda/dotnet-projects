// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.LogMgmt.Api.Contracts;

/// <summary>A log entry as a caller may see it.</summary>
public sealed record LogEntryResponse
{
	/// <summary>Gets the id of the entry.</summary>
	public required Guid Id { get; init; }

	/// <summary>Gets the application that wrote the entry.</summary>
	public required Guid ApplicationId { get; init; }

	/// <summary>Gets the time of the entry. With <see cref="Id"/> it identifies the entry.</summary>
	public required DateTimeOffset Timestamp { get; init; }

	/// <summary>Gets the severity.</summary>
	public required string Level { get; init; }

	/// <summary>Gets the trace id.</summary>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? TraceId { get; init; }

	/// <summary>Gets the span id.</summary>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? SpanId { get; init; }

	/// <summary>Gets the message, with configured patterns masked.</summary>
	public required string Message { get; init; }

	/// <summary>Gets the exception details; absent for a caller who may not read them.</summary>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Exception { get; init; }

	/// <summary>Gets the properties, with the values of configured keys masked.</summary>
	public required IReadOnlyDictionary<string, string> Properties { get; init; }
}

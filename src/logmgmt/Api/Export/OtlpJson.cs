// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.LogMgmt.Api.Export;

// The parts of the OTLP messages that are used, in their JSON form: 64 bit numbers as strings, enums as numbers.
internal sealed record OtlpAnyValue(string StringValue);

internal sealed record OtlpKeyValue(string Key, OtlpAnyValue Value);

internal sealed record OtlpLogRecord
{
	public required string TimeUnixNano { get; init; }

	public required string ObservedTimeUnixNano { get; init; }

	public required int SeverityNumber { get; init; }

	public required string SeverityText { get; init; }

	public required OtlpAnyValue Body { get; init; }

	public required IReadOnlyList<OtlpKeyValue> Attributes { get; init; }

	public string? TraceId { get; init; }

	public string? SpanId { get; init; }
}

internal sealed record OtlpPartialSuccess(long RejectedLogRecords, string? ErrorMessage);

internal sealed record OtlpLogsResponse
{
	public OtlpPartialSuccess? PartialSuccess { get; init; }

	// What else the answer holds, which tells an answer of something else from an empty one.
	[JsonExtensionData]
	public IDictionary<string, JsonElement>? Others { get; set; }
}

[JsonSourceGenerationOptions(
	JsonSerializerDefaults.Web,
	DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
	NumberHandling = JsonNumberHandling.AllowReadingFromString)]
[JsonSerializable(typeof(OtlpLogRecord))]
[JsonSerializable(typeof(OtlpLogsResponse))]
internal sealed partial class OtlpJsonContext : JsonSerializerContext;

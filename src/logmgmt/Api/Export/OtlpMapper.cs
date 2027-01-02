// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.LogMgmt.Api.Export;

/// <summary>Writes entries as OTLP log records in JSON.</summary>
internal static class OtlpMapper
{
	/// <summary>The attribute that lets a receiver remove entries it got twice.</summary>
	internal const string ID_ATTRIBUTE = "log.record.uid";

	internal const string APPLICATION_ATTRIBUTE = "goldbull.application.id";

	internal const string EXCEPTION_ATTRIBUTE = "exception.stacktrace";

	private const string TRACE_ATTRIBUTE = "goldbull.trace.id";

	private const string SPAN_ATTRIBUTE = "goldbull.span.id";

	// A property that has the name of one of ours, or none, is sent under this prefix.
	private const string PROPERTY_PREFIX = "property.";

	/// <summary>Gets the bytes before the first record of a request.</summary>
	internal static ReadOnlySpan<byte> Head => "{\"resourceLogs\":[{\"scopeLogs\":[{\"scope\":{\"name\":\"GoldBull.LogMgmt\"},\"logRecords\":["u8;

	/// <summary>Gets the bytes after the last record of a request.</summary>
	internal static ReadOnlySpan<byte> Tail => "]}]}]}"u8;

	/// <summary>Writes one record.</summary>
	/// <param name="entry">The entry.</param>
	/// <returns>The JSON of the record.</returns>
	internal static byte[] Record(LogExportEntry entry)
	{
		LogRecord record = entry.Record;
		string? traceId = Identifier(record.TraceId, 32);
		string? spanId = Identifier(record.SpanId, 16);

		List<OtlpKeyValue> attributes =
		[
			Attribute(ID_ATTRIBUTE, record.Id.ToString()),
			Attribute(APPLICATION_ATTRIBUTE, record.ApplicationId.ToString()),
		];
		if (record.Exception is not null)
		{
			attributes.Add(Attribute(EXCEPTION_ATTRIBUTE, record.Exception));
		}

		// An id that OTLP cannot hold is kept as text.
		if (traceId is null && !string.IsNullOrEmpty(record.TraceId))
		{
			attributes.Add(Attribute(TRACE_ATTRIBUTE, record.TraceId));
		}

		if (spanId is null && !string.IsNullOrEmpty(record.SpanId))
		{
			attributes.Add(Attribute(SPAN_ATTRIBUTE, record.SpanId));
		}

		// Keys of attributes are unique and not empty.
		HashSet<string> keys = new(attributes.Select(static attribute => attribute.Key), StringComparer.Ordinal);
		foreach ((string key, string value) in record.Properties.OrderBy(static property => property.Key, StringComparer.Ordinal))
		{
			string name = key;
			while (name.Length == 0 || !keys.Add(name))
			{
				name = PROPERTY_PREFIX + name;
			}

			attributes.Add(Attribute(name, value));
		}

		return JsonSerializer.SerializeToUtf8Bytes(
			new OtlpLogRecord
			{
				TimeUnixNano = Nanoseconds(record.Timestamp),
				ObservedTimeUnixNano = Nanoseconds(entry.ReceivedAt),
				SeverityNumber = Severity(record.Level),
				SeverityText = record.Level,
				Body = new OtlpAnyValue(record.Message),
				Attributes = attributes,
				TraceId = traceId,
				SpanId = spanId,
			},
			OtlpJsonContext.Default.OtlpLogRecord);
	}

	private static OtlpKeyValue Attribute(string key, string value) => new(key, new OtlpAnyValue(value));

	// The first number of each range of the OTLP severity numbers.
	private static int Severity(string level) => level switch
	{
		"Trace" => 1,
		"Debug" => 5,
		"Information" => 9,
		"Warning" => 13,
		"Error" => 17,
		"Critical" => 21,
		_ => 0,
	};

	// Nanoseconds since 1970; an earlier time has no OTLP form and is 0, which means unknown.
	private static string Nanoseconds(DateTimeOffset time)
	{
		long ticks = Math.Max(0, time.UtcTicks - DateTimeOffset.UnixEpoch.UtcTicks);

		return ((ulong)ticks * (ulong)TimeSpan.NanosecondsPerTick).ToString(CultureInfo.InvariantCulture);
	}

	// Hexadecimal of the exact length and not all zeros.
	private static string? Identifier(string? value, int length)
		=> value?.Length == length && value.All(char.IsAsciiHexDigit) && value.Any(static digit => digit != '0') ? value : null;
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

using GoldBull.LogMgmt.Api.Export;

namespace GoldBull.LogMgmt.Api;

/// <summary>Entries as OTLP log records in their JSON form.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OtlpMappingTests
{
	private const string TRACE = "5b8efff798038103d269b633813fc60c";
	private const string SPAN = "EEE19B7EC3C1B174";

	[Fact]
	public void Record_HoldsEveryMemberInTheOtlpForm()
	{
		LogRecord record = Record() with { TraceId = TRACE, SpanId = SPAN, Exception = "boom" };
		record.Properties["b"] = "2";
		record.Properties["a"] = "1";

		using JsonDocument json = Map(record);
		JsonElement root = json.RootElement;

		Assert.Equal("1577836800123456700", root.GetProperty("timeUnixNano").GetString());
		Assert.Equal("1577836801000000000", root.GetProperty("observedTimeUnixNano").GetString());
		Assert.Equal((17, "Error"), (root.GetProperty("severityNumber").GetInt32(), root.GetProperty("severityText").GetString()));
		Assert.Equal("m", root.GetProperty("body").GetProperty("stringValue").GetString());
		Assert.Equal((TRACE, SPAN), (root.GetProperty("traceId").GetString(), root.GetProperty("spanId").GetString()));
		Assert.Equal(
			[
				("log.record.uid", record.Id.ToString()),
				("goldbull.application.id", record.ApplicationId.ToString()),
				("exception.stacktrace", "boom"),
				("a", "1"),
				("b", "2"),
			],
			Attributes(root));
	}

	[Theory]
	[InlineData("Trace", 1)]
	[InlineData("Debug", 5)]
	[InlineData("Information", 9)]
	[InlineData("Warning", 13)]
	[InlineData("Error", 17)]
	[InlineData("Critical", 21)]
	public void Record_Level_IsTheSeverityNumber(string level, int number)
	{
		using JsonDocument json = Map(Record() with { Level = level });

		Assert.Equal(number, json.RootElement.GetProperty("severityNumber").GetInt32());
	}

	[Theory]
	[InlineData("short", "short")]
	[InlineData("00000000000000000000000000000000", "0000000000000000")]
	[InlineData("zz8efff798038103d269b633813fc60c", "zze19b7ec3c1b174")]
	public void Record_InvalidIds_AreAttributesInstead(string trace, string span)
	{
		using JsonDocument json = Map(Record() with { TraceId = trace, SpanId = span });

		Assert.False(json.RootElement.TryGetProperty("traceId", out _));
		Assert.False(json.RootElement.TryGetProperty("spanId", out _));
		Assert.Contains(("goldbull.trace.id", trace), Attributes(json.RootElement));
		Assert.Contains(("goldbull.span.id", span), Attributes(json.RootElement));
	}

	[Fact]
	public void Record_PropertyNames_NeverRepeatNorAreEmpty()
	{
		LogRecord record = Record();
		record.Properties["log.record.uid"] = "mine";
		record.Properties[""] = "empty";

		using JsonDocument json = Map(record);
		List<(string Key, string Value)> attributes = Attributes(json.RootElement);

		Assert.Contains(("property.log.record.uid", "mine"), attributes);
		Assert.Contains(("property.", "empty"), attributes);
		Assert.Equal(attributes.Count, attributes.Select(static attribute => attribute.Key).Distinct(StringComparer.Ordinal).Count());
	}

	[Fact]
	public void Record_ControlCharacters_AreEscapedAndKept()
	{
		const string text = "a\n\t\u0001\"\\ d\u00e9j\u00e0 \ud83d\ude00";

		using JsonDocument json = Map(Record() with { Message = text });

		Assert.Equal(text, json.RootElement.GetProperty("body").GetProperty("stringValue").GetString());
		Assert.DoesNotContain('\n', Encoding.UTF8.GetString(OtlpMapper.Record(Entry(Record() with { Message = text }))));
	}

	internal static LogRecord Record() => new()
	{
		Id = Guid.Parse("33333333-2222-3333-4444-555555555555"),
		ApplicationId = LogApiHost.FirstApplication,
		Timestamp = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero).AddTicks(1234567),
		Level = "Error",
		Message = "m",
	};

	internal static LogExportEntry Entry(LogRecord record) => new() { Record = record, ReceivedAt = new DateTimeOffset(2020, 1, 1, 0, 0, 1, TimeSpan.Zero) };

	[Theory]
	[InlineData("Trace", 1)]
	[InlineData("Debug", 5)]
	[InlineData("Information", 9)]
	[InlineData("Warning", 13)]
	[InlineData("Error", 17)]
	[InlineData("Critical", 21)]
	[InlineData("Loud", 0)]
	public void Record_NumbersEachLevel(string level, int severity)
	{
		using JsonDocument json = Map(Record() with { Level = level });

		int written = json.RootElement.TryGetProperty("severityNumber", out JsonElement number) ? number.GetInt32() : 0;

		Assert.Equal(severity, written);
	}

	private static JsonDocument Map(LogRecord record) => JsonDocument.Parse(OtlpMapper.Record(Entry(record)));

	private static List<(string Key, string Value)> Attributes(JsonElement record)
		=> [.. record.GetProperty("attributes").EnumerateArray().Select(static attribute
			=> (attribute.GetProperty("key").GetString()!, attribute.GetProperty("value").GetProperty("stringValue").GetString()!))];
}

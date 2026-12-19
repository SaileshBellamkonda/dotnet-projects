// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the names of the experimental operation runner are pinned here

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of the catalogue of telemetry names: every constant of <see cref="NetTillerTelemetryNames"/> appears once in the catalogue the code is built from, names follow one pattern, and the closed value sets
/// agree with the constants and with the failure model.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerTelemetryNamesTests
{
	private static readonly Regex _instrumentName = InstrumentNamePattern();

	private static readonly Regex _tagKey = TagKeyPattern();

	private static readonly Regex _attributeKey = AttributeKeyPattern();

	[GeneratedRegex(@"^nettiller(\.[a-z][a-z0-9_]*){1,3}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex InstrumentNamePattern();

	[GeneratedRegex(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex TagKeyPattern();

	[GeneratedRegex(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex AttributeKeyPattern();

	/// <summary>Reads the public constants of <see cref="NetTillerTelemetryNames"/> whose names start with a prefix.</summary>
	/// <param name="prefix">The start of the constant name, for example <c>SPAN_</c>.</param>
	/// <returns>The constant names with their string values.</returns>
	private static List<(string Name, string Value)> Constants(string prefix) =>
	[
		.. typeof(NetTillerTelemetryNames)
			.GetFields(BindingFlags.Public | BindingFlags.Static)
			.Where(static field => field is { IsLiteral: true } && field.FieldType == typeof(string))
			.Where(field => field.Name.StartsWith(prefix, StringComparison.Ordinal))
			.Select(static field => (field.Name, (string)field.GetRawConstantValue()!)),
	];

	/// <summary>
	/// Verifies that the span constants and the span catalogue list the same names, each once, and that every span is a client span.
	/// </summary>
	[Fact]
	public void Spans_AreTheConstantsOfTheNamesClass_EachOnce()
	{
		// Arrange
		List<string> constants = [.. Constants("SPAN_").Select(static c => c.Value)];

		// Act
		List<string> catalogue = [.. NetTillerTelemetryCatalog.Spans.Select(static span => span.Name)];

		// Assert
		Assert.NotEmpty(constants);
		Assert.Equal(constants.Order(StringComparer.Ordinal), catalogue.Order(StringComparer.Ordinal));
		Assert.Equal(catalogue.Count, catalogue.Distinct(StringComparer.Ordinal).Count());
		Assert.All(NetTillerTelemetryCatalog.Spans, static span => Assert.Equal(ActivityKind.Client, span.Kind));
		Assert.All(NetTillerTelemetryCatalog.Spans, static span => Assert.False(string.IsNullOrWhiteSpace(span.Description)));
	}

	/// <summary>
	/// Verifies that the event constants and the event catalogue list the same names, each once, and that every attribute an event carries is an attribute constant.
	/// </summary>
	[Fact]
	public void Events_AreTheConstantsOfTheNamesClass_EachOnce_WithKnownAttributes()
	{
		// Arrange
		List<string> constants = [.. Constants("EVENT_").Select(static c => c.Value)];
		HashSet<string> attributeConstants = [.. Constants("ATTRIBUTE_").Select(static c => c.Value)];

		// Act
		List<string> catalogue = [.. NetTillerTelemetryCatalog.Events.Select(static e => e.Name)];

		// Assert
		Assert.NotEmpty(constants);
		Assert.Equal(constants.Order(StringComparer.Ordinal), catalogue.Order(StringComparer.Ordinal));
		Assert.Equal(catalogue.Count, catalogue.Distinct(StringComparer.Ordinal).Count());
		Assert.All(NetTillerTelemetryCatalog.Events, e => Assert.NotEmpty(e.AttributeKeys));
		Assert.All(NetTillerTelemetryCatalog.Events, e => Assert.All(e.AttributeKeys, key => Assert.Contains(key, attributeConstants)));
		Assert.All(NetTillerTelemetryCatalog.Events, static e => Assert.False(string.IsNullOrWhiteSpace(e.Description)));
	}

	/// <summary>
	/// Verifies that the connect retry event carries the category of the failed attempt, the number of the attempt and the wait, and no host, port, session or message.
	/// </summary>
	[Fact]
	public void ConnectRetryEvent_CarriesOnlyBoundedAttributes()
	{
		// Arrange
		NetTillerEventInfo retry = Assert.Single(NetTillerTelemetryCatalog.Events, static e => e.Name == NetTillerTelemetryNames.EVENT_CONNECT_RETRY);

		// Act
		IReadOnlyList<string> keys = retry.AttributeKeys;

		// Assert
		Assert.Equal("nettiller.connect.retry", retry.Name);
		Assert.Equal(["error.type", "goldbull.nettiller.retry.attempt", "goldbull.nettiller.retry.delay_ms"], keys.Order(StringComparer.Ordinal));
		Assert.All(keys, key => Assert.DoesNotContain(key, NetTillerTelemetryCatalog.UnboundedAttributeKeys));
	}

	/// <summary>
	/// Verifies that the metric constants and the instrument catalogue list the same names, each once.
	/// </summary>
	[Fact]
	public void Instruments_AreTheConstantsOfTheNamesClass_EachOnce()
	{
		// Arrange
		List<string> constants = [.. Constants("METRIC_").Select(static c => c.Value)];

		// Act
		List<string> catalogue = [.. NetTillerTelemetryCatalog.Instruments.Select(static instrument => instrument.Name)];

		// Assert
		Assert.NotEmpty(constants);
		Assert.Equal(constants.Order(StringComparer.Ordinal), catalogue.Order(StringComparer.Ordinal));
		Assert.Equal(catalogue.Count, catalogue.Distinct(StringComparer.Ordinal).Count());
	}

	/// <summary>
	/// Verifies that every span, instrument, tag and attribute name follows the naming pattern of its kind.
	/// </summary>
	[Fact]
	public void Names_FollowTheirPatterns()
	{
		// Arrange
		IEnumerable<string> instruments = Constants("METRIC_").Select(static c => c.Value);
		IEnumerable<string> spans = Constants("SPAN_").Select(static c => c.Value);
		IEnumerable<string> tags = Constants("TAG_").Select(static c => c.Value);
		IEnumerable<string> attributes = Constants("ATTRIBUTE_").Select(static c => c.Value);

		// Act and Assert
		Assert.All(instruments, name => Assert.Matches(_instrumentName, name));
		Assert.All(spans, name => Assert.Matches(_instrumentName, name));
		Assert.All(tags, key => Assert.Matches(_tagKey, key));
		Assert.All(attributes, key => Assert.Matches(_attributeKey, key));
	}

	/// <summary>
	/// Verifies that no two constants of one group (spans, instruments, tag keys, attribute keys, and each value set) have the same value, which would make a name ambiguous.
	/// </summary>
	/// <param name="prefix">The group prefix.</param>
	[Theory]
	[InlineData("SPAN_")]
	[InlineData("METRIC_")]
	[InlineData("TAG_")]
	[InlineData("ATTRIBUTE_")]
	[InlineData("OUTCOME_")]
	[InlineData("ERROR_TYPE_")]
	[InlineData("PROTOCOL_")]
	public void Constants_WithinOneGroup_HaveDistinctValues(string prefix)
	{
		// Arrange
		List<(string Name, string Value)> group = Constants(prefix);

		// Act
		int distinct = group.Select(static c => c.Value).Distinct(StringComparer.Ordinal).Count();

		// Assert
		Assert.NotEmpty(group);
		Assert.Equal(group.Count, distinct);
	}

	/// <summary>
	/// Verifies that the span name and the instrument name constants share the product prefix, so a dashboard can select all of NetTiller with one pattern.
	/// </summary>
	[Fact]
	public void SpanAndInstrumentNames_StartWithTheProductPrefix()
	{
		// Arrange
		IEnumerable<string> names = Constants("SPAN_").Concat(Constants("METRIC_")).Select(static c => c.Value);

		// Act and Assert
		Assert.All(names, static name => Assert.StartsWith("nettiller.", name, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the activity source and the meter are named after the root category of the product and carry the same version.
	/// </summary>
	[Fact]
	public void SourceAndMeter_ShareTheRootName()
	{
		// Arrange and Act
		string source = NetTillerTelemetryNames.ACTIVITY_SOURCE_NAME;
		string meter = NetTillerTelemetryNames.METER_NAME;

		// Assert
		Assert.Equal("GoldBull.NetTiller", source);
		Assert.Equal(source, meter);
		Assert.Equal(NetTillerTelemetryNames.LOG_CATEGORY, source);
		Assert.False(string.IsNullOrWhiteSpace(NetTillerTelemetryNames.VERSION));
	}

	/// <summary>
	/// Verifies that the tag keys of the metrics are exactly the four the instruments use, and that no instrument uses a key outside the allow-list.
	/// </summary>
	[Fact]
	public void MetricTagKeys_AreTheAllowList_AndEveryInstrumentStaysInsideIt()
	{
		// Arrange
		IReadOnlySet<string> allowed = NetTillerTelemetryCatalog.MetricTagKeys;
		string[] expected = ["device.type", "goldbull.nettiller.operation.access", "network.protocol.name", "outcome"];

		// Act
		IEnumerable<string> used = NetTillerTelemetryCatalog.Instruments.SelectMany(static instrument => instrument.TagKeys);

		// Assert
		Assert.Equal(expected.Order(StringComparer.Ordinal), allowed.Order(StringComparer.Ordinal));
		Assert.All(used, key => Assert.Contains(key, allowed));
		Assert.All(NetTillerTelemetryCatalog.Instruments, static instrument => Assert.Equal(instrument.TagKeys.Count, instrument.TagKeys.Distinct(StringComparer.Ordinal).Count()));
	}

	/// <summary>
	/// Pins the tag keys of every instrument. A key added to an instrument splits its series and breaks the dashboards that read it, so a new dimension gets a new instrument.
	/// </summary>
	/// <param name="name">The instrument name.</param>
	/// <param name="tagKeys">The tag keys, in ordinal order, separated by commas.</param>
	[Theory]
	[InlineData("nettiller.session.connect.attempts", "device.type")]
	[InlineData("nettiller.session.connect.failures", "device.type,outcome")]
	[InlineData("nettiller.session.connect.retries", "device.type,outcome")]
	[InlineData("nettiller.session.connect.duration", "device.type,outcome")]
	[InlineData("nettiller.command.runs", "device.type")]
	[InlineData("nettiller.command.failures", "device.type,outcome")]
	[InlineData("nettiller.command.duration", "device.type,outcome")]
	[InlineData("nettiller.session.dispose.abandoned", "device.type")]
	[InlineData("nettiller.session.active", "device.type")]
	[InlineData("nettiller.session.pool.hits", "device.type")]
	[InlineData("nettiller.session.pool.misses", "device.type")]
	[InlineData("nettiller.session.pool.evictions", "device.type")]
	[InlineData("nettiller.session.pool.discards", "device.type")]
	[InlineData("nettiller.lease.held", "device.type")]
	[InlineData("nettiller.lease.lost", "device.type")]
	[InlineData("nettiller.capability.failures", "device.type")]
	[InlineData("nettiller.operation.runs", "goldbull.nettiller.operation.access,network.protocol.name")]
	[InlineData("nettiller.operation.failures", "goldbull.nettiller.operation.access,network.protocol.name,outcome")]
	[InlineData("nettiller.operation.duration", "goldbull.nettiller.operation.access,network.protocol.name,outcome")]
	[InlineData("nettiller.endpoint.active", "network.protocol.name")]
	public void Instrument_HasExactlyItsTagKeys(string name, string tagKeys)
	{
		// Arrange
		NetTillerInstrumentInfo info = Assert.Single(NetTillerTelemetryCatalog.Instruments, instrument => instrument.Name == name);

		// Act and Assert
		Assert.Equal(tagKeys, string.Join(',', info.TagKeys.Order(StringComparer.Ordinal)));
	}

	/// <summary>
	/// Verifies that the names added for the protocols that are not the command line are experimental, and that the span name they share with the hardening of those protocols is not.
	/// </summary>
	[Fact]
	public void NamesOfTheOperationRunner_AreExperimental()
	{
		// Arrange
		string[] experimental =
		[
			"ATTRIBUTE_OPERATION_ACCESS", "ATTRIBUTE_OPERATION_NAME", "METRIC_ENDPOINT_ACTIVE", "METRIC_OPERATION_DURATION", "METRIC_OPERATION_FAILURES", "METRIC_OPERATION_RUNS", "NETWORK_TRANSPORT_UDP",
		];

		// Act
		List<string> marked =
		[
			.. typeof(NetTillerTelemetryNames)
				.GetFields(BindingFlags.Public | BindingFlags.Static)
				.Where(static field => field.GetCustomAttribute<ExperimentalAttribute>()?.DiagnosticId == "GBNP0003")
				.Select(static field => field.Name)
				.Order(StringComparer.Ordinal),
		];

		// Assert
		Assert.Equal(experimental, marked);
	}

	/// <summary>
	/// Verifies that none of the unbounded span attributes (host, port, session id, operation name) can be a tag of a metric.
	/// </summary>
	[Fact]
	public void UnboundedAttributes_AreNeverMetricTagKeys()
	{
		// Arrange
		IReadOnlySet<string> unbounded = NetTillerTelemetryCatalog.UnboundedAttributeKeys;

		// Act and Assert
		Assert.Equal(4, unbounded.Count);
		Assert.All(unbounded, key => Assert.DoesNotContain(key, NetTillerTelemetryCatalog.MetricTagKeys));
		Assert.All(unbounded, key => Assert.Contains(key, NetTillerTelemetryCatalog.SpanAttributeKeys));
	}

	/// <summary>
	/// Verifies that the attribute constants and the span attribute allow-list are the same set, so an attribute cannot be added to the class without being classified.
	/// </summary>
	[Fact]
	public void SpanAttributeKeys_AreTheAttributeConstants_WithoutTheEventOnes()
	{
		// Arrange
		IEnumerable<string> eventOnly = NetTillerTelemetryCatalog.Events.SelectMany(static e => e.AttributeKeys).Except(NetTillerTelemetryCatalog.SpanAttributeKeys, StringComparer.Ordinal);
		IEnumerable<string> constants = Constants("ATTRIBUTE_").Select(static c => c.Value).Except(eventOnly, StringComparer.Ordinal);

		// Act
		IEnumerable<string> catalogue = NetTillerTelemetryCatalog.SpanAttributeKeys;

		// Assert
		Assert.Equal(constants.Order(StringComparer.Ordinal), catalogue.Order(StringComparer.Ordinal));
		Assert.Equal(
			["exception.type", "goldbull.nettiller.retry.attempt", "goldbull.nettiller.retry.delay_ms"],
			eventOnly.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that each instrument keeps the unit and the kind it had before the catalogue existed (durations in milliseconds, the older counters without a unit) and that the session gauge uses a UCUM annotation.
	/// </summary>
	/// <param name="name">The instrument name.</param>
	/// <param name="kind">The name of the expected kind.</param>
	/// <param name="unit">The expected unit, or <see langword="null"/> for none.</param>
	[Theory]
	[InlineData("nettiller.session.connect.attempts", "Counter", null)]
	[InlineData("nettiller.session.connect.failures", "Counter", null)]
	[InlineData("nettiller.session.connect.retries", "Counter", null)]
	[InlineData("nettiller.session.connect.duration", "Histogram", "ms")]
	[InlineData("nettiller.command.runs", "Counter", null)]
	[InlineData("nettiller.command.failures", "Counter", null)]
	[InlineData("nettiller.command.duration", "Histogram", "ms")]
	[InlineData("nettiller.session.dispose.abandoned", "Counter", null)]
	[InlineData("nettiller.session.active", "UpDownCounter", "{session}")]
	[InlineData("nettiller.session.pool.hits", "Counter", null)]
	[InlineData("nettiller.session.pool.misses", "Counter", null)]
	[InlineData("nettiller.session.pool.evictions", "Counter", null)]
	[InlineData("nettiller.session.pool.discards", "Counter", null)]
	[InlineData("nettiller.operation.runs", "Counter", null)]
	[InlineData("nettiller.operation.failures", "Counter", null)]
	[InlineData("nettiller.operation.duration", "Histogram", "ms")]
	[InlineData("nettiller.endpoint.active", "UpDownCounter", "{lease}")]
	public void Instrument_KeepsItsKindAndUnit(string name, string kind, string? unit)
	{
		// Arrange
		NetTillerInstrumentInfo info = Assert.Single(NetTillerTelemetryCatalog.Instruments, instrument => instrument.Name == name);

		// Act and Assert
		Assert.Equal(kind, info.Kind.ToString());
		Assert.Equal(unit, info.Unit);
		Assert.False(string.IsNullOrWhiteSpace(info.Description));
	}

	/// <summary>
	/// Verifies that the outcome set is the sixteen values the outcome tag has always had, and that every outcome constant is in it.
	/// </summary>
	[Fact]
	public void Outcomes_AreTheSixteenKeptValues()
	{
		// Arrange
		string[] kept =
		[
			"success", "canceled", "auth", "host_key", "connect_timeout", "connect", "busy", "read_timeout", "prompt", "config", "commit_unknown", "mode", "unsupported", "transfer", "nettiller", "error",
		];

		// Act
		IEnumerable<string> constants = Constants("OUTCOME_").Select(static c => c.Value);

		// Assert
		Assert.Equal(kept.Order(StringComparer.Ordinal), NetTillerTelemetryNames.Outcomes.Order(StringComparer.Ordinal));
		Assert.Equal(kept.Order(StringComparer.Ordinal), constants.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that every value of <see cref="NetTillerFailureKind"/> has an <c>error.type</c> value of its own, in the closed set, and that the set holds nothing else but the canceled and the fallback value.
	/// </summary>
	[Fact]
	public void ErrorTypes_HaveOneValuePerFailureKind_PlusCanceledAndTheFallback()
	{
		// Arrange
		NetTillerFailureKind[] kinds = Enum.GetValues<NetTillerFailureKind>();

		// Act
		List<string> mapped = [.. kinds.Select(NetTillerTagValues.ErrorType)];

		// Assert
		Assert.Equal(kinds.Length, mapped.Distinct(StringComparer.Ordinal).Count());
		Assert.All(mapped, value => Assert.Contains(value, NetTillerTelemetryNames.ErrorTypes));
		Assert.DoesNotContain(NetTillerTelemetryNames.ERROR_TYPE_OTHER, mapped);
		Assert.Equal(kinds.Length + 2, NetTillerTelemetryNames.ErrorTypes.Count);
		Assert.Equal(NetTillerTelemetryNames.ErrorTypes.Order(StringComparer.Ordinal), Constants("ERROR_TYPE_").Select(static c => c.Value).Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that the protocol attribute has no closed set of names and that the only constant of its group is the fallback, so that no protocol name is spelled in the names class.
	/// </summary>
	[Fact]
	public void ProtocolConstants_AreOnlyTheFallback()
	{
		// Arrange
		(string Name, string Value)[] expected = [("PROTOCOL_OTHER", "other")];

		// Act
		List<(string Name, string Value)> constants = Constants("PROTOCOL_");

		// Assert
		Assert.Equal(expected, constants);
		Assert.Null(typeof(NetTillerTelemetryNames).GetProperty("Protocols", BindingFlags.Public | BindingFlags.Static));
	}

	/// <summary>
	/// Verifies that every closed value set of the catalogue is non-empty and contains the fixed fallback of its tag.
	/// </summary>
	[Fact]
	public void ClosedValueSets_ContainTheFallbackOfTheirTag()
	{
		// Arrange
		Dictionary<string, string> fallbacks = new(StringComparer.Ordinal)
		{
			[NetTillerTelemetryNames.TAG_OUTCOME] = NetTillerTelemetryNames.OUTCOME_ERROR,
			[NetTillerTelemetryNames.ATTRIBUTE_OUTCOME] = NetTillerTelemetryNames.OUTCOME_ERROR,
			[NetTillerTelemetryNames.ATTRIBUTE_ERROR_TYPE] = NetTillerTelemetryNames.ERROR_TYPE_OTHER,
			[NetTillerTelemetryNames.ATTRIBUTE_NETWORK_TRANSPORT] = NetTillerTelemetryNames.NETWORK_TRANSPORT_TCP,
			[NetTillerTelemetryNames.ATTRIBUTE_OPERATION_ACCESS] = "unspecified",
		};

		// Act and Assert
		Assert.Equal(5, NetTillerTelemetryCatalog.ClosedValueSets.Count);
		Assert.Equal(["tcp", "udp"], NetTillerTelemetryCatalog.ClosedValueSets["network.transport"].Order(StringComparer.Ordinal));
		Assert.Equal(["control", "read", "subscribe", "unspecified", "write"], NetTillerTelemetryCatalog.ClosedValueSets["goldbull.nettiller.operation.access"].Order(StringComparer.Ordinal));
		Assert.DoesNotContain(NetTillerTelemetryNames.ATTRIBUTE_NETWORK_PROTOCOL_NAME, NetTillerTelemetryCatalog.ClosedValueSets.Keys);
		foreach (KeyValuePair<string, IReadOnlySet<string>> set in NetTillerTelemetryCatalog.ClosedValueSets)
		{
			Assert.NotEmpty(set.Value);
			Assert.Contains(fallbacks[set.Key], set.Value);
			Assert.All(set.Value, static value => Assert.Matches(@"^[A-Za-z_][A-Za-z0-9_]*$", value));
		}
	}
}

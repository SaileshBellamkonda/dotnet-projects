// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Traces;

/// <summary>
/// The worked traces of section 3.12 of the TextExtract specification, run end to end and line by line. The rows after each line are observed by running the first
/// <c>k</c> lines with <c>at-end discard</c> added; the pending record after each line is observed as the one extra row that the default
/// end-of-input <c>emit</c> adds to the first <c>k</c> lines (in 3.12.3 with <c>required</c> removed, as the specification does for its
/// remark about the fourth record).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class WorkedTraceTests
{
	private const string TRACE_1 = """
		textextract 1

		field UPTIME `.+`

		state Start
				match `Uptime:\s+{{UPTIME}}`
		""";

	private const string TRACE_2 = """
		textextract 1

		field IFACE  `\S+`
		field STATUS `up|down`
		field VLAN   `\d+`

		state Start
				match `Interface\s+Status`
				match `{{IFACE}}\s+{{STATUS}}\s+{{VLAN}}\s*$` then emit
		""";

	private const string TRACE_3 = """
		textextract 1

		field VRF      `\S+`   carry
		field PREFIX   `\S+`   required
		field NEXT_HOP `\S+`
		field TOTAL    `\d+`   backfill

		state Start
				match `VRF:\s+{{VRF}}`
				match `{{PREFIX}}\s+via\s+{{NEXT_HOP}}` then emit
				match `Total routes:\s+{{TOTAL}}`
		""";

	private static readonly string[] TRACE_1_LINES = ["Router> show version", "Uptime: 3 days, 4 hours", "Version: 1.2"];

	private static readonly string[] TRACE_2_LINES = ["Interface  Status  VLAN", "Gi0/1      up      10", "Gi0/2      down    20"];

	private static readonly string[] TRACE_3_LINES =
	[
		"VRF: red",
		"10.1.0.0/16 via 192.0.2.1",
		"10.2.0.0/16 via 192.0.2.2",
		"VRF: blue",
		"10.9.0.0/16 via 192.0.2.9",
		"Total routes: 3",
	];

	/// <summary>The line counts of the first trace.</summary>
	public static TheoryData<int> Trace1Prefixes => new() { 1, 2, 3 };

	/// <summary>The line counts of the second trace.</summary>
	public static TheoryData<int> Trace2Prefixes => new() { 1, 2, 3 };

	/// <summary>The line counts of the third trace.</summary>
	public static TheoryData<int> Trace3Prefixes => new() { 1, 2, 3, 4, 5, 6 };

	/// <summary>3.12.1: the whole trace gives one record, the statistics of the specification and no TX1010.</summary>
	[Fact]
	public void Extract_Trace3121_ProducesTheRecordAndStatisticsOfTheSpecification()
	{
		// Arrange
		TextExtractTemplate template = Compile(TRACE_1);

		// Act
		ExtractResult result = template.Extract(Lines(TRACE_1_LINES));

		// Assert
		AssertSuccess(result, """{"UPTIME": "3 days, 4 hours"}""", Stats(3, 2, 1, 1, 0));
		Assert.DoesNotContain(result.Diagnostics, static diagnostic => diagnostic.Code == "TX1010");
	}

	/// <summary>3.12.1: after each line, the rows, the pending record and the counters are those of the trace table.</summary>
	/// <param name="lines">The number of lines read.</param>
	[Theory]
	[MemberData(nameof(Trace1Prefixes))]
	public void Extract_Trace3121Prefix_MatchesTheTraceTable(int lines)
	{
		// Arrange
		string[] rows = [];
		string? pending = lines >= 2 ? """{"UPTIME": "3 days, 4 hours"}""" : null;
		long matches = lines >= 2 ? 1 : 0;
		long unmatched = lines == 1 ? 1 : lines == 3 ? 2 : 1;

		// Act & Assert
		AssertPrefix(TRACE_1, TRACE_1_LINES, lines, rows, pending, matches, unmatched);
	}

	/// <summary>3.12.2: the whole trace gives two records and the statistics of the specification.</summary>
	[Fact]
	public void Extract_Trace3122_ProducesTheRecordsAndStatisticsOfTheSpecification()
	{
		AssertVector(
			TRACE_2,
			Lines(TRACE_2_LINES),
			"""
			{"IFACE": "Gi0/1", "STATUS": "up", "VLAN": "10"}
			{"IFACE": "Gi0/2", "STATUS": "down", "VLAN": "20"}
			""",
			Stats(3, 0, 3, 2, 0));
	}

	/// <summary>3.12.2: after each line, the rows, the pending record and the counters are those of the trace table.</summary>
	/// <param name="lines">The number of lines read.</param>
	[Theory]
	[MemberData(nameof(Trace2Prefixes))]
	public void Extract_Trace3122Prefix_MatchesTheTraceTable(int lines)
	{
		// Arrange
		string[] all =
		[
			"""{"IFACE": "Gi0/1", "STATUS": "up", "VLAN": "10"}""",
			"""{"IFACE": "Gi0/2", "STATUS": "down", "VLAN": "20"}""",
		];
		string[] rows = [.. all.Take(lines - 1)];

		// Act & Assert
		AssertPrefix(TRACE_2, TRACE_2_LINES, lines, rows, null, lines, 0);
	}

	/// <summary>3.12.3: the whole trace gives three records and the statistics of the specification, one record being suppressed.</summary>
	[Fact]
	public void Extract_Trace3123_ProducesTheRecordsAndStatisticsOfTheSpecification()
	{
		AssertVector(
			TRACE_3,
			Lines(TRACE_3_LINES),
			"""
			{"VRF": "red", "PREFIX": "10.1.0.0/16", "NEXT_HOP": "192.0.2.1", "TOTAL": "3"}
			{"VRF": "red", "PREFIX": "10.2.0.0/16", "NEXT_HOP": "192.0.2.2", "TOTAL": "3"}
			{"VRF": "blue", "PREFIX": "10.9.0.0/16", "NEXT_HOP": "192.0.2.9", "TOTAL": "3"}
			""",
			Stats(6, 0, 6, 3, 1));
	}

	/// <summary>3.12.3 without <c>required</c> on <c>PREFIX</c>: a fourth record appears at the end of the input.</summary>
	[Fact]
	public void Extract_Trace3123WithoutRequired_AddsAFourthRecord()
	{
		AssertVector(
			TRACE_3.Replace("   required", string.Empty, StringComparison.Ordinal),
			Lines(TRACE_3_LINES),
			"""
			{"VRF": "red", "PREFIX": "10.1.0.0/16", "NEXT_HOP": "192.0.2.1", "TOTAL": "3"}
			{"VRF": "red", "PREFIX": "10.2.0.0/16", "NEXT_HOP": "192.0.2.2", "TOTAL": "3"}
			{"VRF": "blue", "PREFIX": "10.9.0.0/16", "NEXT_HOP": "192.0.2.9", "TOTAL": "3"}
			{"VRF": "blue", "PREFIX": "", "NEXT_HOP": "", "TOTAL": "3"}
			""",
			Stats(6, 0, 6, 4, 0));
	}

	/// <summary>3.12.3: after each line, the rows (back-filled as they stand then), the pending record and the counters are those of the trace table.</summary>
	/// <param name="lines">The number of lines read.</param>
	[Theory]
	[MemberData(nameof(Trace3Prefixes))]
	public void Extract_Trace3123Prefix_MatchesTheTraceTable(int lines)
	{
		// Arrange
		string total = lines == 6 ? "3" : string.Empty;
		string[] all =
		[
			"""{"VRF": "red", "PREFIX": "10.1.0.0/16", "NEXT_HOP": "192.0.2.1", "TOTAL": "{TOTAL}"}""",
			"""{"VRF": "red", "PREFIX": "10.2.0.0/16", "NEXT_HOP": "192.0.2.2", "TOTAL": "{TOTAL}"}""",
			"""{"VRF": "blue", "PREFIX": "10.9.0.0/16", "NEXT_HOP": "192.0.2.9", "TOTAL": "{TOTAL}"}""",
		];
		int rowCount = lines switch
		{
			1 => 0,
			2 => 1,
			3 => 2,
			4 => 2,
			_ => 3,
		};
		string[] rows = [.. all.Take(rowCount).Select(row => row.Replace("{TOTAL}", total, StringComparison.Ordinal))];
		string pending = lines switch
		{
			1 or 2 or 3 => """{"VRF": "red", "PREFIX": "", "NEXT_HOP": "", "TOTAL": ""}""",
			4 or 5 => """{"VRF": "blue", "PREFIX": "", "NEXT_HOP": "", "TOTAL": ""}""",
			_ => """{"VRF": "blue", "PREFIX": "", "NEXT_HOP": "", "TOTAL": "3"}""",
		};

		// Act & Assert
		AssertPrefix(TRACE_3.Replace("   required", string.Empty, StringComparison.Ordinal), TRACE_3_LINES, lines, rows, pending, lines, 0);
	}

	/// <summary>
	/// Runs the first <paramref name="lines"/> lines of a trace twice and compares what the trace table shows: the rows with
	/// <c>at-end discard</c>, and the pending record as the extra row that the default end-of-input <c>emit</c> adds.
	/// </summary>
	private static void AssertPrefix(string template, string[] allLines, int lines, string[] rows, string? pending, long matches, long unmatched)
	{
		string text = Lines([.. allLines.Take(lines)]);
		string discarding = Fence(template).Replace("textextract 1\n", "textextract 1\nat-end discard\n", StringComparison.Ordinal);

		ExtractResult discarded = Compile(discarding).Extract(text);
		Assert.True(discarded.Succeeded);
		Assert.Equal(rows, Render(discarded));
		Assert.Equal(Stats(lines, unmatched, matches, rows.Length, 0), discarded.Statistics);
		bool noRuleFired = matches == 0;
		Assert.Equal(noRuleFired, discarded.Diagnostics.Any(static diagnostic => diagnostic.Code == "TX1010"));

		ExtractResult emitted = Compile(template).Extract(text);
		Assert.True(emitted.Succeeded);
		string[] expected = pending is null ? rows : [.. rows, pending];
		Assert.Equal(expected, Render(emitted));
	}
}

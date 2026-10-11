// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Traces;

/// <summary>The complete sample template of Appendix B, run end to end over its input.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class SampleExtractionTests
{
	private const string SAMPLE_TEMPLATE = """
		textextract 1

		# Parses the output of an imaginary "show lldp neighbors detail" command.
		# One record per neighbor; the entry count printed at the end is copied into every record.

		field LOCAL_INTF   `\S+`           required
		field CHASSIS_ID   `[0-9a-f.]+`
		field PORT_ID      `\S+`
		field PORT_DESC    `.*`
		field SYSTEM_NAME  `\S+`
		field CAPABILITIES `[A-Z,]+`
		field MGMT_ADDRS   `[0-9a-f:.]+`  collect
		field AGE_DAYS     `\d+`
		field AGE_HOURS    `\d+`
		field TOTAL        `\d+`           backfill

		# Every record is emitted explicitly, so nothing is left to the end of the input.
		at-end discard

		state Start
				match `Capability codes:`
				match `\s+\(\w\)`
				match `Local interface:\s+{{LOCAL_INTF}}` then goto Neighbor

		state Neighbor
				match `Local interface:\s+{{LOCAL_INTF}}`
				match `Chassis id:\s+{{CHASSIS_ID}}`
				match `Port id:\s+{{PORT_ID}}`
				match `Port description:\s+{{PORT_DESC}}`
				match `System name:\s+{{SYSTEM_NAME}}`
				match `System capabilities:\s+{{CAPABILITIES}}`
				# One line, two fields: the first rule hands the line on to the second.
				match `Last change:.*?{{AGE_DAYS}}\s+days?` then fall-through
				match `Last change:.*?{{AGE_HOURS}}\s+hours?`
				match `Management addresses:`
				match `\s+IPv?6?:\s+{{MGMT_ADDRS}}`
				match `-{5,}` then emit
				match `Total entries displayed:\s+{{TOTAL}}` then emit, goto Footer

		state Footer
				match `.` then abort "unexpected text after the entry count"
		""";

	private static readonly string[] SAMPLE_LINES =
	[
		"Capability codes:",
		"    (R) Router, (B) Bridge, (T) Telephone",
		"Local interface: Gi1/0/1",
		"Chassis id: 1a2b.3c4d.5e01",
		"Port id: Gi0/1",
		"Port description: uplink to core",
		"System name: dist-sw-01",
		"System capabilities: B,R",
		"Last change: 2 days, 5 hours ago",
		"Management addresses:",
		"    IP: 10.0.0.1",
		"    IPv6: 2001:db8::1",
		"------------------------------------------------",
		"Local interface: Gi1/0/2",
		"Chassis id: 1a2b.3c4d.5e02",
		"Port id: Gi0/7",
		"System name: ap-17",
		"System capabilities: T",
		"Last change: 5 hours ago",
		"Management addresses:",
		"    IP: 10.0.9.17",
		"Total entries displayed: 2",
	];

	private const string SAMPLE_RECORDS = """
		{"LOCAL_INTF": "Gi1/0/1", "CHASSIS_ID": "1a2b.3c4d.5e01", "PORT_ID": "Gi0/1", "PORT_DESC": "uplink to core", "SYSTEM_NAME": "dist-sw-01", "CAPABILITIES": "B,R", "MGMT_ADDRS": ["10.0.0.1", "2001:db8::1"], "AGE_DAYS": "2", "AGE_HOURS": "5", "TOTAL": "2"}
		{"LOCAL_INTF": "Gi1/0/2", "CHASSIS_ID": "1a2b.3c4d.5e02", "PORT_ID": "Gi0/7", "PORT_DESC": "", "SYSTEM_NAME": "ap-17", "CAPABILITIES": "T", "MGMT_ADDRS": ["10.0.9.17"], "AGE_DAYS": "", "AGE_HOURS": "5", "TOTAL": "2"}
		""";

	private static string SampleInput()
	{
		return Lines(SAMPLE_LINES);
	}

	/// <summary>Appendix B: the sample yields the two documented records and the documented statistics, through every input form.</summary>
	[Fact]
	public void Extract_SampleInput_ProducesTheDocumentedRecordsAndStatistics()
	{
		AssertVector(SAMPLE_TEMPLATE, SampleInput(), SAMPLE_RECORDS, Stats(22, 0, 23, 2, 0));
	}

	/// <summary>The sample input has twenty-two lines, and the <c>Last change</c> line of the first neighbor fires two rules.</summary>
	[Fact]
	public void Extract_SampleInput_TheLastChangeLineFiresTwoRules()
	{
		// Arrange
		TextExtractTemplate template = Compile(SAMPLE_TEMPLATE);

		// Act
		ExtractResult result = template.Extract(Fence(SampleInput()));

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Diagnostics);
		Assert.Equal(22, result.Statistics.LinesRead);
		Assert.Equal(23, result.Statistics.RuleMatches);
	}

	/// <summary>The last total of the footer back-fills the first record at that moment, and both records hold the count.</summary>
	[Fact]
	public void Extract_SampleInput_TheFooterBackfillsTheTotalIntoBothRecords()
	{
		// Arrange
		TextExtractTemplate template = Compile(SAMPLE_TEMPLATE);

		// Act
		ExtractResult result = template.Extract(Fence(SampleInput()));

		// Assert
		Assert.Equal(2, result.Records.Count);
		Assert.All(result.Records, static record => Assert.Equal("2", record["TOTAL"].Text));
		Assert.Equal(["10.0.0.1", "2001:db8::1"], result.Records[0]["MGMT_ADDRS"].Items.ToArray());
		Assert.Equal(string.Empty, result.Records[1]["PORT_DESC"].Text);
		Assert.Equal(string.Empty, result.Records[1]["AGE_DAYS"].Text);
	}

	/// <summary>The sample gives the same result with CR LF line endings and without a final line terminator.</summary>
	[Fact]
	public void Extract_SampleInputWithOtherLineEndings_GivesTheSameResult()
	{
		// Arrange
		TextExtractTemplate template = Compile(SAMPLE_TEMPLATE);
		string lf = Fence(SampleInput());
		string crlf = lf.Replace("\n", "\r\n", StringComparison.Ordinal);
		string cr = lf.Replace("\n", "\r", StringComparison.Ordinal);
		string noFinal = lf[..^1];

		// Act
		ExtractResult expected = template.Extract(lf);

		// Assert
		foreach (string text in (string[])[crlf, cr, noFinal])
		{
			foreach (InputForm form in AllForms())
			{
				AssertSameResult(expected, RunForm(template, text, form));
			}
		}
	}

	/// <summary>Text after the entry count lands in the <c>Footer</c> state, whose rule aborts the extraction (TX1001) and returns no record.</summary>
	[Fact]
	public void Extract_SampleInputWithTextAfterTheCount_AbortsInTheFooterState()
	{
		// Arrange
		TextExtractTemplate template = Compile(SAMPLE_TEMPLATE);
		string[] templateLines = Lf(SAMPLE_TEMPLATE).Split('\n');
		int abortLine = Array.FindIndex(templateLines, static line => line.Contains("abort", StringComparison.Ordinal)) + 1;

		// Act
		ExtractResult result = template.Extract(Fence(SampleInput()) + "extra\n");

		// Assert
		AssertFailure(
			template,
			result,
			"TX1001",
			23,
			"Extraction aborted by the rule at template line " + Inv(abortLine) + " in state 'Footer' (unexpected text after the entry count): input line 23 is 'extra'.");
		Assert.Equal(Stats(23, 0, 24, 2, 0), result.Statistics);
	}

	/// <summary>The sample's blank line after the entry count is also text in the <c>Footer</c> state: it matches the <c>.</c> rule only if it has a character.</summary>
	[Fact]
	public void Extract_SampleInputWithEmptyLineAfterTheCount_DoesNotAbort()
	{
		// Arrange
		TextExtractTemplate template = Compile(SAMPLE_TEMPLATE);

		// Act
		ExtractResult result = template.Extract(Fence(SampleInput()) + "\n");

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(2, result.Records.Count);
		Assert.Equal(Stats(23, 1, 23, 2, 0), result.Statistics);
	}

	/// <summary>A stray separator in a neighbor block without a local interface can never produce a record, because the interface is <c>required</c>.</summary>
	[Fact]
	public void Extract_SeparatorWithoutLocalInterface_IsSuppressedByRequired()
	{
		AssertVector(
			SAMPLE_TEMPLATE,
			"""
			Local interface: Gi1
			--------
			Chassis id: abc
			--------
			""",
			"""
			{"LOCAL_INTF": "Gi1", "CHASSIS_ID": "", "PORT_ID": "", "PORT_DESC": "", "SYSTEM_NAME": "", "CAPABILITIES": "", "MGMT_ADDRS": [], "AGE_DAYS": "", "AGE_HOURS": "", "TOTAL": ""}
			""",
			Stats(4, 0, 4, 1, 1));
	}

	/// <summary>The preamble lines before the first neighbor are consumed by the first two <c>Start</c> rules.</summary>
	[Fact]
	public void Extract_PreambleOnly_IsConsumedAndProducesNoRecord()
	{
		AssertVector(
			SAMPLE_TEMPLATE,
			Lines("Capability codes:", "    (R) Router, (B) Bridge, (T) Telephone"),
			string.Empty,
			Stats(2, 0, 2, 0, 0));
	}
}

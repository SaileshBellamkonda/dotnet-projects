// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Shared.TemplateBuilder;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Tests of the drift signals (<see cref="ExtractOptions.Drift"/> and <see cref="ExtractResult.Drift"/>) and of
/// <see cref="ExtractResult.FailureRuleLine"/>: the numbers of the unmatched lines, the records of the later templates of a set that no
/// output row takes, the limit of entries, the signals of a failed run, and the template line of the rule behind a failure.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; no test here cancels.")]
public sealed class ExtractDriftTests
{
	private const string NUMBERS = "textextract 1\nfield N `\\d+`\nstate Start\n  match `{{N}}` then emit\n  match `bad` then abort\n  match `halt` then stop\n  match `done` then finish\n";

	private static ExtractOptions Drifting(int maxEntries = 100, ExtractLimits? limits = null)
	{
		return ExtractOptions.Default with
		{
			Limits = limits ?? ExtractLimits.Default,
			Drift = new ExtractDriftOptions { MaxEntries = maxEntries },
		};
	}

	private static TemplateSet CreateSet(string[]? names, params IReadOnlyList<string> templates)
	{
		TextExtractTemplate[] compiled = [.. templates.Select(static text => Compile(text))];
		TemplateSetResult created = TemplateSet.Create("set", compiled, names);
		Assert.True(created.Succeeded);
		return created.Set!;
	}

	private static string[] Unmatched(ExtractResult result)
	{
		Assert.NotNull(result.Drift);
		return [.. result.Drift.UnmatchedLines.Select(static line => (line.Source ?? "-") + ":" + Inv(line.LineNumber))];
	}

	private static string[] Dropped(ExtractResult result)
	{
		Assert.NotNull(result.Drift);
		return [.. result.Drift.DroppedJoinRecords.Select(static record => (record.Source ?? "-") + ":" + Inv(record.RecordNumber))];
	}

	/// <summary>The drift options default to 100 entries, and the extraction options collect no drift unless asked for.</summary>
	[Fact]
	public void Options_Defaults_AreNoDriftAndOneHundredEntries()
	{
		// Act & Assert
		Assert.Null(ExtractOptions.Default.Drift);
		Assert.Equal(100, new ExtractDriftOptions().MaxEntries);
		Assert.Equal(100, ExtractDriftOptions.Default.MaxEntries);
		Assert.Equal(ExtractDriftOptions.Default, new ExtractDriftOptions());
	}

	/// <summary>Without the option there are no signals, through every input form and for a set, also when a trace is asked for.</summary>
	[Fact]
	public void Extract_WithoutDriftOption_ResultHasNoDrift()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		TemplateSet set = CreateSet(null, HOSTS, ADDRESSES);
		ExtractOptions traced = ExtractOptions.Default with { Trace = ExtractTraceOptions.Default };

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			Assert.Null(RunForm(template, "1\nx\n", form).Drift);
			Assert.Null(RunForm(set, "host 1 a\nip 2 x\n", form).Drift);
			Assert.Null(RunForm(template, "1\nx\n", form, traced).Drift);
			Assert.Null(RunForm(set, "host 1 a\nip 2 x\n", form, traced).Drift);
		}
	}

	/// <summary>A trace and the drift signals are independent: each is there only when it is asked for, and both together when both are.</summary>
	[Fact]
	public void Extract_TraceAndDrift_AreIndependent()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);

		// Act
		ExtractResult drift = template.Extract("1\nx\n", Drifting());
		ExtractResult both = template.Extract("1\nx\n", Drifting() with { Trace = ExtractTraceOptions.Default });

		// Assert
		Assert.Null(drift.Trace);
		Assert.NotNull(drift.Drift);
		Assert.NotNull(both.Trace);
		Assert.Equal(2, both.Trace.Lines.Count);
		Assert.Equal(["-:2"], Unmatched(both));
	}

	/// <summary>The unmatched lines are numbered in order, with no source for a template, and a template drops no record.</summary>
	[Fact]
	public void Extract_Drift_ReportsTheNumbersOfTheUnmatchedLines()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			ExtractResult result = RunForm(template, "1\nx\n2\ny\n", form, Drifting());

			Assert.Equal(["-:2", "-:4"], Unmatched(result));
			Assert.Empty(result.Drift!.DroppedJoinRecords);
			Assert.Equal(0, result.Drift.DroppedJoinRecordCount);
			Assert.False(result.Drift.IsTruncated);
			Assert.Equal(2, result.Statistics.LinesUnmatched);
		}
	}

	/// <summary>The list keeps the first entries up to its limit and says whether one was left out; the statistics still count every line.</summary>
	/// <param name="maxEntries">The limit.</param>
	/// <param name="entries">The number of entries.</param>
	/// <param name="truncated">Whether an entry was left out.</param>
	[Theory]
	[InlineData(1, 1, true)]
	[InlineData(2, 2, true)]
	[InlineData(3, 3, false)]
	[InlineData(4, 3, false)]
	public void Extract_Drift_MoreUnmatchedLinesThanTheLimit_IsTruncated(int maxEntries, int entries, bool truncated)
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		string[] all = ["-:1", "-:3", "-:4"];

		// Act
		ExtractResult result = template.Extract("x\n1\ny\nz\n", Drifting(maxEntries));

		// Assert
		Assert.Equal(all[..entries], Unmatched(result));
		Assert.Equal(truncated, result.Drift!.IsTruncated);
		Assert.Equal(3, result.Statistics.LinesUnmatched);
	}

	/// <summary>A failed, a stopped and a finished run report only the lines that were examined; a failed run keeps its entries.</summary>
	/// <param name="word">The line that ends the run.</param>
	/// <param name="succeeded">Whether the run succeeds.</param>
	[Theory]
	[InlineData("bad", false)]
	[InlineData("halt", true)]
	[InlineData("done", true)]
	public void Extract_Drift_RunThatEndsEarly_ReportsOnlyTheExaminedLines(string word, bool succeeded)
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);

		// Act
		ExtractResult result = template.Extract("x\n" + word + "\ny\n", Drifting());

		// Assert
		Assert.Equal(succeeded, result.Succeeded);
		Assert.Equal(["-:1"], Unmatched(result));
	}

	/// <summary>A set reports the unmatched lines of each template with its name, and the records of later templates that no row takes: a record with no base row and one whose key an earlier record had.</summary>
	[Fact]
	public void Extract_Drift_Set_ReportsUnmatchedLinesAndDroppedRecords()
	{
		// Arrange
		TemplateSet set = CreateSet(["hosts", "addresses"], HOSTS, ADDRESSES);

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			ExtractResult result = RunForm(set, Fence(HOSTS_AND_ADDRESSES_TEXT), form, Drifting());

			Assert.Equal(["hosts:4", "hosts:5", "hosts:6", "addresses:1", "addresses:2", "addresses:3"], Unmatched(result));
			Assert.Equal(["addresses:2", "addresses:3"], Dropped(result));
			Assert.Equal(2, result.Drift!.DroppedJoinRecordCount);
			Assert.False(result.Drift.IsTruncated);
		}
	}

	/// <summary>Both limits count across the templates of a set, and the count of dropped records is not limited.</summary>
	/// <param name="maxEntries">The limit.</param>
	/// <param name="unmatched">The number of unmatched lines kept.</param>
	/// <param name="dropped">The number of dropped records kept.</param>
	/// <param name="truncated">Whether an entry was left out.</param>
	[Theory]
	[InlineData(1, 1, 1, true)]
	[InlineData(2, 2, 2, true)]
	[InlineData(4, 4, 2, true)]
	[InlineData(6, 6, 2, false)]
	public void Extract_Drift_Set_SharesTheLimitAcrossTheTemplates(int maxEntries, int unmatched, int dropped, bool truncated)
	{
		// Arrange
		TemplateSet set = CreateSet(["hosts", "addresses"], HOSTS, ADDRESSES);
		string[] allUnmatched = ["hosts:4", "hosts:5", "hosts:6", "addresses:1", "addresses:2", "addresses:3"];
		string[] allDropped = ["addresses:2", "addresses:3"];

		// Act
		ExtractResult result = set.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT), Drifting(maxEntries));

		// Assert
		Assert.Equal(allUnmatched[..unmatched], Unmatched(result));
		Assert.Equal(allDropped[..dropped], Dropped(result));
		Assert.Equal(2, result.Drift!.DroppedJoinRecordCount);
		Assert.Equal(truncated, result.Drift.IsTruncated);
	}

	/// <summary>The dropped records of two later templates fill one list in template order, and a list that is too short for them is truncated.</summary>
	[Fact]
	public void Extract_Drift_Set_DroppedRecordsOfTwoTemplatesShareOneList()
	{
		// Arrange
		TemplateSet set = CreateSet(
			["base", "b", "c"],
			OneRule(@"a\s+{{K}}\s+{{A}}", @"K `\d+` key", @"A `\S+`"),
			OneRule(@"b\s+{{K}}\s+{{B}}", @"K `\d+` key", @"B `\S+`"),
			OneRule(@"c\s+{{K}}\s+{{C}}", @"K `\d+` key", @"C `\S+`"));

		// Act
		ExtractResult all = set.Extract("a 1 x\nb 2 y\nb 3 y\nc 4 z\n", Drifting());
		ExtractResult two = set.Extract("a 1 x\nb 2 y\nb 3 y\nc 4 z\n", Drifting(2));

		// Assert
		Assert.Equal(["b:1", "b:2", "c:1"], Dropped(all));
		Assert.Equal(3, all.Drift!.DroppedJoinRecordCount);
		Assert.Equal(["b:1", "b:2"], Dropped(two));
		Assert.Equal(3, two.Drift!.DroppedJoinRecordCount);
		Assert.True(two.Drift.IsTruncated);
	}

	/// <summary>A list of dropped records that is too short is truncated also when no line is unmatched.</summary>
	[Fact]
	public void Extract_Drift_Set_DroppedRecordsOverTheLimitWithoutUnmatchedLines_IsTruncated()
	{
		// Arrange
		TemplateSet set = CreateSet(["first", "second"], KEYED_ID, KEYED_ID_TAG);

		// Act
		ExtractResult result = set.Extract("1 a\n1 b\n1 c\n", Drifting(1));

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(["second:2"], Dropped(result));
		Assert.Empty(result.Drift!.UnmatchedLines);
		Assert.Equal(2, result.Drift.DroppedJoinRecordCount);
		Assert.True(result.Drift.IsTruncated);
	}

	/// <summary>A record is looked up by the names of the key fields of the first template, in its order and ignoring case, whatever the order of the later template.</summary>
	[Fact]
	public void Extract_Drift_Set_KeysAreTakenByName()
	{
		// Arrange
		TemplateSet set = CreateSet(
			["f", "s"],
			OneRule(@"f\s+{{A}}\s+{{B}}\s+{{V1}}", @"A `\d+` key", @"B `[a-z]+` key", @"V1 `\S+`"),
			OneRule(@"s\s+{{b}}\s+{{a}}\s+{{V2}}", @"b `[a-z]+` key", @"a `\d+` key", @"V2 `\S+`"));

		// Act
		ExtractResult result = set.Extract("f 1 x one\ns x 1 uno\ns z 9 nine\n", Drifting());

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(["s:2"], Dropped(result));
	}

	/// <summary>A later template that adds no column is still judged by its keys.</summary>
	[Fact]
	public void Extract_Drift_Set_LaterTemplateWithoutNewColumns_StillReportsItsDroppedRecords()
	{
		// Arrange
		TemplateSet set = CreateSet(["first", "second"], KEYED_ID_NAME, KEYED_ID);

		// Act
		ExtractResult result = set.Extract("1 a\n2\n1 b\n", Drifting());

		// Assert
		Assert.Equal(["ID", "NAME"], result.FieldNames.ToArray());
		Assert.Equal(["second:2", "second:3"], Dropped(result));
	}

	/// <summary>Without a base row every record of the later templates is dropped.</summary>
	[Fact]
	public void Extract_Drift_Set_NoBaseRow_DropsEveryLaterRecord()
	{
		// Arrange
		TemplateSet set = CreateSet(null, HOSTS, ADDRESSES);

		// Act
		ExtractResult result = set.Extract("ip 1 a\nip 2 b\n", Drifting());

		// Assert
		Assert.Empty(result.Records);
		Assert.Equal(["-:1", "-:2"], Dropped(result));
	}

	/// <summary>A set of one template drops no record, whatever its keys repeat, and its unmatched lines carry its name.</summary>
	[Fact]
	public void Extract_Drift_SetOfOneTemplate_DropsNoRecord()
	{
		// Arrange
		TemplateSet set = CreateSet(["only"], HOSTS);

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			ExtractResult result = RunForm(set, "host 1 a\nhost 1 b\nzzz\n", form, Drifting());

			Assert.Equal(2, result.Records.Count);
			Assert.Equal(["only:3"], Unmatched(result));
			Assert.Empty(result.Drift!.DroppedJoinRecords);
			Assert.Equal(0, result.Drift.DroppedJoinRecordCount);
		}
	}

	/// <summary>A failed set keeps the unmatched lines of the templates that ran and reports no dropped record, since nothing is joined.</summary>
	[Fact]
	public void Extract_Drift_FailedSet_KeepsTheUnmatchedLinesAndDropsNothing()
	{
		// Arrange
		TemplateSet set = CreateSet(["first", "second"], KEYED_ID_NAME, KEYED_ID_IP_ABORTING);

		// Act
		ExtractResult result = set.Extract("zz\n1 a\nx\n", Drifting());

		// Assert
		Assert.False(result.Succeeded);
		Assert.Equal(["first:1", "first:3", "second:1"], Unmatched(result));
		Assert.Empty(result.Drift!.DroppedJoinRecords);
		Assert.Equal(0, result.Drift.DroppedJoinRecordCount);
		Assert.Equal(6, result.FailureRuleLine);
	}

	/// <summary>A run refused for its input size still has the signals that were asked for, empty.</summary>
	/// <param name="templateCount">The number of templates of the set.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public void Extract_Drift_Set_InputOverTheLimit_HasEmptySignals(int templateCount)
	{
		// Arrange
		TemplateSet set = templateCount == 1 ? CreateSet(null, HOSTS) : CreateSet(null, HOSTS, ADDRESSES);
		ExtractOptions options = Drifting(limits: ExtractLimits.Default with { MaxInputChars = 3 });

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			ExtractResult result = RunForm(set, "host 1 a\n", form, options);

			Assert.False(result.Succeeded);
			Assert.NotNull(result.Drift);
			Assert.Empty(result.Drift.UnmatchedLines);
			Assert.Empty(result.Drift.DroppedJoinRecords);
			Assert.False(result.Drift.IsTruncated);
		}
	}

	/// <summary>Asking for drift signals changes neither the records, the diagnostics nor the statistics.</summary>
	[Fact]
	public void Extract_Drift_DoesNotChangeTheResult()
	{
		// Arrange
		TemplateSet set = CreateSet(["hosts", "addresses"], HOSTS, ADDRESSES);
		string text = Fence(HOSTS_AND_ADDRESSES_TEXT);

		// Act
		ExtractResult plain = set.Extract(text);
		ExtractResult drifting = set.Extract(text, Drifting());

		// Assert
		AssertSameResult(plain, drifting);
		Assert.Equal(0, drifting.FailureRuleLine);
	}

	/// <summary>A limit of zero or less throws <see cref="ArgumentOutOfRangeException"/> naming the property, before any work.</summary>
	/// <param name="maxEntries">The limit.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(int.MinValue)]
	public void Extract_Drift_NonPositiveLimit_ThrowsBeforeReading(int maxEntries)
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		TemplateSet set = CreateSet(null, HOSTS, ADDRESSES);
		ExtractOptions options = Drifting(maxEntries);
		using ObservedReader reader = new("1\n2\n");

		// Act
		ArgumentOutOfRangeException fromString = Assert.Throws<ArgumentOutOfRangeException>(() => template.Extract("1\n", options));
		Assert.Throws<ArgumentOutOfRangeException>(() => template.Extract(reader, options));
		Assert.Throws<ArgumentOutOfRangeException>(() => set.Extract(reader, options));

		// Assert
		Assert.Equal("MaxEntries", fromString.ParamName);
		Assert.Equal(0, reader.LinesReturned);
	}

	/// <summary>The failing rule line is the template line of the <c>abort</c> rule, with or without drift signals, through every input form.</summary>
	[Fact]
	public void Extract_Abort_FailureRuleLineIsTheLineOfTheAbortRule()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			Assert.Equal(5, RunForm(template, "1\nbad\n", form).FailureRuleLine);
			Assert.Equal(5, RunForm(template, "1\nbad\n", form, Drifting()).FailureRuleLine);
		}
	}

	/// <summary>The failing rule line is the template line of the rule whose match timed out, also when it is not the first rule of the state.</summary>
	[Fact]
	public void Extract_MatchTimeout_FailureRuleLineIsTheLineOfTheRuleThatTimedOut()
	{
		// Arrange
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(
			Fence(
				"""
				textextract 1
				field X `(a|aa)+`
				field Y `z`
				state S
						match `{{Y}}`
						match `{{X}}(?=b)`
				"""),
			TemplateOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(100) });

		// Act
		ExtractResult result = template.Extract(new string('a', 50) + "c\n");

		// Assert
		Assert.Equal("TX1005", result.Diagnostics[^1].Code);
		Assert.Equal(6, result.FailureRuleLine);
	}

	/// <summary>Every other outcome has no failing rule line: success, a limit, and a strict type failure.</summary>
	[Fact]
	public void Extract_OutcomeWithoutAFailingRule_HasFailureRuleLineZero()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		TextExtractTemplate typed = Compile("textextract 2\nfield N `\\S+` as int\nstate Start\n  match `{{N}}` then emit\n");

		// Act
		ExtractResult success = template.Extract("1\n");
		ExtractResult tooLarge = template.Extract("1\n2\n", With(ExtractLimits.Default with { MaxInputChars = 1 }));
		ExtractResult tooLong = template.Extract("1111\n", With(ExtractLimits.Default with { MaxLineChars = 1 }));
		ExtractResult tooMany = template.Extract("1\n2\n", With(ExtractLimits.Default with { MaxRecords = 1 }));
		ExtractResult invalid = typed.Extract("x\n", ExtractOptions.Default with { StrictTypes = true });

		// Assert
		ExtractResult[] failed = [tooLarge, tooLong, tooMany, invalid];
		Assert.Equal(0, success.FailureRuleLine);
		Assert.Equal(["TX1002", "TX1003", "TX1004", "TX1102"], failed.Select(static result => result.Diagnostics[^1].Code).ToArray());
		Assert.All(failed, static result => Assert.Equal(0, result.FailureRuleLine));
	}
}

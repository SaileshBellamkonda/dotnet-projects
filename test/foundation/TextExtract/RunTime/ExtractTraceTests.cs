// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Tests of the per-line trace (<see cref="ExtractOptions.Trace"/> and <see cref="ExtractResult.Trace"/>): one entry for each examined
/// line with the rules that fired, their captures and actions, the entries of a failed run, the limit of entries, the entries of a
/// template set, and the cost of a run that does not ask for a trace.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; no test here cancels.")]
public sealed class ExtractTraceTests
{
	private const string NUMBERS = "textextract 1\nfield N `\\d+`\nstate Start\n  match `{{N}}` then emit\n";

	/// <summary>The rule on template line 7 starts in <c>Start</c>; <c>go</c> leads to <c>Next</c>, whose rules are on lines 10 to 16.</summary>
	private const string TRACED = """
		textextract 1

		field NAME `[a-z]+`
		field ADDR `\d+`

		state Start
				match `host\s+{{NAME}}(\s+{{ADDR}})?` then emit
				match `go$` then goto Next
		state Next
				match `val\s+{{ADDR}}` then fall-through
				match `val\s+\d+` then reset
				match `back$` then reset-all, goto Start
				match `halt$` then stop
				match `done$` then finish
				match `die$` then abort
				match `keep$`
		""";

	private static ExtractOptions Traced(int maxLines = 10_000, ExtractLimits? limits = null)
	{
		return ExtractOptions.Default with
		{
			Limits = limits ?? ExtractLimits.Default,
			Trace = new ExtractTraceOptions { MaxLines = maxLines },
		};
	}

	private static TemplateSet CreateSet(string[]? names, params IReadOnlyList<string> templates)
	{
		TextExtractTemplate[] compiled = [.. templates.Select(static text => Compile(text))];
		TemplateSetResult created = TemplateSet.Create("set", compiled, names);
		Assert.True(created.Succeeded);
		return created.Set!;
	}

	private static string ShowCapture(ExtractTraceCapture capture) => capture.Field + "=" + (capture.Text ?? "<null>");

	private static string ShowRule(ExtractTraceRule rule)
	{
		return Inv(rule.RuleLine) + "(" + string.Join(",", rule.Captures.Select(ShowCapture)) + ")"
			+ " record=" + rule.RecordAction + " flow=" + rule.FlowAction + " next=" + rule.NextState;
	}

	private static string ShowLine(ExtractTraceLine line)
	{
		return Inv(line.LineNumber) + " " + line.State + " " + (line.Source ?? "-") + " [" + string.Join(" | ", line.Rules.Select(ShowRule)) + "]";
	}

	private static string[] Show(ExtractResult result)
	{
		Assert.NotNull(result.Trace);
		return [.. result.Trace.Lines.Select(ShowLine)];
	}

	private static long AllocatedBy(Action action)
	{
		long before = GC.GetAllocatedBytesForCurrentThread();
		action();
		return GC.GetAllocatedBytesForCurrentThread() - before;
	}

	/// <summary>The trace options default to 10,000 lines, and the extraction options record no trace unless one is asked for.</summary>
	[Fact]
	public void Options_Defaults_AreNoTraceAndTenThousandLines()
	{
		// Act & Assert
		Assert.Null(ExtractOptions.Default.Trace);
		Assert.Equal(10_000, new ExtractTraceOptions().MaxLines);
		Assert.Equal(10_000, ExtractTraceOptions.Default.MaxLines);
		Assert.Equal(ExtractTraceOptions.Default, new ExtractTraceOptions());
	}

	/// <summary>Without a trace option the result has no trace, through every input form and for a set.</summary>
	[Fact]
	public void Extract_WithoutTraceOption_ResultHasNoTrace()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		TemplateSet set = CreateSet(null, KEYED_ID, KEYED_ID_TAG);

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			Assert.Null(RunForm(template, "1\nx\n", form).Trace);
			Assert.Null(RunForm(set, "1\nx\n", form).Trace);
		}
	}

	/// <summary>A run that asks for no trace allocates the same for 200 lines as for 20,000 lines that no rule matches.</summary>
	[Fact]
	public void Extract_WithoutTraceOption_AllocatesNothingPerLine()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		ExtractOptions options = ExtractOptions.Default with { Trace = null };
		string small = string.Concat(Enumerable.Repeat("zzzzzzzzzzzzzzz\n", 200));
		string large = string.Concat(Enumerable.Repeat("zzzzzzzzzzzzzzz\n", 20_000));
		_ = template.Extract(small, options);
		_ = template.Extract(large, options);

		// Act
		long smallBytes = AllocatedBy(() => template.Extract(small, options));
		long largeBytes = AllocatedBy(() => template.Extract(large, options));

		// Assert
		Assert.True(largeBytes - smallBytes < 16 * 1024, "Allocated " + Inv(smallBytes) + " bytes for 200 lines and " + Inv(largeBytes) + " bytes for 20,000.");
	}

	/// <summary>One entry per examined line in order: an unmatched line has no rules, a rule lists its line, captures, actions and next state, a fall-through chain lists every rule that fired and an absent group captures null.</summary>
	[Fact]
	public void Extract_Trace_HasOneEntryPerLineWithTheRulesThatFired()
	{
		// Arrange
		TextExtractTemplate template = Compile(TRACED);
		string[] expected =
		[
			"1 Start - [7(NAME=abc,ADDR=12) record=emit flow= next=Start]",
			"2 Start - []",
			"3 Start - [7(NAME=xy,ADDR=<null>) record=emit flow= next=Start]",
			"4 Start - [8() record= flow=goto next=Next]",
			"5 Next - [10(ADDR=5) record= flow=fall-through next=Next | 11() record=reset flow= next=Next]",
			"6 Next - [12() record=reset-all flow=goto next=Start]",
			"7 Start - [7(NAME=q,ADDR=<null>) record=emit flow= next=Start]",
		];

		// Act
		ExtractResult result = template.Extract("host abc 12\nnoise\nhost xy\ngo\nval 5\nback\nhost q\n", Traced());

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(expected, Show(result));
		Assert.False(result.Trace!.IsTruncated);
	}

	/// <summary>The flow actions are the template words or the empty text; the lines after <c>stop</c> or <c>finish</c> are never examined and have no entry.</summary>
	/// <param name="word">The line that fires the rule under test.</param>
	/// <param name="entry">The expected entry of that line.</param>
	/// <param name="entries">The number of entries.</param>
	[Theory]
	[InlineData("halt", "2 Next - [13() record= flow=stop next=Next]", 2)]
	[InlineData("done", "2 Next - [14() record= flow=finish next=Next]", 2)]
	[InlineData("keep", "2 Next - [16() record= flow= next=Next]", 3)]
	public void Extract_Trace_FlowAction_IsTheTemplateWordOrEmpty(string word, string entry, int entries)
	{
		// Arrange
		TextExtractTemplate template = Compile(TRACED);

		// Act
		ExtractResult result = template.Extract("go\n" + word + "\nhost z\n", Traced());

		// Assert
		Assert.True(result.Succeeded);
		string[] shown = Show(result);
		Assert.Equal(entries, shown.Length);
		Assert.Equal(entry, shown[1]);
		Assert.False(result.Trace!.IsTruncated);
	}

	/// <summary>The line that aborts is present with the rule that aborted, the later lines are not, and the failed run keeps its trace.</summary>
	[Fact]
	public void Extract_Trace_AbortedLine_IsPresentWithTheAbortRule()
	{
		// Arrange
		TextExtractTemplate template = Compile(TRACED);
		string[] expected =
		[
			"1 Start - [8() record= flow=goto next=Next]",
			"2 Next - [10(ADDR=1) record= flow=fall-through next=Next | 11() record=reset flow= next=Next]",
			"3 Next - [15() record= flow=abort next=Next]",
		];

		// Act
		ExtractResult result = template.Extract("go\nval 1\ndie\nhost z\n", Traced());

		// Assert
		Assert.False(result.Succeeded);
		Assert.Equal(expected, Show(result));
	}

	/// <summary>A line whose later rule times out is present with the rules that had fired; the rule that timed out did not fire.</summary>
	[Fact]
	public void Extract_Trace_MatchTimeout_LineHoldsTheRulesThatFiredBeforeIt()
	{
		// Arrange
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(
			Fence(
				"""
				textextract 1
				field X `(a|aa)+`
				field A `a`
				state S
						match `{{A}}` then fall-through
						match `{{X}}(?=b)`
				"""),
			TemplateOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(100) });
		string[] expected = ["1 S - [5(A=a) record= flow=fall-through next=S]"];

		// Act
		ExtractResult result = template.Extract(new string('a', 50) + "c\nzzz\n", Traced());

		// Assert
		Assert.Equal("TX1005", result.Diagnostics[^1].Code);
		Assert.Equal(expected, Show(result));
	}

	/// <summary>The line that hits the record limit is present with the rule that fired.</summary>
	[Fact]
	public void Extract_Trace_RecordLimit_LineIsPresentWithTheRuleThatFired()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		string[] expected =
		[
			"1 Start - [4(N=1) record=emit flow= next=Start]",
			"2 Start - [4(N=2) record=emit flow= next=Start]",
		];

		// Act
		ExtractResult result = template.Extract("1\n2\n3\n", Traced(limits: ExtractLimits.Default with { MaxRecords = 1 }));

		// Assert
		Assert.Equal("TX1004", result.Diagnostics[^1].Code);
		Assert.Equal(expected, Show(result));
	}

	/// <summary>A line over the line limit is never examined, so it has no entry.</summary>
	[Fact]
	public void Extract_Trace_LineOverTheLineLimit_HasNoEntry()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		string[] expected = ["1 Start - [4(N=1) record=emit flow= next=Start]"];

		// Act
		ExtractResult result = template.Extract("1\n222222\n3\n", Traced(limits: ExtractLimits.Default with { MaxLineChars = 3 }));

		// Assert
		Assert.Equal("TX1003", result.Diagnostics[^1].Code);
		Assert.Equal(expected, Show(result));
		Assert.False(result.Trace!.IsTruncated);
	}

	/// <summary>An input over the input limit still has a trace: empty for a string and a span, which are refused before the first line, and the examined lines for a reader.</summary>
	/// <param name="form">The input form, by name.</param>
	/// <param name="entries">The number of entries.</param>
	[Theory]
	[InlineData(nameof(InputForm.String), 0)]
	[InlineData(nameof(InputForm.Span), 0)]
	[InlineData(nameof(InputForm.Reader), 1)]
	[InlineData(nameof(InputForm.AsyncReader), 1)]
	public void Extract_Trace_InputOverTheInputLimit_HoldsOnlyTheExaminedLines(string form, int entries)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(form);
		TextExtractTemplate template = Compile(NUMBERS);

		// Act
		ExtractResult result = RunForm(
			template,
			"1\n2\n3\n",
			Enum.Parse<InputForm>(form),
			Traced(limits: ExtractLimits.Default with { MaxInputChars = 3 }));

		// Assert
		Assert.Equal("TX1002", result.Diagnostics[^1].Code);
		Assert.NotNull(result.Trace);
		Assert.Equal(entries, result.Trace.Lines.Count);
		Assert.False(result.Trace.IsTruncated);
	}

	/// <summary>The <c>emit</c> of the end-of-input handling is not a line and has no entry.</summary>
	[Fact]
	public void Extract_Trace_EndOfInputEmit_HasNoEntry()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 1\nfield N `\\d+`\nstate Start\n  match `{{N}}`\n");

		// Act
		ExtractResult result = template.Extract("1\n2\n", Traced());

		// Assert
		Assert.Single(result.Records);
		Assert.Equal(2, Show(result).Length);
	}

	/// <summary>A strict typed conversion fails the run after the lines were examined, and the whole trace is kept.</summary>
	[Fact]
	public void Extract_Trace_StrictTypeFailure_KeepsEveryEntry()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 2\nfield N `\\S+` as int\nstate Start\n  match `{{N}}` then emit\n");
		string[] expected =
		[
			"1 Start - [4(N=5) record=emit flow= next=Start]",
			"2 Start - [4(N=x) record=emit flow= next=Start]",
		];

		// Act
		ExtractResult result = template.Extract("5\nx\n", Traced() with { StrictTypes = true });

		// Assert
		Assert.Equal("TX1102", result.Diagnostics[^1].Code);
		Assert.Equal(expected, Show(result));
	}

	/// <summary>The trace keeps the first entries up to its limit and says whether lines are missing.</summary>
	/// <param name="maxLines">The limit.</param>
	/// <param name="entries">The number of entries.</param>
	/// <param name="truncated">Whether the trace is truncated.</param>
	[Theory]
	[InlineData(1, 1, true)]
	[InlineData(2, 2, true)]
	[InlineData(3, 3, false)]
	[InlineData(4, 3, false)]
	public void Extract_Trace_MoreLinesThanTheLimit_IsTruncated(int maxLines, int entries, bool truncated)
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);

		// Act
		ExtractResult result = template.Extract("1\n2\n3\n", Traced(maxLines));

		// Assert
		Assert.Equal(3, result.Records.Count);
		string[] shown = Show(result);
		Assert.Equal(entries, shown.Length);
		Assert.Equal("1 Start - [4(N=1) record=emit flow= next=Start]", shown[0]);
		Assert.Equal(truncated, result.Trace!.IsTruncated);
	}

	/// <summary>A line past the limit adds no rule to the last entry that was kept.</summary>
	[Fact]
	public void Extract_Trace_LinesPastTheLimit_AddNothingToTheLastEntry()
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		string[] expected = ["1 Start - [4(N=1) record=emit flow= next=Start]"];

		// Act
		ExtractResult result = template.Extract("1\n2\n3\n", Traced(1));

		// Assert
		Assert.Equal(expected, Show(result));
	}

	/// <summary>Asking for a trace changes neither the records, the diagnostics nor the statistics.</summary>
	[Fact]
	public void Extract_Trace_DoesNotChangeTheResult()
	{
		// Arrange
		TextExtractTemplate template = Compile(TRACED);
		const string TEXT = "host abc 12\nnoise\ngo\nval 5\nback\n";

		// Act
		ExtractResult plain = template.Extract(TEXT);
		ExtractResult traced = template.Extract(TEXT, Traced());

		// Assert
		AssertSameResult(plain, traced);
		Assert.Null(plain.Trace);
		Assert.NotNull(traced.Trace);
	}

	/// <summary>A string, a span, a reader and an asynchronous reader give the same trace.</summary>
	[Fact]
	public void Extract_Trace_IsTheSameThroughEveryInputForm()
	{
		// Arrange
		TextExtractTemplate template = Compile(TRACED);
		const string TEXT = "host abc 12\nnoise\r\ngo\rval 5\nback\n";
		string[] expected = Show(template.Extract(TEXT, Traced()));
		Assert.Equal(5, expected.Length);

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			Assert.Equal(expected, Show(RunForm(template, TEXT, form, Traced())));
		}
	}

	/// <summary>A limit of zero or less throws <see cref="ArgumentOutOfRangeException"/> naming the property, before any work and for a set too.</summary>
	/// <param name="maxLines">The limit.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(int.MinValue)]
	public void Extract_Trace_NonPositiveLimit_ThrowsBeforeReading(int maxLines)
	{
		// Arrange
		TextExtractTemplate template = Compile(NUMBERS);
		TemplateSet set = CreateSet(null, KEYED_ID, KEYED_ID_TAG);
		ExtractOptions options = Traced(maxLines);
		using ObservedReader reader = new("1\n2\n");

		// Act
		ArgumentOutOfRangeException fromString = Assert.Throws<ArgumentOutOfRangeException>(() => template.Extract("1\n", options));
		Assert.Throws<ArgumentOutOfRangeException>(() => template.Extract("1\n".AsSpan(), options));
		Assert.Throws<ArgumentOutOfRangeException>(() => template.Extract(reader, options));
		Assert.Throws<ArgumentOutOfRangeException>(() => RunAsync(template, reader, options));
		Assert.Throws<ArgumentOutOfRangeException>(() => set.Extract("1\n", options));
		Assert.Throws<ArgumentOutOfRangeException>(() => set.Extract(reader, options));

		// Assert
		Assert.Equal("MaxLines", fromString.ParamName);
		Assert.Equal(0, reader.LinesReturned);
	}

	/// <summary>A set holds the entries of its templates in template order, each with the name of its template as source.</summary>
	[Fact]
	public void Extract_Trace_Set_HoldsTheTemplatesInOrderWithTheirNames()
	{
		// Arrange
		TemplateSet set = CreateSet(["first", "second"], HOSTS, ADDRESSES);
		string[] expected =
		[
			"1 Start first [7(ID=1,NAME=a) record=emit flow= next=Start]",
			"2 Start first []",
			"1 Start second []",
			"2 Start second [7(ID=1,IP=x) record=emit flow= next=Start]",
		];

		// Act
		ExtractResult result = set.Extract("host 1 a\nip 1 x\n", Traced());

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(expected, Show(result));
		Assert.False(result.Trace!.IsTruncated);
	}

	/// <summary>The templates of a set share one limit.</summary>
	/// <param name="maxLines">The limit.</param>
	/// <param name="fromTheFirst">The entries of the first template.</param>
	/// <param name="fromTheSecond">The entries of the second template.</param>
	/// <param name="truncated">Whether the trace is truncated.</param>
	[Theory]
	[InlineData(1, 1, 0, true)]
	[InlineData(2, 2, 0, true)]
	[InlineData(3, 2, 1, true)]
	[InlineData(4, 2, 2, false)]
	[InlineData(5, 2, 2, false)]
	public void Extract_Trace_Set_SharesOneLimit(int maxLines, int fromTheFirst, int fromTheSecond, bool truncated)
	{
		// Arrange
		TemplateSet set = CreateSet(["first", "second"], HOSTS, ADDRESSES);

		// Act
		ExtractResult result = set.Extract("host 1 a\nip 1 x\n", Traced(maxLines));

		// Assert
		Assert.NotNull(result.Trace);
		Assert.Equal(fromTheFirst, result.Trace.Lines.Count(static line => line.Source == "first"));
		Assert.Equal(fromTheSecond, result.Trace.Lines.Count(static line => line.Source == "second"));
		Assert.Equal(fromTheFirst + fromTheSecond, result.Trace.Lines.Count);
		Assert.Equal(truncated, result.Trace.IsTruncated);
	}

	/// <summary>An unnamed set has entries without a source, and a set of one named template stamps its name.</summary>
	[Fact]
	public void Extract_Trace_Set_SourceIsTheTemplateNameOrNull()
	{
		// Arrange
		TemplateSet unnamed = CreateSet(null, HOSTS, ADDRESSES);
		TemplateSet single = CreateSet(["only"], HOSTS);

		string?[] noSources = [null, null];

		// Act
		ExtractResult fromUnnamed = unnamed.Extract("host 1 a\n", Traced());
		ExtractResult fromSingle = single.Extract("host 1 a\n", Traced());

		// Assert
		Assert.Equal(noSources, fromUnnamed.Trace!.Lines.Select(static line => line.Source).ToArray());
		Assert.Equal(["only"], fromSingle.Trace!.Lines.Select(static line => line.Source).ToArray());
	}

	/// <summary>A set gives the same trace through every input form, whether it streams the reader (one template) or reads it first.</summary>
	/// <param name="templateCount">The number of templates of the set.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public void Extract_Trace_Set_IsTheSameThroughEveryInputForm(int templateCount)
	{
		// Arrange
		TemplateSet set = templateCount == 1 ? CreateSet(["first"], HOSTS) : CreateSet(["first", "second"], HOSTS, ADDRESSES);
		const string TEXT = "host 1 a\nip 1 x\n";
		string[] expected = Show(set.Extract(TEXT, Traced()));
		Assert.Equal(2 * templateCount, expected.Length);

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			Assert.Equal(expected, Show(RunForm(set, TEXT, form, Traced())));
		}
	}

	/// <summary>A set whose template fails keeps the entries of the templates up to the failure; the later lines of the failed template and the later templates have none.</summary>
	[Fact]
	public void Extract_Trace_Set_FailedTemplate_KeepsTheEntriesUpToTheFailure()
	{
		// Arrange
		TemplateSet set = CreateSet(["first", "second", "third"], KEYED_ID_NAME, KEYED_ID_IP_ABORTING, KEYED_ID_NAME);

		// Act
		ExtractResult result = set.Extract("1 a\nx\n2 b\n", Traced());

		// Assert
		Assert.False(result.Succeeded);
		Assert.NotNull(result.Trace);
		Assert.Equal(
			["first:1", "first:2", "first:3", "second:1", "second:2"],
			result.Trace.Lines.Select(static line => line.Source + ":" + Inv(line.LineNumber)).ToArray());
		Assert.Equal("abort", Assert.Single(result.Trace.Lines[^1].Rules).FlowAction);
	}

	/// <summary>A set whose reader or span is over the input limit before a template runs has an empty trace.</summary>
	/// <param name="form">The input form, by name.</param>
	[Theory]
	[InlineData(nameof(InputForm.Span))]
	[InlineData(nameof(InputForm.Reader))]
	[InlineData(nameof(InputForm.AsyncReader))]
	public void Extract_Trace_Set_InputOverTheLimit_HasAnEmptyTrace(string form)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(form);
		TemplateSet set = CreateSet(["first", "second"], HOSTS, ADDRESSES);

		// Act
		ExtractResult result = RunForm(
			set,
			"host 1 a\n",
			Enum.Parse<InputForm>(form),
			Traced(limits: ExtractLimits.Default with { MaxInputChars = 3 }));

		// Assert
		Assert.False(result.Succeeded);
		Assert.NotNull(result.Trace);
		Assert.Empty(result.Trace.Lines);
		Assert.False(result.Trace.IsTruncated);
	}
}

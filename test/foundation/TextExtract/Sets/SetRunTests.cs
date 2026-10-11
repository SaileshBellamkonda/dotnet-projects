// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Shared.FormRuns;
using static GoldBull.TextExtract.Shared.TemplateBuilder;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Sets;

/// <summary>
/// Tests of what a template set reports when it runs (sections 3.11 and 8.6): failure with the diagnostic of the failing template,
/// the warnings of the templates that ran before it, statistics that are sums, the source of every diagnostic, the unnamed set,
/// and the vectors E.SETRUN-1 and E.SETRUN-2 through every input form.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "Test code: xUnit1030 forbids ConfigureAwait(false) in test methods.")]
public sealed class SetRunTests
{
	private static TemplateSet CreateSet(string[] templates, string[]? names)
	{
		TextExtractTemplate[] compiled = [.. templates.Select(static text => Compile(text))];
		TemplateSetResult created = TemplateSet.Create("set", compiled, names);
		Assert.True(created.Succeeded, "The set was not created: " + Describe(created.Diagnostics));
		Assert.NotNull(created.Set);
		return created.Set;
	}

	/// <summary>E.SETRUN-1: the second template aborts; the set fails with its diagnostic, the statistics are the sums over the templates that ran, and the source names the template.</summary>
	[Fact]
	public void Extract_ESetrun1_SecondTemplateAborts_FailsWithItsDiagnosticAndSummedStatistics()
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID_NAME, KEYED_ID_IP_ABORTING], ["first", "second"]);

		// Act & Assert
		EveryForm(
			set,
			"1 a\nx\n",
			AllForms(),
			result =>
			{
				AssertFailed(set, result, ["TX1001 2:0 (Source second)"], Stats(4, 1, 3, 2, 0));
				Assert.Equal("TX1001", result.Diagnostics[0].Code);
				Assert.Equal(DiagnosticSeverity.Error, result.Diagnostics[0].Severity);
				Assert.Equal("Extraction aborted by the rule at template line 6 in state 'Start' (boom): input line 2 is 'x'.", result.Diagnostics[0].Message);
			});
	}

	/// <summary>E.SETRUN-1: the failure reads as the example of section 8.2 of the TextExtract specification says, with the source and a colon in front.</summary>
	[Fact]
	public void Extract_ESetrun1_FailureDiagnostic_PrintsTheSourceInFront()
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID_NAME, KEYED_ID_IP_ABORTING], ["first", "second"]);

		// Act
		ExtractResult result = set.Extract("1 a\nx\n");

		// Assert
		Assert.Equal(
			"second: TX1001 Error at 2:0: Extraction aborted by the rule at template line 6 in state 'Start' (boom): input line 2 is 'x'.",
			Assert.Single(result.Diagnostics).ToString());
	}

	/// <summary>E.SETRUN-2: the warning of the first template (nothing matched) is kept, and the error of the failing template comes last.</summary>
	[Fact]
	public void Extract_ESetrun2_WarningOfAnEarlierTemplate_PrecedesTheError()
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID_NAME, KEYED_ID_IP_ABORTING], ["first", "second"]);

		// Act & Assert
		EveryForm(
			set,
			"x\n",
			AllForms(),
			result =>
			{
				AssertFailed(set, result, ["TX1010 0:0 (Source first)", "TX1001 1:0 (Source second)"], Stats(2, 1, 1, 0, 0));
				Assert.Equal(DiagnosticSeverity.Warning, result.Diagnostics[0].Severity);
				Assert.Equal("1 lines were read but no rule matched any of them.", result.Diagnostics[0].Message);
				Assert.Equal("Extraction aborted by the rule at template line 6 in state 'Start' (boom): input line 1 is 'x'.", result.Diagnostics[1].Message);
			});
	}

	/// <summary>The failure of the first template ends the run: the later templates do not run, so the statistics are those of the first alone.</summary>
	[Fact]
	public void Extract_FirstTemplateFails_LaterTemplatesDoNotRun()
	{
		// Arrange
		string aborting = OneRule(@"{{ID}}", @"ID `\d+` key") + "  match `x` then abort \"first fails\"\n";
		TemplateSet set = CreateSet([aborting, KEYED_ID_IP_ABORTING], ["first", "second"]);

		// Act & Assert
		EveryForm(
			set,
			"x\nx\n",
			AllForms(),
			result => AssertFailed(set, result, ["TX1001 1:0 (Source first)"], Stats(1, 0, 1, 0, 0)));
	}

	/// <summary>A failure in the third template keeps the warnings of the two before it, in template order, and sums the statistics of the three.</summary>
	[Fact]
	public void Extract_ThirdTemplateFails_KeepsTheEarlierWarningsInOrder()
	{
		// Arrange
		string quiet = OneRule(@"q\s+{{ID}}", @"ID `\d+` key");
		string matching = OneRule(@"m\s+{{ID}}", @"ID `\d+` key");
		string aborting = OneRule(@"a\s+{{ID}}", @"ID `\d+` key") + "  match `boom` then abort\n";
		TemplateSet set = CreateSet([quiet, matching, aborting], ["one", "two", "three"]);

		// Act & Assert
		EveryForm(
			set,
			"m 1\nboom\n",
			AllForms(),
			result => AssertFailed(
				set,
				result,
				["TX1010 0:0 (Source one)", "TX1001 2:0 (Source three)"],
				Stats(6, 4, 2, 1, 0)));
	}

	/// <summary>A set that succeeds reports the TX1010 warnings of its templates in template order, each with the name of its template.</summary>
	[Fact]
	public void Extract_SuccessWithSilentTemplates_ReportsTheirWarningsWithTheirSources()
	{
		// Arrange
		string baseTemplate = OneRule(@"b\s+{{ID}}", @"ID `\d+` key");
		string silentOne = OneRule(@"s\s+{{ID}}\s+{{X}}", @"ID `\d+` key", @"X `\S+`");
		string silentTwo = OneRule(@"t\s+{{ID}}\s+{{Y}}", @"ID `\d+` key", @"Y `\S+`");
		TemplateSet set = CreateSet([baseTemplate, silentOne, silentTwo], ["base", "one", "two"]);

		// Act & Assert
		EveryForm(
			set,
			"b 1\nb 2\n",
			AllForms(),
			result => AssertSucceeded(
				result,
				"""
				{"ID": "1", "X": "", "Y": ""}
				{"ID": "2", "X": "", "Y": ""}
				""",
				["TX1010 0:0 (Source one)", "TX1010 0:0 (Source two)"],
				Stats(6, 4, 2, 2, 0)));
	}

	/// <summary>In a set created without names the diagnostics of a run have no source.</summary>
	[Fact]
	public void Extract_UnnamedSet_DiagnosticsHaveNoSource()
	{
		// Arrange
		TemplateSet failing = CreateSet([KEYED_ID_NAME, KEYED_ID_IP_ABORTING], null);
		TemplateSet quiet = CreateSet([OneRule(@"b\s+{{ID}}", @"ID `\d+` key"), OneRule(@"s\s+{{ID}}\s+{{X}}", @"ID `\d+` key", @"X `\S+`")], null);

		// Act & Assert
		EveryForm(
			failing,
			"x\n",
			AllForms(),
			result => AssertFailed(failing, result, ["TX1010 0:0", "TX1001 1:0"], Stats(2, 1, 1, 0, 0)));
		EveryForm(
			quiet,
			"b 1\n",
			AllForms(),
			result => AssertSucceeded(result, """{"ID": "1", "X": ""}""", ["TX1010 0:0"]));
	}

	/// <summary>A set that fails still reports the columns of the set, and no record.</summary>
	[Fact]
	public void Extract_Failure_KeepsTheColumnsOfTheSet()
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID_NAME, KEYED_ID_IP_ABORTING], ["first", "second"]);

		// Act
		ExtractResult result = set.Extract("x\n");

		// Assert
		Assert.False(result.Succeeded);
		Assert.Empty(result.Records);
		Assert.Equal(["ID", "NAME", "IP"], result.FieldNames.ToArray());
	}

	/// <summary>The limit on the number of records is checked by each template, and the failure carries the name of that template.</summary>
	[Fact]
	public void Extract_RecordLimitExceededByTheFirstTemplate_FailsWithItsSource()
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID, KEYED_ID_TAG], ["first", "second"]);
		ExtractOptions options = With(ExtractLimits.Default with { MaxRecords = 1 });

		// Act & Assert
		EveryForm(
			set,
			"11\n22\n",
			AllForms(),
			result =>
			{
				AssertFailed(set, result, ["TX1004 2:0 (Source first)"], Stats(2, 0, 2, 1, 0));
				Assert.Equal("More than 1 records were produced.", result.Diagnostics[0].Message);
			},
			options);
	}

	/// <summary>The limit on the length of a line is checked by the first template, with the number of the offending line.</summary>
	[Fact]
	public void Extract_LineLimitExceeded_FailsWithTheFirstTemplateAsSource()
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID, KEYED_ID_TAG], ["first", "second"]);
		ExtractOptions options = With(ExtractLimits.Default with { MaxLineChars = 5 });

		// Act & Assert
		EveryForm(
			set,
			"11\ntoolongline\n33\n",
			StringForms(),
			result =>
			{
				AssertFailed(set, result, ["TX1003 2:0 (Source first)"], Stats(1, 0, 1, 1, 0));
				Assert.Equal("Input line 2 has 11 characters; the limit is 5.", result.Diagnostics[0].Message);
			},
			options);
		EveryForm(
			set,
			"11\ntoolongline\n33\n",
			ReaderForms(),
			result =>
			{
				AssertFailed(set, result, ["TX1003 2:0 (Source first)"], Stats(1, 0, 1, 1, 0));
				Assert.Equal("Input line 2 has more than 5 characters; the limit is 5.", result.Diagnostics[0].Message);
			},
			options);
	}

	/// <summary>The statistics of a successful set are the sums over the templates, whatever they are.</summary>
	[Fact]
	public void Extract_Success_StatisticsAreTheSumsOverTheTemplates()
	{
		// Arrange
		TemplateSet set = CreateSet([HOSTS, ADDRESSES], ["hosts", "addresses"]);

		// Act
		ExtractResult result = set.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT));
		ExtractResult hosts = Compile(HOSTS).Extract(Fence(HOSTS_AND_ADDRESSES_TEXT));
		ExtractResult addresses = Compile(ADDRESSES).Extract(Fence(HOSTS_AND_ADDRESSES_TEXT));

		// Assert
		Assert.Equal(
			new ExtractStatistics(
				hosts.Statistics.LinesRead + addresses.Statistics.LinesRead,
				hosts.Statistics.LinesUnmatched + addresses.Statistics.LinesUnmatched,
				hosts.Statistics.RuleMatches + addresses.Statistics.RuleMatches,
				hosts.Statistics.RecordsEmitted + addresses.Statistics.RecordsEmitted,
				hosts.Statistics.RecordsSuppressed + addresses.Statistics.RecordsSuppressed),
			result.Statistics);
	}

	/// <summary>The suppressed emits of every template are summed too.</summary>
	[Fact]
	public void Extract_SuppressedRecords_AreSummedOverTheTemplates()
	{
		// Arrange
		string required = """
			textextract 1
			field ID `\d+` key
			field NEED `\S+` required
			state Start
					match `i\s+{{ID}}`
					match `n\s+{{NEED}}`
					match `e` then emit
			""";
		TemplateSet set = CreateSet([required, OneRule(@"x\s+{{ID}}\s+{{Z}}", @"ID `\d+` key", @"Z `\S+`")], ["first", "second"]);

		// Act
		ExtractResult result = set.Extract("i 1\ne\nx 1 z\n");

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		Assert.Equal(1, result.Statistics.RecordsSuppressed);
		Assert.Empty(result.Records);
		Assert.Equal(Compile(required).Extract("i 1\ne\nx 1 z\n").Statistics.RecordsSuppressed, result.Statistics.RecordsSuppressed);
	}

	/// <summary>A set over an empty text succeeds with no record; each template that read no line reports nothing.</summary>
	[Fact]
	public void Extract_EmptyText_SucceedsWithNoRecordAndNoWarning()
	{
		// Arrange
		TemplateSet set = CreateSet([KEYED_ID_NAME, KEYED_ID_IP], ["first", "second"]);

		// Act & Assert
		EveryForm(
			set,
			string.Empty,
			AllForms(),
			result => AssertSucceeded(result, string.Empty, [], Stats(0, 0, 0, 0, 0)));
	}

	/// <summary>Empty lines are lines: every template sees them, so each counts them in <c>LinesRead</c>, whether the text came as a string or as a reader.</summary>
	[Fact]
	public void Extract_EmptyLines_AreSeenByEveryTemplateInEveryForm()
	{
		// Arrange
		TemplateSet set = CreateSet([HOSTS, ADDRESSES], ["hosts", "addresses"]);
		const string TEXT = "host 1 a\n\n\nip 1 10.0.0.1\n";

		// Act & Assert
		EveryForm(
			set,
			TEXT,
			AllForms(),
			result => AssertSucceeded(result, """{"ID": "1", "NAME": "a", "IP": ["10.0.0.1"]}""", [], Stats(8, 6, 2, 2, 0)));
	}

	/// <summary>Lines ended by LF, CR LF and a lone CR, and a last line without terminator, are the same lines for every form and every template.</summary>
	[Fact]
	public void Extract_MixedLineTerminators_GiveTheSameResultInEveryForm()
	{
		// Arrange
		TemplateSet set = CreateSet([HOSTS, ADDRESSES], ["hosts", "addresses"]);
		string text = Decode("host 1 a\\r\\nhost 2 b\\rip 1 10.0.0.1\\nip 2 10.0.0.2");

		// Act & Assert
		EveryForm(
			set,
			text,
			AllForms(),
			result => AssertSucceeded(
				result,
				"""
				{"ID": "1", "NAME": "a", "IP": ["10.0.0.1"]}
				{"ID": "2", "NAME": "b", "IP": ["10.0.0.2"]}
				""",
				[],
				Stats(8, 4, 4, 4, 0)));
	}

	/// <summary>A byte-order mark at the start of the text is part of the first line for every template and form.</summary>
	[Fact]
	public void Extract_LeadingByteOrderMark_IsPartOfTheFirstLineForEveryTemplate()
	{
		// Arrange
		TemplateSet set = CreateSet([HOSTS, ADDRESSES], ["hosts", "addresses"]);
		string text = "﻿host 1 a\nip 1 10.0.0.1\n";

		// Act & Assert
		EveryForm(
			set,
			text,
			AllForms(),
			result =>
			{
				Assert.True(result.Succeeded);
				Assert.Empty(result.Records);
				Assert.Equal(["TX1010 0:0 (Source hosts)"], Render(result.Diagnostics));
			});
	}

	/// <summary>The result of a set over a span is the result over the same text as a string; the span is copied, so the buffer may change afterwards.</summary>
	[Fact]
	public void Extract_Span_IsTheSameAsTheString()
	{
		// Arrange
		TemplateSet set = CreateSet([HOSTS, ADDRESSES], ["hosts", "addresses"]);
		char[] buffer = Fence(HOSTS_AND_ADDRESSES_TEXT).ToCharArray();

		// Act
		ExtractResult fromSpan = set.Extract(buffer.AsSpan());
		Array.Fill(buffer, 'z');
		ExtractResult fromString = set.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT));

		// Assert
		AssertSameResult(fromString, fromSpan);
		Assert.Equal(3, fromSpan.Records.Count);
		Assert.Equal("a", fromSpan.Records[0]["NAME"].Text);
	}

	/// <summary>The input forms that hand over a reader are checked as well for a set of one template, which streams it: the result is that of the template with the name as source.</summary>
	[Fact]
	public void Extract_SetOfOneTemplate_BehavesLikeTheTemplateWithItsNameAsSource()
	{
		// Arrange
		TextExtractTemplate template = Compile(KEYED_ID_IP_ABORTING);
		TemplateSet set = TemplateSet.Create("one", [template], ["only"]).Set!;

		// Act & Assert
		EveryForm(
			set,
			"1 a\nx\n",
			AllForms(),
			result =>
			{
				ExtractResult direct = template.Extract("1 a\nx\n");
				Assert.False(result.Succeeded);
				Assert.Equal(direct.Statistics, result.Statistics);
				Assert.Equal(["TX1001 2:0 (Source only)"], Render(result.Diagnostics));
				Assert.Equal(direct.Diagnostics[0].Message, result.Diagnostics[0].Message);
			});
	}

	/// <summary>The async form on a string reader gives the result of the synchronous form, also through the interface.</summary>
	[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The test is about the interface.")]
	[Fact]
	public async Task ExtractAsync_ThroughTheInterface_GivesTheResultOfTheSynchronousForm()
	{
		// Arrange
		TemplateSet set = CreateSet([HOSTS, ADDRESSES], ["hosts", "addresses"]);
		IExtractor extractor = set;
		using StringReader reader = new(Fence(HOSTS_AND_ADDRESSES_TEXT));

		// Act
		ExtractResult asynchronous = await extractor.ExtractAsync(reader);
		ExtractResult synchronous = set.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT));

		// Assert
		AssertSameResult(synchronous, asynchronous);
	}
}

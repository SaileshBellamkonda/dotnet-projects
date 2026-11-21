// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// Tests of what an outcome says besides its records: the empty parse of a template that matched, where a failed parse failed, what it warned about, what it read and the key fields, in codes, numbers
/// and template names only.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserOutcomeFactsTests
{
	private const string PLATFORM = "facts_os";

	private const string SECRET = "hunter2-s3cr3t";

	private const string CATALOG =
		"catalog 1\n"
		+ "entry `facts_os` `show items` uses items\n"
		+ "entry `facts_os` `show quiet` uses quiet\n"
		+ "entry `facts_os` `show never` uses never\n"
		+ "entry `facts_os` `show abort` uses aborting\n"
		+ "entry `facts_os` `show slow` uses slow\n"
		+ "entry `facts_os` `show typed` uses typed\n"
		+ "entry `facts_os` `show gone` uses absent\n"
		+ "entry `facts_os` `show broken` uses broken\n"
		+ "entry `facts_os` `show set-rows-never` uses rows, never\n"
		+ "entry `facts_os` `show set-never-rows` uses never, rows\n"
		+ "entry `facts_os` `show set-quiet-never` uses quiet, never\n"
		+ "entry `facts_os` `show set-rows-abort` uses rows, aborting_keyed\n"
		+ "entry `facts_os` `show blanks` uses blank_rows\n"
		+ "entry `facts_os` `show set-blank-rows` uses blank_only, rows\n";

	private static readonly Dictionary<string, string> _templates = new(StringComparer.Ordinal)
	{
		["items"] =
			"textextract 1\n"
			+ "field ID `\\S+` key\n"
			+ "field NAME `\\S+` required\n"
			+ "field AREA `\\S+` key\n"
			+ "state Start\n"
			+ "  match `item\\s+{{ID}}\\s+{{AREA}}\\s+{{NAME}}` then emit\n"
			+ "  match `part\\s+{{ID}}` then emit\n",
		["quiet"] =
			"textextract 1\n"
			+ "field ID `\\S+` key\n"
			+ "at-end discard\n"
			+ "state Start\n"
			+ "  match `row\\s+{{ID}}`\n",
		["blank_rows"] =
			"textextract 1\n"
			+ "field ID `\\S+` key\n"
			+ "at-end discard\n"
			+ "state Start\n"
			+ "  match `^\\s*$`\n"
			+ "  match `\\s*row\\s+{{ID}}`\n",
		["blank_only"] =
			"textextract 1\n"
			+ "field ID `\\S+` key\n"
			+ "at-end discard\n"
			+ "state Start\n"
			+ "  match `^\\s*$`\n",
		["never"] =
			"textextract 1\n"
			+ "field ID `\\S+` key\n"
			+ "field EXTRA `\\S+`\n"
			+ "state Start\n"
			+ "  match `NEVER\\s+{{ID}}\\s+{{EXTRA}}` then emit\n",
		["rows"] =
			"textextract 1\n"
			+ "field ID `\\S+` key\n"
			+ "state Start\n"
			+ "  match `row\\s+{{ID}}` then emit\n",
		["aborting"] =
			"textextract 1\n"
			+ "field NAME `\\S+`\n"
			+ "state Start\n"
			+ "  match `{{NAME}}\\s+ok\\s*$` then emit\n"
			+ "  match `.` then abort \"unexpected line\"\n",
		["aborting_keyed"] =
			"textextract 1\n"
			+ "field ID `\\S+` key\n"
			+ "state Start\n"
			+ "  match `row\\s+{{ID}}`\n"
			+ "  match `.` then abort \"unexpected line\"\n",
		["slow"] =
			"textextract 1\n"
			+ "field X `(a|aa)+`\n"
			+ "state S\n"
			+ "  match `{{X}}(?=b)`\n",
		["typed"] =
			"textextract 2\n"
			+ "field VALUE `\\S+` as int\n"
			+ "state Start\n"
			+ "  match `row\\s+{{VALUE}}` then emit\n",
		["broken"] = "textextract 4\n",
		["lost_state"] =
			"textextract 1\n"
			+ "field NAME `\\S+`\n"
			+ "state Start\n"
			+ "  match `{{NAME}}` then goto Nowhere\n",
	};

	private static TextExtractCliOutputParser Parser(ExtractOptions? options = null, TemplateOptions? templates = null) =>
		new(InMemoryTemplates.Provider(CATALOG, _templates, templates), options);

	private static ParseOutcome Parse(string command, string output) =>
		Parser().TryParse(PLATFORM, command, output, cancellationToken: TestContext.Current.CancellationToken);

	private static ParseOutcome ParseNamed(string templateName, string output) =>
		Parser().TryParse(PLATFORM, "not consulted", output, templateName: templateName, cancellationToken: TestContext.Current.CancellationToken);

	/// <summary>A template that matched a line and emitted no row is an empty parse: no records, no error and no failure.</summary>
	[Fact]
	public void TryParse_TemplateThatMatchesAndEmitsNoRow_IsEmptyWithoutErrorAndFailure()
	{
		// Act
		ParseOutcome outcome = Parse("show quiet", "row 1\n");

		// Assert
		Assert.Equal(ParseStatus.Empty, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.Null(outcome.Error);
		Assert.Null(outcome.Failure);
		Assert.Empty(outcome.Warnings);
		Assert.Equal(new ParseStatistics(1, 0, 1, 0, 0), outcome.Statistics);
		Assert.Equal(["id"], outcome.KeyFields);
	}

	/// <summary>A named template that matched and emitted no row is empty as a looked-up one is.</summary>
	[Fact]
	public void TryParse_NamedTemplateThatMatchesAndEmitsNoRow_IsEmpty()
	{
		// Act
		ParseOutcome outcome = ParseNamed("quiet", "row 1\n");

		// Assert
		Assert.Equal(ParseStatus.Empty, outcome.Status);
		Assert.Null(outcome.Error);
		Assert.Equal(["id"], outcome.KeyFields);
	}

	/// <summary>Blank lines say nothing about the device: a run whose rules matched only empty or white-space lines is a failed parse, as it was before an empty parse existed.</summary>
	/// <param name="output">The output.</param>
	/// <param name="matches">The number of rule matches of the run.</param>
	[Theory]
	[InlineData("\n\n\n", 3L)]
	[InlineData("  \n\t\n", 2L)]
	[InlineData("\u00a0\n", 1L)]
	[InlineData("unrelated\n\n", 1L)]
	public void TryParse_OnlyBlankLinesMatched_IsFailed(string output, long matches)
	{
		// Act
		ParseOutcome outcome = Parse("show blanks", output);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.Equal("The template 'blank_rows' produced no records.", outcome.Error);
		Assert.Null(outcome.Failure);
		Assert.Empty(outcome.Warnings);
		Assert.Empty(outcome.KeyFields);
		Assert.Equal(matches, Assert.IsType<ParseStatistics>(outcome.Statistics).RuleMatches);
	}

	/// <summary>One matched line that is not blank is enough, wherever the blank ones are and however much white space surrounds its text.</summary>
	/// <param name="output">The output.</param>
	[Theory]
	[InlineData("\nrow 1\n\n")]
	[InlineData("   row 1   \n")]
	[InlineData("row 1")]
	public void TryParse_ALineThatIsNotBlankMatched_IsEmpty(string output)
	{
		// Act
		ParseOutcome outcome = Parse("show blanks", output);

		// Assert
		Assert.Equal(ParseStatus.Empty, outcome.Status);
		Assert.Null(outcome.Error);
	}

	/// <summary>The first template of a set decides: a line that only a later template matched does not make the parse empty.</summary>
	[Fact]
	public void TryParse_SetWhoseFirstTemplateMatchedOnlyBlankLines_IsFailed()
	{
		// Act
		ParseOutcome outcome = Parse("show set-blank-rows", "\nrow 1\n");

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Warnings);
		Assert.Equal(new ParseStatistics(4, 2, 2, 1, 0), outcome.Statistics);
	}

	/// <summary>An output without a line is not an empty parse: nothing was read, so nothing says that the device has no such row. It has no diagnostic code, so no failure is named.</summary>
	[Fact]
	public void TryParse_OutputWithoutALine_IsFailedWithoutAFailureCode()
	{
		// Act
		ParseOutcome outcome = Parse("show quiet", string.Empty);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.NotNull(outcome.Error);
		Assert.Null(outcome.Failure);
		Assert.Empty(outcome.Warnings);
		Assert.Equal(new ParseStatistics(0, 0, 0, 0, 0), outcome.Statistics);
		Assert.Empty(outcome.KeyFields);
	}

	/// <summary>A template that matched no line stays a failure, and both the failure and the warning name the code and the template.</summary>
	[Fact]
	public void TryParse_TemplateThatMatchesNoLine_IsFailedNamingTheCodeAndTheTemplate()
	{
		// Act
		ParseOutcome outcome = Parse("show never", "row 1\nrow 2\n");

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Equal(new ParseFailure("TX1010", "never", 0, 0), outcome.Failure);
		Assert.Equal([new ParseWarning("TX1010", "never", 0)], outcome.Warnings);
		Assert.Equal(new ParseStatistics(2, 2, 0, 0, 0), outcome.Statistics);
		Assert.Empty(outcome.KeyFields);
	}

	/// <summary>The counters of a parse are those of the engine, each in its own member, and the key fields are lower case in the order of the template.</summary>
	[Fact]
	public void TryParse_ParsedOutput_CarriesTheCountersAndTheKeyFields()
	{
		// Arrange
		string output = "item 1 north alpha\nnoise\nnoise\nnoise\npart 9\npart 10\nitem 2 south beta\nitem 3 east gamma\nitem 4 west delta\n";

		// Act
		ParseOutcome outcome = Parse("show items", output);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(4, outcome.Records.Count);
		Assert.Null(outcome.Failure);
		Assert.Empty(outcome.Warnings);
		Assert.Equal(new ParseStatistics(LinesRead: 9, LinesUnmatched: 3, RuleMatches: 6, RecordsEmitted: 4, RecordsSuppressed: 2), outcome.Statistics);
		Assert.Equal(["id", "area"], outcome.KeyFields);
		Assert.All(outcome.KeyFields, key => Assert.True(outcome.Records[0].Values.ContainsKey(key)));
	}

	/// <summary>An abort names the code, the template, the line of the output and the line of the rule.</summary>
	/// <param name="templateName">The template name when the template is asked for by name, otherwise <see langword="null"/>.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("aborting")]
	public void TryParse_AbortingTemplate_NamesTheInputLineAndTheRuleLine(string? templateName)
	{
		// Act
		ParseOutcome outcome = Parser().TryParse(PLATFORM, "show abort", "a ok\nbad line\n", templateName: templateName, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Equal(new ParseFailure("TX1001", "aborting", 2, 5), outcome.Failure);
		Assert.Empty(outcome.Warnings);
		Assert.Equal(new ParseStatistics(2, 0, 2, 1, 0), outcome.Statistics);
		Assert.Empty(outcome.KeyFields);
	}

	/// <summary>In a set the failure names the template that failed, and the counters are the sums over the templates that ran.</summary>
	[Fact]
	public void TryParse_SetWhoseSecondTemplateAborts_NamesThatTemplateAndSumsTheCounters()
	{
		// Act
		ParseOutcome outcome = Parse("show set-rows-abort", "row 1\nbad line\n");

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Equal(new ParseFailure("TX1001", "aborting_keyed", 2, 5), outcome.Failure);
		Assert.Equal(new ParseStatistics(4, 1, 3, 1, 0), outcome.Statistics);
	}

	/// <summary>A match that exceeds the timeout names the line of the output and the line of the rule that was being tested.</summary>
	[Fact]
	public void TryParse_RuleThatExceedsTheMatchTimeout_NamesTheInputLineAndTheRuleLine()
	{
		// Arrange
		TextExtractCliOutputParser parser = Parser(templates: TemplateOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(100) });

		// Act
		ParseOutcome outcome = parser.TryParse(PLATFORM, "show slow", ParsingTemplates.SLOW_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(new ParseFailure("TX1005", "slow", 1, 4), outcome.Failure);
	}

	/// <summary>A line over the limit is named by its number; no rule is to blame.</summary>
	[Fact]
	public void TryParse_LineOverTheLimit_NamesTheInputLineAndNoRule()
	{
		// Arrange
		TextExtractCliOutputParser parser = Parser(new ExtractOptions { Limits = ExtractLimits.Default with { MaxLineChars = 10 } });

		// Act
		ParseOutcome outcome = parser.TryParse(PLATFORM, "show quiet", "row 1\nrow 123456789\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(new ParseFailure("TX1003", "quiet", 2, 0), outcome.Failure);
	}

	/// <summary>The abort quotes its line in the diagnostic of the engine; no member of the outcome holds it.</summary>
	[Fact]
	public void TryParse_SecretOnTheAbortingLine_IsInNoMemberOfTheOutcome()
	{
		// Act
		ParseOutcome outcome = Parse("show abort", "a ok\n" + SECRET + "\n");

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Equal(
			["Error", "Failure", "KeyFields", "Records", "Statistics", "Status", "Warnings"],
			typeof(ParseOutcome).GetProperties().Select(static property => property.Name).Order(StringComparer.Ordinal));
		Assert.DoesNotContain(SECRET, OutcomeSnapshot.Of(outcome), StringComparison.Ordinal);
		Assert.Empty(outcome.Records);
	}

	/// <summary>A text that is not valid for its type is a warning of a parse that succeeded: the code and the template, never the text.</summary>
	[Fact]
	public void TryParse_TextThatIsNotValidForItsType_IsAWarningWithoutTheText()
	{
		// Act
		ParseOutcome outcome = Parse("show typed", "row " + SECRET + "\n");

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal([new ParseWarning("TX1101", "typed", 0)], outcome.Warnings);
		Assert.Null(outcome.Failure);
		Assert.DoesNotContain(SECRET, string.Join('|', outcome.Warnings), StringComparison.Ordinal);
	}

	/// <summary>With strict types the same text fails the parse, and the failure names the code of the type.</summary>
	[Fact]
	public void TryParse_StrictTypes_NamesTheCodeOfTheType()
	{
		// Arrange
		TextExtractCliOutputParser parser = Parser(new ExtractOptions { StrictTypes = true });

		// Act
		ParseOutcome outcome = parser.TryParse(PLATFORM, "show typed", "row " + SECRET + "\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(new ParseFailure("TX1102", "typed", 0, 0), outcome.Failure);
		Assert.DoesNotContain(SECRET, OutcomeSnapshot.Of(outcome), StringComparison.Ordinal);
	}

	/// <summary>A later template of a set that matches nothing does not fail the parse; its warning names it.</summary>
	[Fact]
	public void TryParse_SetWhoseSecondTemplateMatchesNothing_IsParsedWithAWarningNamingIt()
	{
		// Act
		ParseOutcome outcome = Parse("show set-rows-never", "row 1\n");

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal([new ParseWarning("TX1010", "never", 0)], outcome.Warnings);
		Assert.Equal(new ParseStatistics(2, 1, 1, 1, 0), outcome.Statistics);
		Assert.Equal(["id"], outcome.KeyFields);
	}

	/// <summary>Only the first template of a set decides between empty and failed: it matched, so a later one that matched nothing leaves the parse empty.</summary>
	[Fact]
	public void TryParse_SetWhoseFirstTemplateMatchesWithoutARow_IsEmptyThoughTheSecondMatchesNothing()
	{
		// Act
		ParseOutcome outcome = Parse("show set-quiet-never", "row 1\n");

		// Assert
		Assert.Equal(ParseStatus.Empty, outcome.Status);
		Assert.Equal([new ParseWarning("TX1010", "never", 0)], outcome.Warnings);
		Assert.Equal(new ParseStatistics(2, 1, 1, 0, 0), outcome.Statistics);
		Assert.Null(outcome.Failure);
	}

	/// <summary>The first template of a set matched nothing: the parse failed, whatever the later templates read.</summary>
	[Fact]
	public void TryParse_SetWhoseFirstTemplateMatchesNothing_IsFailedThoughTheSecondMatches()
	{
		// Act
		ParseOutcome outcome = Parse("show set-never-rows", "row 1\n");

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Equal(new ParseFailure("TX1010", "never", 0, 0), outcome.Failure);
		Assert.Equal(new ParseStatistics(2, 1, 1, 1, 0), outcome.Statistics);
		Assert.Contains("'never:rows' produced no records (TX1010", outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>A template that cannot be loaded is named with the code of the problem; the line of a catalog or of a template is not a line of the output.</summary>
	/// <param name="command">The command of the entry.</param>
	/// <param name="code">The code of the first error.</param>
	/// <param name="template">The template the error belongs to.</param>
	[Theory]
	[InlineData("show gone", "TX2014", "absent")]
	[InlineData("show broken", "TX2015", "broken")]
	public void TryParse_EntryThatCannotBeBuilt_NamesTheCodeAndTheTemplateWithoutLines(string command, string code, string template)
	{
		// Act
		ParseOutcome outcome = Parse(command, "row 1\n");

		// Assert
		Assert.Equal(new ParseFailure(code, template, 0, 0), outcome.Failure);
		Assert.Null(outcome.Statistics);
		Assert.Empty(outcome.Warnings);
	}

	/// <summary>A named template with errors is named with the code of its first error.</summary>
	[Fact]
	public void TryParse_NamedTemplateWithErrors_NamesTheCodeAndTheTemplateWithoutLines()
	{
		// Act
		ParseOutcome outcome = ParseNamed("lost_state", "row 1\n");

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Equal(new ParseFailure("TX0220", "lost_state", 0, 0), outcome.Failure);
		Assert.Null(outcome.Statistics);
	}

	/// <summary>A provider need not name a template in its diagnostics; the name that was asked for stands in.</summary>
	[Fact]
	public void TryParse_NamedTemplateWhoseDiagnosticsHaveNoSource_NamesTheTemplateThatWasAskedFor()
	{
		// Arrange
		TextExtractCliOutputParser parser = new(new UnnamedSourceProvider());

		// Act
		ParseOutcome outcome = parser.TryParse(PLATFORM, "not consulted", "row 1\n", templateName: "asked_for", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(new ParseFailure("TX0220", "asked_for", 0, 0), outcome.Failure);
	}

	/// <summary>A command without a template has nothing to say: no template ran.</summary>
	[Fact]
	public void TryParse_CommandWithoutATemplate_HasNoFacts()
	{
		// Act
		ParseOutcome outcome = Parse("show nothing-like-it", "row 1\n");

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Null(outcome.Failure);
		Assert.Null(outcome.Statistics);
		Assert.Empty(outcome.Warnings);
		Assert.Empty(outcome.KeyFields);
	}

	/// <summary>The list members of an outcome refuse <see langword="null"/>: a consumer never has to test them.</summary>
	[Fact]
	public void ParseOutcome_NullListMember_IsRefused()
	{
		// Act & Assert
		_ = Assert.Throws<ArgumentNullException>(static () => new ParseOutcome(ParseStatus.Empty, []) { Warnings = null! });
		_ = Assert.Throws<ArgumentNullException>(static () => new ParseOutcome(ParseStatus.Empty, []) { KeyFields = null! });
	}

	/// <summary>A source that cannot be used has no diagnostic code, so no failure is named.</summary>
	[Fact]
	public void TryParse_UnusableSource_HasNoFailureCode()
	{
		// Arrange
		TextExtractCliOutputParser parser = new(new FaultingTemplateProvider(static () => new IOException("unreadable")));

		// Act
		ParseOutcome outcome = parser.TryParse(PLATFORM, "show quiet", "row 1\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Null(outcome.Failure);
		Assert.Null(outcome.Statistics);
	}

	/// <summary>A provider that reads its template without a source name, as a provider over the engine alone does.</summary>
	private sealed class UnnamedSourceProvider : ITextExtractTemplateProvider
	{
		public LibraryLookup? Find(string platform, string command) => null;

		public TemplateParseResult GetTemplate(string name) => TextExtractTemplate.Parse(_templates["lost_state"]);
	}
}

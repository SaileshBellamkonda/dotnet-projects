// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// Tests of the outcomes that give no record: an entry that cannot be built, an extraction that fails (an abort, a limit, a timeout), an extraction
/// without a record, a command without an entry, and a catalog match that times out. The error text of a failure names the template and the diagnostic codes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserFailureTests
{
	private static ParseOutcome Parse(string template, string output, TemplateOptions? options = null) =>
		InMemoryTemplates.Parser(options).TryParse(ParsingTemplates.PLATFORM, "show " + template, output);

	private static void AssertFailed(ParseOutcome outcome)
	{
		Assert.Equal(ParseStatus.Failed, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.False(string.IsNullOrWhiteSpace(outcome.Error));
	}

	/// <summary>A template that aborts fails the parse; the error text names the template and the code and holds nothing of the output.</summary>
	[Fact]
	public void TryParse_TemplateThatAborts_IsFailedWithTheCodeAndWithoutTheOutput()
	{
		// Arrange
		string output = "a ok\n" + ParsingTemplates.SECRET + "\nb ok\n";

		// Act
		ParseOutcome outcome = Parse("abort", output);

		// Assert
		AssertFailed(outcome);
		Assert.Contains(ParsingTemplates.ABORTING, outcome.Error, StringComparison.Ordinal);
		Assert.Contains(DiagnosticCodes.TX1001, outcome.Error, StringComparison.Ordinal);
		Assert.DoesNotContain(ParsingTemplates.SECRET, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>An extraction that finds no record because no rule matched any line fails the parse, and the error text mentions that cause.</summary>
	[Fact]
	public void TryParse_NoRuleMatchedAnyLine_IsFailedNamingTheTemplateAndTheCause()
	{
		// Arrange & Act
		ParseOutcome outcome = Parse("unmatched", "unrelated text\nmore text\n");

		// Assert
		AssertFailed(outcome);
		Assert.Contains(ParsingTemplates.UNMATCHED, outcome.Error, StringComparison.Ordinal);
		Assert.Contains(DiagnosticCodes.TX1010, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>An extraction whose rules matched but emitted nothing is an empty parse, not a failure: it has no error text.</summary>
	[Fact]
	public void TryParse_RulesMatchedButNoRecordWasEmitted_IsEmptyWithoutError()
	{
		// Arrange & Act
		ParseOutcome outcome = Parse("quiet", "something\n");

		// Assert
		Assert.Equal(ParseStatus.Empty, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.Null(outcome.Error);
	}

	/// <summary>An empty output has no record and fails the parse.</summary>
	[Fact]
	public void TryParse_EmptyOutput_IsFailedNamingTheTemplate()
	{
		// Arrange & Act
		ParseOutcome outcome = Parse("interfaces", string.Empty);

		// Assert
		AssertFailed(outcome);
		Assert.Contains(ParsingTemplates.INTERFACES, outcome.Error, StringComparison.Ordinal);
		Assert.DoesNotContain(DiagnosticCodes.TX1010, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>A line longer than the limit of the engine fails the parse with the code of the limit, and the line is not quoted.</summary>
	[Fact]
	public void TryParse_LineOverTheLimit_IsFailedWithTheCodeOfTheLimit()
	{
		// Arrange
		string output = "eth0 is up\n" + ParsingTemplates.SECRET + new string('x', 70_000) + "\n";

		// Act
		ParseOutcome outcome = Parse("interfaces", output);

		// Assert
		AssertFailed(outcome);
		Assert.Contains(DiagnosticCodes.TX1003, outcome.Error, StringComparison.Ordinal);
		Assert.DoesNotContain(ParsingTemplates.SECRET, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>More records than the limit of the engine fail the parse with the code of the limit, and no record is returned.</summary>
	[Fact]
	public void TryParse_MoreRecordsThanTheLimit_IsFailedWithTheCodeOfTheLimit()
	{
		// Arrange
		string output = string.Concat(Enumerable.Repeat("x\n", 100_001));

		// Act
		ParseOutcome outcome = Parse("many", output);

		// Assert
		AssertFailed(outcome);
		Assert.Contains(DiagnosticCodes.TX1004, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>A rule that exceeds the match timeout of the templates fails the parse with the code of the timeout.</summary>
	[Fact]
	public void TryParse_RuleThatExceedsTheMatchTimeout_IsFailedWithTheCodeOfTheTimeout()
	{
		// Arrange
		TemplateOptions options = TemplateOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(100) };

		// Act
		ParseOutcome outcome = Parse("slow", ParsingTemplates.SLOW_OUTPUT, options);

		// Assert
		AssertFailed(outcome);
		Assert.Contains(DiagnosticCodes.TX1005, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>An entry that names a template the source lacks cannot be built: the parse fails with the code of the missing template.</summary>
	[Fact]
	public void TryParse_EntryWithAMissingTemplate_IsFailedWithTheCodeOfTheMissingTemplate()
	{
		// Arrange & Act
		ParseOutcome outcome = Parse("missing", "x\n");

		// Assert
		AssertFailed(outcome);
		Assert.Contains(DiagnosticCodes.TX2014, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>An entry whose template has errors cannot be built: the parse fails with the code of the failed template and the code of the error.</summary>
	[Fact]
	public void TryParse_EntryWithATemplateThatHasErrors_IsFailedWithTheCodesOfTheErrors()
	{
		// Arrange & Act
		ParseOutcome outcome = Parse("broken", "x\n");

		// Assert
		AssertFailed(outcome);
		Assert.Contains(DiagnosticCodes.TX2015, outcome.Error, StringComparison.Ordinal);
		Assert.Contains(DiagnosticCodes.TX0003, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>An entry of several templates fails as a whole when one of its templates is missing.</summary>
	[Fact]
	public void TryParse_SetWithAMissingSecondTemplate_IsFailed()
	{
		// Arrange & Act
		ParseOutcome outcome = Parse("half", ParsingTemplates.JOINED_OUTPUT);

		// Assert
		AssertFailed(outcome);
		Assert.Contains(DiagnosticCodes.TX2014, outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>A command that no entry covers is <see cref="ParseStatus.TemplateNotFound"/> and not a failure.</summary>
	[Fact]
	public void TryParse_CommandWithoutAnEntry_IsTemplateNotFound()
	{
		// Arrange & Act
		ParseOutcome outcome = Parse("nothing-like-it", "x\n");

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Empty(outcome.Records);
	}

	/// <summary>
	/// A catalog match that exceeds the timeout of the catalog is reported as a failed parse and does not throw out of the parser; the command that
	/// was being matched is not in the error text.
	/// </summary>
	[Fact]
	public void TryParse_CatalogMatchThatTimesOut_IsFailedAndDoesNotThrow()
	{
		// Arrange
		CatalogParseResult catalog = TemplateCatalog.Parse("catalog 1\nentry `p` `(a|aa)+(?=b)` uses t\n", CatalogOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(100) });
		TextExtractCliOutputParser parser = new(new LibraryTemplateProvider(new TemplateLibrary(catalog.Catalog!, static _ => null)));
		string command = new string('a', 50) + "c";

		// Act
		ParseOutcome outcome = parser.TryParse("p", command, "x\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertFailed(outcome);
		Assert.DoesNotContain("aaaa", outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>The first entry that matches decides: a failed parse does not fall through to a later entry of the same command.</summary>
	[Fact]
	public void TryParse_FailedFirstEntry_DoesNotFallThroughToALaterEntry()
	{
		// Arrange
		Dictionary<string, string> templates = new(StringComparer.Ordinal)
		{
			["first"] = ParsingTemplates.TEMPLATES[ParsingTemplates.UNMATCHED],
			["second"] = ParsingTemplates.TEMPLATES[ParsingTemplates.INTERFACES],
		};
		TextExtractCliOutputParser parser = new(InMemoryTemplates.Provider("catalog 1\nentry `p` `c` uses first\nentry `p` `c` uses second\n", templates));

		// Act
		ParseOutcome outcome = parser.TryParse("p", "c", ParsingTemplates.INTERFACES_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertFailed(outcome);
		Assert.Contains("first", outcome.Error, StringComparison.Ordinal);
	}

	private static ParseOutcome ParseWithLimits(ExtractLimits limits, string? templateName = null) =>
		new TextExtractCliOutputParser(InMemoryTemplates.Provider(), new ExtractOptions { Limits = limits })
			.TryParse(ParsingTemplates.PLATFORM, "show interfaces", ParsingTemplates.INTERFACES_OUTPUT, templateName: templateName);

	/// <summary>More records than the record limit of the options fail the parse with the code of the limit, and no line of the output is quoted.</summary>
	[Fact]
	public void TryParse_MoreRecordsThanTheLimitOfTheOptions_IsFailedWithTheCodeOfTheLimit()
	{
		// Arrange & Act
		ParseOutcome outcome = ParseWithLimits(ExtractLimits.Default with { MaxRecords = 1 });

		// Assert
		AssertFailed(outcome);
		Assert.Contains("TX1004", outcome.Error, StringComparison.Ordinal);
		Assert.DoesNotContain("eth", outcome.Error, StringComparison.Ordinal);
		Assert.DoesNotContain("10.0.0", outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>As many records as the record limit of the options allows are parsed.</summary>
	[Fact]
	public void TryParse_AsManyRecordsAsTheLimitOfTheOptions_IsParsed()
	{
		// Arrange & Act
		ParseOutcome outcome = ParseWithLimits(ExtractLimits.Default with { MaxRecords = 2 });

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(2, outcome.Records.Count);
	}

	/// <summary>The line limit and the input limit of the options apply too, each with its own code.</summary>
	/// <param name="maxLineChars">The line limit.</param>
	/// <param name="maxInputChars">The input limit.</param>
	/// <param name="code">The code that the error text names.</param>
	[Theory]
	[InlineData(5, 1_000, "TX1003")]
	[InlineData(1_000, 10, "TX1002")]
	public void TryParse_TextOverALineOrInputLimitOfTheOptions_IsFailedWithTheCodeOfThatLimit(int maxLineChars, int maxInputChars, string code)
	{
		// Arrange & Act
		ParseOutcome outcome = ParseWithLimits(ExtractLimits.Default with { MaxLineChars = maxLineChars, MaxInputChars = maxInputChars });

		// Assert
		AssertFailed(outcome);
		Assert.Contains(code, outcome.Error, StringComparison.Ordinal);
		Assert.DoesNotContain("eth", outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>The limits of the options apply to a template that is asked for by name as they do to a lookup.</summary>
	[Fact]
	public void TryParse_NamedTemplateOverTheRecordLimit_IsFailedWithTheCodeOfTheLimit()
	{
		// Arrange & Act
		ParseOutcome outcome = ParseWithLimits(ExtractLimits.Default with { MaxRecords = 1 }, ParsingTemplates.INTERFACES);

		// Assert
		AssertFailed(outcome);
		Assert.Contains("TX1004", outcome.Error, StringComparison.Ordinal);
	}

	/// <summary>A text that is not valid for its type is kept as text by default; with strict types it fails the parse with the code of the type, and the text is not quoted.</summary>
	/// <param name="strictTypes">Whether the options make the types strict.</param>
	/// <param name="expected">The status of the outcome.</param>
	[Theory]
	[InlineData(false, ParseStatus.Parsed)]
	[InlineData(true, ParseStatus.Failed)]
	public void TryParse_TextThatIsNotValidForItsType_FailsOnlyWithStrictTypes(bool strictTypes, ParseStatus expected)
	{
		// Arrange
		TextExtractCliOutputParser parser = new(TypedTemplates.SingleTypeProvider("int"), new ExtractOptions { StrictTypes = strictTypes });

		// Act
		ParseOutcome outcome = parser.TryParse(TypedTemplates.PLATFORM, "show one", "row zzqx\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(expected, outcome.Status);
		if (strictTypes)
		{
			Assert.Contains("TX1102", outcome.Error, StringComparison.Ordinal);
			Assert.DoesNotContain("zzqx", outcome.Error, StringComparison.Ordinal);
		}
		else
		{
			Assert.Equal("zzqx", Assert.Single(outcome.Records).Values["value"]);
		}
	}
}

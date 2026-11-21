// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Parsing;

namespace GoldBull.NetTiller.Templates.TextExtract.Suggestion;

/// <summary>
/// Tests of the fallback for text without a shape, of the check that the suggester makes on its own suggestion, and of the diagnostics that it returns.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateSuggesterChecksTests
{
	/// <summary>Text without a table or key and value lines is suggested as one record for each non-blank line, and the text of the suggestion is pinned.</summary>
	[Fact]
	public void Suggest_FreeText_SuggestsOneRecordForEachNonBlankLine()
	{
		// Arrange
		string sample = "System image file is x\n\nBackplane serial FOC1\n   \nUp\n";
		string[] expectedLines =
		[
			"textextract 2",
			"",
			"# Suggested from a sample: no table or block of key and value lines was recognized; one record per non-blank line.",
			@"field LINE `.*\S`",
			"",
			"state Start",
			@"  match `\s*{{LINE}}\s*$` then emit",
			"",
		];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.Equal(string.Join('\n', expectedLines), suggestion.Source);
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 3);
		Assert.Equal("Backplane serial FOC1", template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records[1]["LINE"].Text);
	}

	/// <summary>Separator lines are lines of text like any other when the sample has no table to give them a meaning.</summary>
	[Fact]
	public void Suggest_FreeTextWithASeparator_CountsTheSeparatorAsALine()
	{
		// Arrange
		string sample = "Report\n------\nDone\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 3);
	}

	/// <summary>An empty sample, and a sample of blank lines, give a template that parses and extracts nothing, so it does not extract the sample.</summary>
	/// <param name="sample">The sample.</param>
	[Theory]
	[InlineData("")]
	[InlineData("\n\n")]
	[InlineData("  \r\n\t\r\n")]
	public void Suggest_SampleWithoutText_GivesAValidTemplateThatExtractsNothing(string sample)
	{
		// Arrange
		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.False(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		Assert.Contains("field LINE ", suggestion.Source, StringComparison.Ordinal);
		Assert.DoesNotContain(suggestion.Diagnostics, static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Error);
		Assert.Empty(suggestion.Template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records);
	}

	/// <summary>A template that the engine refuses is returned as text with the errors of reading, no template and no claim to extract the sample.</summary>
	[Fact]
	public void Suggest_HeaderWordTooLongForARule_ReturnsTheErrorsOfReading()
	{
		// Arrange
		string sample = new string('a', 5000) + " b\nx 1\ny 2\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.Null(suggestion.Template);
		Assert.False(suggestion.ExtractsSample);
		Assert.False(string.IsNullOrEmpty(suggestion.Source));
		Assert.Contains(suggestion.Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Equal(TextExtractTemplate.Parse(suggestion.Source).Diagnostics, suggestion.Diagnostics);
	}

	/// <summary>An extraction that fails (a line longer than the limit of the engine) is reported in the diagnostics, and the suggestion does not claim to extract the sample.</summary>
	[Fact]
	public void Suggest_LineLongerThanTheEngineAccepts_ReportsTheFailedExtraction()
	{
		// Arrange
		string sample = "Key: " + new string('x', 70_000) + "\nOther: 1\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.False(suggestion.ExtractsSample);
		Assert.Contains(suggestion.Diagnostics, static diagnostic => diagnostic.Code == DiagnosticCodes.TX1003);
	}

	/// <summary>A row that another rule of the template takes (here the separator rule) is a row of the sample that is not a record, so the suggestion does not claim to extract the sample.</summary>
	[Fact]
	public void Suggest_RowThatTheSeparatorRuleTakes_DoesNotExtractTheSample()
	{
		// Arrange
		string sample = "Port Status\n---- ------\nEt1 up\n- -\nEt2 down\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.False(suggestion.ExtractsSample);
		Assert.DoesNotContain(suggestion.Diagnostics, static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Error);
		Assert.Equal(2, suggestion.Template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records.Count);
	}

	/// <summary>The diagnostics are the findings of reading, then those of the linter, then those of the run: here the run warns that no line matched.</summary>
	[Fact]
	public void Suggest_Diagnostics_AreReadingThenLinterThenRun()
	{
		// Arrange
		string sample = "\n\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.NotNull(suggestion.Template);
		TemplateParseResult parsed = TextExtractTemplate.Parse(suggestion.Source);
		Diagnostic[] expected =
		[
			.. parsed.Diagnostics,
			.. TemplateLinter.Lint(suggestion.Template, TestContext.Current.CancellationToken),
			.. suggestion.Template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Diagnostics,
		];
		Assert.Equal(expected, suggestion.Diagnostics);
		Assert.Contains(suggestion.Diagnostics, static diagnostic => diagnostic.Code == DiagnosticCodes.TX1010);
	}

	/// <summary>A clean suggestion has no diagnostic above information.</summary>
	[Fact]
	public void Suggest_CleanSuggestion_HasNoDiagnosticAboveInformation()
	{
		// Arrange
		string sample = SuggestionSamples.Read(SuggestionSamples.OSPF_NEIGHBOR);

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.DoesNotContain(suggestion.Diagnostics, static diagnostic => diagnostic.Severity > DiagnosticSeverity.Info);
	}

	/// <summary>The suggestion of every recorded output and every shape reads, lints and extracts without a warning, in both format versions.</summary>
	/// <param name="inferTypes">Whether types are inferred.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Suggest_EveryRecordedOutput_ExtractsCleanlyInBothFormatVersions(bool inferTypes)
	{
		// Arrange
		TemplateSuggestionOptions options = new() { InferTypes = inferTypes };
		string[] samples =
		[
			SuggestionSamples.Read(SuggestionSamples.OSPF_NEIGHBOR),
			SuggestionSamples.Read(SuggestionSamples.MODULE),
			SuggestionSamples.Read(SuggestionSamples.XR_VERSION),
			SuggestionSamples.Read(SuggestionSamples.BGP_SUMMARY),
			SuggestionSamples.Read(SuggestionSamples.PORT_MONITOR),
			BundleSamples.SHOW_VERSION,
			SuggestionSamples.INTERFACE_BLOCKS,
			SuggestionSamples.REPEATED_KEY,
			SuggestionSamples.TYPED_TABLE,
		];

		// Act
		// Assert
		foreach (string sample in samples)
		{
			TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample, options);
			Assert.True(suggestion.ExtractsSample);
			Assert.DoesNotContain(suggestion.Diagnostics, static diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning);
			Assert.Equal(inferTypes ? 2 : 1, suggestion.Template?.FormatVersion);
		}
	}
}

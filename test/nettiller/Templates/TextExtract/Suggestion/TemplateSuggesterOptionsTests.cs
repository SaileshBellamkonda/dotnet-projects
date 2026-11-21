// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Suggestion;

/// <summary>
/// Tests of the options, the arguments, the determinism of the suggester and its reading of line terminators.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateSuggesterOptionsTests
{
	/// <summary>Without type inference the suggestion is a template of format version 1 whose fields are all text, and the text pins the difference.</summary>
	[Fact]
	public void Suggest_WithoutTypeInference_SuggestsFormatVersionOneWithTextColumns()
	{
		// Arrange
		string sample = SuggestionSamples.Read(SuggestionSamples.OSPF_NEIGHBOR);
		TemplateSuggestionOptions options = new() { InferTypes = false };
		string[] expectedLines =
		[
			"textextract 1",
			"",
			"# Suggested from a sample: one record per table row; columns: 6.",
			@"field ADDRESS   `\S+`",
			@"field INTERFACE `\S+`",
			@"field STATE     `\S+`",
			@"field ID        `\S+`",
			@"field PRI       `\S+`",
			@"field DEAD      `\S+`",
			"",
			"state Start",
			@"  match `\s*Address\s+Interface\s+State\s+ID\s+Pri\s+Dead\s*$` then goto Table",
			"",
			"state Table",
			@"  match `\s*Address\s+Interface\s+State\s+ID\s+Pri\s+Dead\s*$`",
			@"  match `\s*{{ADDRESS}}\s+{{INTERFACE}}\s+{{STATE}}\s+{{ID}}\s+{{PRI}}\s+{{DEAD}}\s*$` then emit",
			"",
		];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample, options);

		// Assert
		Assert.Equal(string.Join('\n', expectedLines), suggestion.Source);
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Equal(1, template.FormatVersion);
		Assert.All(SuggestionAssertions.TypesOf(template), static type => Assert.Equal(FieldType.Text, type));
	}

	/// <summary>Without type inference a key and value suggestion is a template of format version 1 too, collect fields included.</summary>
	[Fact]
	public void Suggest_KeyValueWithoutTypeInference_SuggestsFormatVersionOne()
	{
		// Arrange
		string sample = SuggestionSamples.REPEATED_KEY;

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample, new TemplateSuggestionOptions { InferTypes = false });

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 1);
		Assert.Equal(1, template.FormatVersion);
		Assert.DoesNotContain(" as ", suggestion.Source, StringComparison.Ordinal);
	}

	/// <summary>The default options infer types, and a null options argument means the defaults.</summary>
	[Fact]
	public void Suggest_NullOptions_UsesTheDefaults()
	{
		// Arrange
		string sample = SuggestionSamples.EQUALS_KEYS;

		// Act
		TemplateSuggestion withNull = TemplateSuggester.Suggest(sample, null);
		TemplateSuggestion withDefaults = TemplateSuggester.Suggest(sample, new TemplateSuggestionOptions());

		// Assert
		Assert.Equal(withDefaults.Source, withNull.Source);
		Assert.Equal(2, withNull.Template?.FormatVersion);
		Assert.True(new TemplateSuggestionOptions().InferTypes);
		Assert.Equal(TemplateSuggestionOptions.DEFAULT_MAX_SAMPLE_CHARS, new TemplateSuggestionOptions().MaxSampleChars);
	}

	/// <summary>A null sample is refused.</summary>
	[Fact]
	public void Suggest_NullSample_Throws()
	{
		// Arrange
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(static () => TemplateSuggester.Suggest((string)null!));

		// Assert
		Assert.Equal("sample", exception.ParamName);
	}

	/// <summary>A bound that is not positive is refused before the sample is read.</summary>
	/// <param name="bound">The bound.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void Suggest_MaxSampleCharsNotPositive_Throws(int bound)
	{
		// Arrange
		TemplateSuggestionOptions options = new() { MaxSampleChars = bound };

		// Act
		ArgumentOutOfRangeException exception = Assert.Throws<ArgumentOutOfRangeException>(() => TemplateSuggester.Suggest("a: 1\n", options));

		// Assert
		Assert.Equal("options", exception.ParamName);
	}

	/// <summary>A sample over the bound is refused, and a sample of exactly the bound is accepted.</summary>
	[Fact]
	public void Suggest_SampleOverTheBound_ThrowsAndTheBoundItselfPasses()
	{
		// Arrange
		TemplateSuggestionOptions options = new() { MaxSampleChars = 20 };
		string atBound = new string('a', 10) + ": " + new string('b', 8);
		string overBound = atBound + "c";

		// Act
		TemplateSuggestion accepted = TemplateSuggester.Suggest(atBound, options);
		ArgumentException exception = Assert.Throws<ArgumentException>(() => TemplateSuggester.Suggest(overBound, options));

		// Assert
		Assert.NotNull(accepted.Template);
		Assert.Equal("sample", exception.ParamName);
	}

	/// <summary>The same sample always gives the same text and the same diagnostics.</summary>
	[Fact]
	public void Suggest_SameSampleTwice_GivesTheSameSuggestion()
	{
		// Arrange
		string sample = SuggestionSamples.Read(SuggestionSamples.BGP_SUMMARY);

		// Act
		TemplateSuggestion first = TemplateSuggester.Suggest(sample);
		TemplateSuggestion second = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.Equal(first.Source, second.Source);
		Assert.Equal(first.Diagnostics, second.Diagnostics);
		Assert.Equal(first.ExtractsSample, second.ExtractsSample);
	}

	/// <summary>The terminators LF, CR LF and a lone CR split lines as the engine does, and give the same suggestion.</summary>
	/// <param name="sample">The sample with LF terminators.</param>
	[Theory]
	[InlineData("Port Status Vlan\nEt1 up 10\nEt2 down 20\n")]
	[InlineData("Host: sw1\nSite: lab\n")]
	[InlineData("Report\n\nDone")]
	public void Suggest_AnyLineTerminator_GivesTheSameSource(string sample)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(sample);
		string crLf = sample.Replace("\n", "\r\n", StringComparison.Ordinal);
		string cr = sample.Replace("\n", "\r", StringComparison.Ordinal);

		// Act
		string expected = TemplateSuggester.Suggest(sample).Source;

		// Assert
		Assert.Equal(expected, TemplateSuggester.Suggest(crLf).Source);
		Assert.Equal(expected, TemplateSuggester.Suggest(cr).Source);
	}

	/// <summary>The recorded output with CR LF terminators is suggested like the same text with LF terminators, and extracts all its rows.</summary>
	[Fact]
	public void Suggest_RecordedOutputWithCarriageReturns_ExtractsItsRows()
	{
		// Arrange
		string lf = SuggestionSamples.Read(SuggestionSamples.OSPF_NEIGHBOR).Replace("\r\n", "\n", StringComparison.Ordinal);
		string crLf = lf.Replace("\n", "\r\n", StringComparison.Ordinal);

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(crLf);

		// Assert
		SuggestionAssertions.AssertExtractsCleanly(suggestion, crLf, 2);
		Assert.Equal(TemplateSuggester.Suggest(lf).Source, suggestion.Source);
	}

	/// <summary>The suggestion of a sample does not hold the values of the sample: only the header and the keys are copied into the text.</summary>
	[Fact]
	public void Suggest_Sample_DoesNotCopyValuesIntoTheTemplate()
	{
		// Arrange
		string sample = "Secret: hunter2\nToken: abc123xyz\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.DoesNotContain("hunter2", suggestion.Source, StringComparison.Ordinal);
		Assert.DoesNotContain("abc123xyz", suggestion.Source, StringComparison.Ordinal);
		Assert.Contains("Secret", suggestion.Source, StringComparison.Ordinal);
	}
}

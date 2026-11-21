// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Suggestion;

/// <summary>
/// Checks that every suggestion test makes on a suggestion, so that a suggestion is judged by the engine and not by the suggester's own view of the sample.
/// </summary>
internal static class SuggestionAssertions
{
	/// <summary>
	/// Asserts that a suggestion reads without warning or error, passes the linter without any finding, extracts the sample in strict mode and yields the expected number of records.
	/// </summary>
	/// <param name="suggestion">The suggestion.</param>
	/// <param name="sample">The sample that it was made from.</param>
	/// <param name="expectedRecords">The number of records that the sample must yield.</param>
	/// <returns>The template, read again from the text of the suggestion.</returns>
	internal static TextExtractTemplate AssertExtractsCleanly(TemplateSuggestion suggestion, string sample, int expectedRecords)
	{
		ArgumentNullException.ThrowIfNull(suggestion);
		ArgumentNullException.ThrowIfNull(sample);

		Assert.True(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		Assert.Empty(suggestion.Diagnostics);

		TemplateParseResult parsed = TextExtractTemplate.Parse(suggestion.Source);
		Assert.True(parsed.Succeeded);
		Assert.Empty(parsed.Diagnostics);
		TextExtractTemplate template = parsed.Template ?? throw new InvalidOperationException("A template that was read has no template.");
		Assert.Empty(TemplateLinter.Lint(template, TestContext.Current.CancellationToken));

		ExtractResult strict = template.Extract(sample, new ExtractOptions { StrictTypes = true }, TestContext.Current.CancellationToken);
		Assert.True(strict.Succeeded);
		Assert.Equal(expectedRecords, strict.Records.Count);
		return template;
	}

	/// <summary>Gets the declared type of each field of a template.</summary>
	/// <param name="template">The template.</param>
	/// <returns>The types in declaration order.</returns>
	internal static FieldType[] TypesOf(TextExtractTemplate template)
	{
		ArgumentNullException.ThrowIfNull(template);

		return [.. template.Fields.Select(static field => field.Type)];
	}
}

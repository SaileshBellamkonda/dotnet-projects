// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Shared;

/// <summary>Runs an extractor through the input forms and asserts the outcome, for the tests of template sets and libraries.</summary>
internal static class FormRuns
{
	/// <summary>
	/// Runs an extractor through the given input forms, hands every result to the assertion, and asserts that all forms gave the same
	/// result in every observable respect.
	/// </summary>
	/// <param name="extractor">The extractor.</param>
	/// <param name="text">The exact input text.</param>
	/// <param name="forms">The forms to run.</param>
	/// <param name="assert">The assertion for each result.</param>
	/// <param name="options">The extraction options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The result of the first form.</returns>
	internal static ExtractResult EveryForm(IExtractor extractor, string text, InputForm[] forms, Action<ExtractResult> assert, ExtractOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(extractor);
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(forms);
		ArgumentNullException.ThrowIfNull(assert);
		ExtractResult? first = null;
		foreach (InputForm form in forms)
		{
			ExtractResult result = RunForm(extractor, text, form, options);
			assert(result);
			if (first is null)
			{
				first = result;
			}
			else
			{
				AssertSameResult(first, result);
			}
		}

		Assert.NotNull(first);
		return first;
	}

	/// <summary>Asserts a successful result with the given records, diagnostics and statistics.</summary>
	/// <param name="result">The result.</param>
	/// <param name="records">The expected records, one JSON object per line.</param>
	/// <param name="diagnostics">The expected diagnostics in the form of Appendix E.</param>
	/// <param name="statistics">The expected statistics, or <see langword="null"/> to leave them alone.</param>
	internal static void AssertSucceeded(ExtractResult result, string records, string[] diagnostics, ExtractStatistics? statistics = null)
	{
		ArgumentNullException.ThrowIfNull(result);
		Assert.True(result.Succeeded, "Unexpected diagnostics: " + Describe(result.Diagnostics));
		Assert.Equal(ExpectedRecords(records), Render(result));
		Assert.Equal(diagnostics, Render(result.Diagnostics));
		if (statistics is not null)
		{
			Assert.Equal(statistics.Value, result.Statistics);
		}
	}

	/// <summary>
	/// Asserts a failed result of a set: not succeeded, no record, the columns of the set, the given diagnostics (the last one the only
	/// error) and the given statistics.
	/// </summary>
	/// <param name="extractor">The set (or template) that was run.</param>
	/// <param name="result">The result.</param>
	/// <param name="diagnostics">The expected diagnostics in the form of Appendix E.</param>
	/// <param name="statistics">The expected statistics.</param>
	internal static void AssertFailed(IExtractor extractor, ExtractResult result, string[] diagnostics, ExtractStatistics statistics)
	{
		ArgumentNullException.ThrowIfNull(extractor);
		ArgumentNullException.ThrowIfNull(result);
		Assert.False(result.Succeeded);
		Assert.Empty(result.Records);
		Assert.Equal(extractor.FieldNames.ToArray(), result.FieldNames.ToArray());
		Assert.Equal(diagnostics, Render(result.Diagnostics));
		Diagnostic error = Assert.Single(result.Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Equal(error, result.Diagnostics[^1]);
		Assert.Equal(statistics, result.Statistics);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Support;

internal static partial class ExtractionSupport
{
	/// <summary>Asserts that a result succeeded, holds exactly the expected records, the expected statistics and no diagnostic.</summary>
	/// <param name="result">The result.</param>
	/// <param name="records">The expected records, one JSON object per line.</param>
	/// <param name="statistics">The expected statistics.</param>
	internal static void AssertSuccess(ExtractResult result, string records, ExtractStatistics statistics)
	{
		ArgumentNullException.ThrowIfNull(result);
		Assert.True(
			result.Succeeded,
			"Unexpected diagnostics: " + string.Join("; ", result.Diagnostics.Select(static diagnostic => diagnostic.ToString())));
		Assert.Empty(result.Diagnostics);
		Assert.Equal(ExpectedRecords(records), Render(result));
		Assert.Equal(statistics, result.Statistics);
	}

	/// <summary>
	/// Asserts a failed extraction (sections 3.10 and 6.3): <c>Succeeded</c> is false, <c>Records</c> is empty, the declared field names
	/// are still there, and the diagnostics hold exactly one error, which is the last one, with the expected code and input line.
	/// </summary>
	/// <param name="template">The template that was run.</param>
	/// <param name="result">The result.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="line">The expected input line (0 when no line applies).</param>
	/// <param name="message">The exact expected message, or <see langword="null"/> to leave the message alone.</param>
	/// <returns>The error diagnostic.</returns>
	internal static Diagnostic AssertFailure(IExtractor template, ExtractResult result, string code, int line, string? message = null)
	{
		ArgumentNullException.ThrowIfNull(template);
		ArgumentNullException.ThrowIfNull(result);
		Assert.False(result.Succeeded);
		Assert.Empty(result.Records);
		Assert.Equal(template.FieldNames.ToArray(), result.FieldNames.ToArray());
		Diagnostic error = Assert.Single(result.Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Equal(error, result.Diagnostics[^1]);
		Assert.Equal(code, error.Code);
		Assert.Equal(line, error.Line);
		Assert.Equal(0, error.Column);
		Assert.Null(error.Source);
		if (message is not null)
		{
			Assert.Equal(message, error.Message);
		}

		return error;
	}

	/// <summary>Asserts that two results are the same in every observable respect.</summary>
	/// <param name="expected">The reference result.</param>
	/// <param name="actual">The result to compare.</param>
	internal static void AssertSameResult(ExtractResult expected, ExtractResult actual)
	{
		ArgumentNullException.ThrowIfNull(expected);
		ArgumentNullException.ThrowIfNull(actual);
		Assert.Equal(expected.Succeeded, actual.Succeeded);
		Assert.Equal(expected.FieldNames.ToArray(), actual.FieldNames.ToArray());
		Assert.Equal(Render(expected), Render(actual));
		Assert.Equal(expected.Records.Count, actual.Records.Count);
		for (int i = 0; i < expected.Records.Count; i++)
		{
			Assert.Equal(expected.Records[i], actual.Records[i]);
		}

		Assert.Equal(expected.Diagnostics.ToArray(), actual.Diagnostics.ToArray());
		Assert.Equal(expected.Statistics, actual.Statistics);
		Assert.Equal(expected.MatchedNonBlankLine, actual.MatchedNonBlankLine);
	}

	/// <summary>
	/// Runs a vector of Appendix D through every input form and asserts, for each, the records, the statistics and the absence of
	/// diagnostics. The input is a fence: its line endings become LF and it ends with one.
	/// </summary>
	/// <param name="template">The template, as written in a raw string literal.</param>
	/// <param name="input">The input, as written in a raw string literal.</param>
	/// <param name="records">The expected records, one JSON object per line (blank for none).</param>
	/// <param name="statistics">The expected statistics.</param>
	/// <param name="options">The extraction options, or <see langword="null"/> for the defaults.</param>
	/// <param name="forms">The input forms to run, or <see langword="null"/> for all.</param>
	internal static void AssertVector(string template, string input, string records, ExtractStatistics statistics, ExtractOptions? options = null, InputForm[]? forms = null)
	{
		AssertVectorText(template, Fence(input), records, statistics, options, forms);
	}

	/// <summary>As <see cref="AssertVector(string, string, string, ExtractStatistics, ExtractOptions?)"/>, with the exact input text.</summary>
	/// <param name="template">The template, as written in a raw string literal.</param>
	/// <param name="text">The exact input text.</param>
	/// <param name="records">The expected records, one JSON object per line (blank for none).</param>
	/// <param name="statistics">The expected statistics.</param>
	/// <param name="options">The extraction options, or <see langword="null"/> for the defaults.</param>
	/// <param name="forms">The input forms to run, or <see langword="null"/> for all.</param>
	internal static void AssertVectorText(string template, string text, string records, ExtractStatistics statistics, ExtractOptions? options = null, InputForm[]? forms = null)
	{
		TextExtractTemplate compiled = Compile(template);
		ExtractResult? first = null;
		foreach (InputForm form in forms ?? AllForms())
		{
			ExtractResult result = RunForm(compiled, text, form, options);
			AssertSuccess(result, records, statistics);
			Assert.Equal(compiled.FieldNames.ToArray(), result.FieldNames.ToArray());
			if (first is null)
			{
				first = result;
			}
			else
			{
				AssertSameResult(first, result);
			}
		}
	}

	/// <summary>
	/// Runs a failing extraction through the given input forms and asserts for each one the failure (code, input line and exact message)
	/// and the statistics, and that all forms report the same.
	/// </summary>
	/// <param name="template">The template, as written in a raw string literal.</param>
	/// <param name="text">The exact input text.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="line">The expected input line.</param>
	/// <param name="message">The exact expected message.</param>
	/// <param name="statistics">The expected statistics.</param>
	/// <param name="options">The extraction options, or <see langword="null"/> for the defaults.</param>
	/// <param name="forms">The forms to run, or <see langword="null"/> for all.</param>
	internal static void AssertFailureVector(
		string template,
		string text,
		string code,
		int line,
		string message,
		ExtractStatistics statistics,
		ExtractOptions? options = null,
		InputForm[]? forms = null)
	{
		TextExtractTemplate compiled = Compile(template);
		ExtractResult? first = null;
		foreach (InputForm form in forms ?? AllForms())
		{
			ExtractResult result = RunForm(compiled, text, form, options);
			AssertFailure(compiled, result, code, line, message);
			Assert.Equal(statistics, result.Statistics);
			if (first is null)
			{
				first = result;
			}
			else
			{
				AssertSameResult(first, result);
			}
		}
	}

	/// <summary>Asserts that a list handed out by the API cannot be modified through the interface.</summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="list">The list.</param>
	/// <param name="sample">An element to try to add.</param>
	internal static void AssertReadOnly<T>(IReadOnlyList<T> list, T sample)
	{
		ArgumentNullException.ThrowIfNull(list);
		Assert.False(list is T[] { Length: > 0 }, "The API handed out an array.");
		Assert.False(list is List<T>, "The API handed out a mutable List<T>.");
		if (list is IList<T> mutable)
		{
			Assert.True(mutable.IsReadOnly);
			Assert.Throws<NotSupportedException>(() => mutable.Add(sample));
		}
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using GoldBull.TextExtract.Model;

namespace GoldBull.TextExtract.Running;

/// <summary>
/// Runs the embedded examples of a template and compares what the template extracts with what the example expects.
/// </summary>
/// <remarks>
/// <para>
/// An example passes when the extraction of its input succeeds and the records equal the expected ones: the same number of
/// records, in the same order, and in each record the same value in each field. A field with a type is equal when the captured
/// text converted to the type and the expected value have the same canonical text; a captured text that is not valid for the type
/// stays a text and is never equal to an expected typed value. Every other field is equal when its text, or the items of a list,
/// match ordinally. A field that the example does not name is expected empty; a field with a non-empty default that the example does
/// not name, or names with the empty text, is expected to hold the default.
/// </para>
/// <para>
/// A failing example gives one warning: the failure of the extraction (<c>TX1112</c>), the number of records (<c>TX1110</c>) or the first
/// cell that differs, in record order and then in field order (<c>TX1111</c>). The extraction is the one of the public methods, so
/// the options, the limits and the cancellation token apply as they do there.
/// </para>
/// </remarks>
internal static class ExampleRunner
{
	private static readonly ReadOnlyCollection<Diagnostic> _passed = Array.AsReadOnly<Diagnostic>([]);

	/// <summary>
	/// Runs every example of a template.
	/// </summary>
	/// <param name="template">The template whose examples are run.</param>
	/// <param name="options">The validated extraction options.</param>
	/// <param name="cancellationToken">The token to observe.</param>
	/// <returns>The warnings of the examples that fail, in the order of the examples; empty when all pass.</returns>
	/// <exception cref="OperationCanceledException">Thrown when the token is observed cancelled.</exception>
	internal static IReadOnlyList<Diagnostic> Check(TextExtractTemplate template, ExtractOptions options, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		List<Diagnostic> failures = [];
		foreach (TemplateExample example in template.Examples)
		{
			if (TryFindFailure(template, example, options, cancellationToken, out Diagnostic failure))
			{
				failures.Add(failure);
			}
		}

		return failures.Count == 0 ? _passed : Array.AsReadOnly(failures.ToArray());
	}

	private static bool TryFindFailure(TextExtractTemplate template, TemplateExample example, ExtractOptions options, CancellationToken cancellationToken, out Diagnostic failure)
	{
		ExtractResult result = ExtractionRun.Execute(template, example.Input, options, cancellationToken);
		if (!result.Succeeded)
		{
			string code = result.Diagnostics.Last(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Code;
			failure = DiagnosticFactory.ExampleRunFailed(example.Line, example.Column, example.Name, code);
			return true;
		}

		if (result.Records.Count != example.Records.Length)
		{
			failure = DiagnosticFactory.ExampleRecordCount(example.Line, example.Column, example.Name, example.Records.Length, result.Records.Count);
			return true;
		}

		for (int record = 0; record < example.Records.Length; record++)
		{
			ExpectedCell[] expected = example.Records[record].Cells;
			ExtractRecord actual = result.Records[record];
			for (int field = 0; field < expected.Length; field++)
			{
				if (!IsEqual(template.FieldTable[field], expected[field], actual[field]))
				{
					failure = DiagnosticFactory.ExampleCellDiffers(
						example.Line,
						example.Column,
						example.Name,
						record + 1,
						template.FieldTable[field].Name,
						Show(template.FieldTable[field], expected[field]),
						Show(actual[field]));
					return true;
				}
			}
		}

		failure = default;
		return false;
	}

	private static bool IsEqual(FieldDefinition field, ExpectedCell expected, FieldValue actual)
	{
		if (expected.Items is { } items)
		{
			return actual.Items.SequenceEqual(items, StringComparer.Ordinal);
		}

		if (expected.Canonical is { } canonical)
		{
			return actual.Type == field.Type && string.Equals(actual.Canonical, canonical, StringComparison.Ordinal);
		}

		return string.Equals(actual.Text, ExpectedText(field, expected), StringComparison.Ordinal);
	}

	// An empty expected text stands for the default of a field that has one: that is what such a cell holds.
	private static string ExpectedText(FieldDefinition field, ExpectedCell expected) =>
		expected.Text.Length == 0 && field.Default is { } text ? text : expected.Text;

	private static string Show(FieldDefinition field, ExpectedCell expected)
	{
		if (expected.Items is { } items)
		{
			return ShowItems(items);
		}

		return expected.Canonical is { } canonical ? TextCutter.Cut(canonical) : Quote(ExpectedText(field, expected));
	}

	private static string Show(FieldValue actual)
	{
		if (actual.IsList)
		{
			return ShowItems(actual.Items);
		}

		return actual.Type == FieldType.Text ? Quote(actual.Text) : TextCutter.Cut(actual.Canonical);
	}

	private static string ShowItems(IEnumerable<string> items) => "[" + string.Join(", ", items.Select(Quote)) + "]";

	private static string Quote(string text) => "\"" + TextCutter.Cut(text) + "\"";
}

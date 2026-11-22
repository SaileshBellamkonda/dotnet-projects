// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Harness.DiagnosticFormat;
using static GoldBull.Apps.Cli.TextExtract.Harness.ExtractionSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>
/// Helpers of the tests of the index importer, the change notice and the options contract: the options of the vectors, the
/// reading of fences, and the assertions on a conversion result.
/// </summary>
internal static class IndexImportSupport
{
	/// <summary>The path of the index inside the upstream release, as the vectors that show a notice use it.</summary>
	internal const string SOURCE_PATH = "ntc_templates/templates/index";

	/// <summary>The release tag of the vectors that show a notice.</summary>
	internal const string UPSTREAM_TAG = "v9.3.0";

	/// <summary>The column header line of a legacy index.</summary>
	internal const string HEADER_LINE = "Template, Hostname, Platform, Command";

	/// <summary>The options of the importer vectors: <c>IncludeNotice</c> as given, every other value the default.</summary>
	/// <param name="includeNotice">Whether the change notice is written.</param>
	/// <returns>The options.</returns>
	internal static ImportOptions Options(bool includeNotice = false)
	{
		return new ImportOptions { SourcePath = SOURCE_PATH, UpstreamTag = UPSTREAM_TAG, IncludeNotice = includeNotice };
	}

	/// <summary>Reads a fence written in a raw string literal: line endings become LF and the text ends with one.</summary>
	/// <param name="raw">The text of the fence.</param>
	/// <returns>The text.</returns>
	internal static string Legacy(string raw)
	{
		return Fence(raw);
	}

	/// <summary>Reads a fence whose info string has the word <c>markers</c>: <c>&lt;SP&gt;</c> and <c>&lt;TAB&gt;</c> stand for a space and a tab.</summary>
	/// <param name="raw">The text of the fence.</param>
	/// <returns>The text.</returns>
	internal static string Marked(string raw)
	{
		return Fence(raw)
			.Replace("<SP>", " ", StringComparison.Ordinal)
			.Replace("<TAB>", "\t", StringComparison.Ordinal);
	}

	/// <summary>Converts a legacy index.</summary>
	/// <param name="legacyIndex">The legacy text.</param>
	/// <param name="options">The options, or <see langword="null"/> for the options of the vectors (no notice).</param>
	/// <returns>The result.</returns>
	internal static ImportResult ConvertIndex(string legacyIndex, ImportOptions? options = null)
	{
		return LegacyIndexImporter.Convert(legacyIndex, options ?? Options());
	}

	/// <summary>Converts a legacy template.</summary>
	/// <param name="legacyTemplate">The legacy text.</param>
	/// <param name="options">The options, or <see langword="null"/> for the options of the vectors (no notice).</param>
	/// <returns>The result.</returns>
	internal static ImportResult ConvertTemplate(string legacyTemplate, ImportOptions? options = null)
	{
		return LegacyTemplateImporter.Convert(legacyTemplate, options ?? Options());
	}

	/// <summary>Asserts that a conversion failed with exactly the given diagnostics, in the order returned.</summary>
	/// <param name="result">The conversion result.</param>
	/// <param name="diagnostics">The expected diagnostics in the form of Appendix E.</param>
	internal static void AssertRejected(ImportResult result, params IReadOnlyList<string> diagnostics)
	{
		ArgumentNullException.ThrowIfNull(result);
		Assert.False(result.Succeeded, "The conversion succeeded.");
		Assert.Null(result.Text);
		Assert.Equal(diagnostics, Render(result.Diagnostics));
		Assert.Contains(result.Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	/// <summary>Asserts that a conversion succeeded with exactly the given text and diagnostics.</summary>
	/// <param name="result">The conversion result.</param>
	/// <param name="expectedText">The converted text, exactly.</param>
	/// <param name="diagnostics">The expected diagnostics in the form of Appendix E, in the order returned.</param>
	internal static void AssertConverted(ImportResult result, string expectedText, params IReadOnlyList<string> diagnostics)
	{
		ArgumentNullException.ThrowIfNull(result);
		Assert.True(result.Succeeded, "The conversion failed: " + Describe(result.Diagnostics));
		Assert.Equal(expectedText, result.Text);
		Assert.Equal(diagnostics, Render(result.Diagnostics));
		Assert.DoesNotContain(result.Diagnostics, static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	/// <summary>Asserts that an exception names a property, by its parameter name or in its message.</summary>
	/// <param name="exception">The exception.</param>
	/// <param name="property">The name of the property.</param>
	internal static void AssertNamesTheProperty(ArgumentException exception, string property)
	{
		ArgumentNullException.ThrowIfNull(exception);
		ArgumentNullException.ThrowIfNull(property);
		bool named = (exception.ParamName?.Contains(property, StringComparison.Ordinal) ?? false)
			|| exception.Message.Contains(property, StringComparison.Ordinal);
		Assert.True(named, "The exception does not name '" + property + "': " + exception.Message);
	}

	/// <summary>Splits a text into its lines the way the specification does: at LF, CR LF and lone CR, with no phantom line after a final terminator.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The lines, without terminators.</returns>
	internal static string[] SplitLines(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		if (text.Length == 0)
		{
			return [];
		}

		List<string> lines = [.. text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n')];
		if (text.EndsWith('\n') || text.EndsWith('\r'))
		{
			lines.RemoveAt(lines.Count - 1);
		}

		return [.. lines];
	}
}

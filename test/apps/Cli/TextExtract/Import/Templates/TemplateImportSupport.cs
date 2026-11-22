// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// Shared helpers of the template-importer tests: building legacy and converted text, the options of the importer vectors, the
/// change notice of section 10, and the assertions on an <see cref="ImportResult"/>.
/// </summary>
/// <remarks>
/// Every text is built from single-line string literals joined by <see cref="Lines(ReadOnlySpan{string})"/>, never from a multi-line
/// literal, because the source files have CR LF line endings and a multi-line literal would carry them.
/// </remarks>
internal static class TemplateImportSupport
{
	/// <summary>The source path used by the vectors that do not name one.</summary>
	internal const string SOURCE_PATH = "ntc_templates/templates/golden.textfsm";

	/// <summary>The upstream tag used by the vectors that do not name one.</summary>
	internal const string UPSTREAM_TAG = "v9.3.0";

	/// <summary>The number of lines the notice of section 10 adds in front of the converted text: four comment lines and a blank line.</summary>
	internal const int NOTICE_LINES = 5;

	/// <summary>The byte-order mark U+FEFF.</summary>
	internal const char BYTE_ORDER_MARK = (char)0xFEFF;

	/// <summary>The first lines of every converted template: the header directive and a blank line.</summary>
	internal const string HEADER = "textextract 1\n\n";

	/// <summary>Builds a text from its lines, each ended by a line feed (a final one included).</summary>
	/// <param name="lines">The lines, without terminators.</param>
	/// <returns>The text.</returns>
	internal static string Lines(params ReadOnlySpan<string> lines)
	{
		StringBuilder builder = new();
		foreach (string line in lines)
		{
			builder.Append(line).Append('\n');
		}

		return builder.ToString();
	}

	/// <summary>Builds the exact converted text of a template without notice: the header, a blank line, and the given lines.</summary>
	/// <param name="body">The lines after the blank line that follows the header.</param>
	/// <returns>The converted text, every line ended by a line feed.</returns>
	internal static string Converted(params ReadOnlySpan<string> body)
	{
		StringBuilder builder = new(HEADER);
		foreach (string line in body)
		{
			builder.Append(line).Append('\n');
		}

		return builder.ToString();
	}

	/// <summary>
	/// Decodes the marker form of a fence of Appendix E: <c>&lt;SP&gt;</c> stands for a space, <c>&lt;TAB&gt;</c> for a tab,
	/// <c>&lt;NUL&gt;</c> for U+0000 and <c>&lt;BOM&gt;</c> for U+FEFF.
	/// </summary>
	/// <param name="marked">The text with markers.</param>
	/// <returns>The text.</returns>
	internal static string Decode(string marked)
	{
		ArgumentNullException.ThrowIfNull(marked);
		return marked
			.Replace("<SP>", " ", StringComparison.Ordinal)
			.Replace("<TAB>", "\t", StringComparison.Ordinal)
			.Replace("<NUL>", ((char)0).ToString(), StringComparison.Ordinal)
			.Replace("<BOM>", BYTE_ORDER_MARK.ToString(), StringComparison.Ordinal);
	}

	/// <summary>Formats an integer with the invariant culture.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The text.</returns>
	internal static string Inv(int value)
	{
		return value.ToString(CultureInfo.InvariantCulture);
	}

	/// <summary>The options of the importer vectors: no notice, the default limits unless given.</summary>
	/// <param name="limits">The template limits, or <see langword="null"/> for the defaults.</param>
	/// <returns>The options.</returns>
	internal static ImportOptions Plain(TemplateLimits? limits = null)
	{
		ImportOptions options = new() { SourcePath = SOURCE_PATH, UpstreamTag = UPSTREAM_TAG, IncludeNotice = false };
		return limits is null ? options : options with { Limits = limits };
	}

	/// <summary>The options of a conversion that writes the notice.</summary>
	/// <param name="limits">The template limits, or <see langword="null"/> for the defaults.</param>
	/// <returns>The options.</returns>
	internal static ImportOptions Noticed(TemplateLimits? limits = null)
	{
		ImportOptions options = new() { SourcePath = SOURCE_PATH, UpstreamTag = UPSTREAM_TAG, IncludeNotice = true };
		return limits is null ? options : options with { Limits = limits };
	}

	/// <summary>Converts a legacy template with the options of the vectors (no notice) unless options are given.</summary>
	/// <param name="legacy">The legacy text.</param>
	/// <param name="options">The options, or <see langword="null"/> for <see cref="Plain(TemplateLimits?)"/>.</param>
	/// <returns>The result.</returns>
	internal static ImportResult ConvertLegacy(string legacy, ImportOptions? options = null)
	{
		return LegacyTemplateImporter.Convert(legacy, options ?? Plain());
	}

	/// <summary>Converts a legacy template that must succeed, and returns the converted text.</summary>
	/// <param name="legacy">The legacy text.</param>
	/// <param name="options">The options, or <see langword="null"/> for <see cref="Plain(TemplateLimits?)"/>.</param>
	/// <returns>The converted text.</returns>
	internal static string ConvertText(string legacy, ImportOptions? options = null)
	{
		ImportResult result = ConvertLegacy(legacy, options);
		Assert.True(result.Succeeded, "Unexpected diagnostics: " + Describe(result.Diagnostics));
		Assert.NotNull(result.Text);
		return result.Text;
	}

	/// <summary>Describes a list of diagnostics for the message of a failed assertion.</summary>
	/// <param name="diagnostics">The diagnostics.</param>
	/// <returns>The text of every diagnostic, separated by semicolons.</returns>
	internal static string Describe(IEnumerable<Diagnostic> diagnostics)
	{
		ArgumentNullException.ThrowIfNull(diagnostics);
		return string.Join("; ", diagnostics.Select(static diagnostic => diagnostic.ToString()));
	}

	/// <summary>Renders a diagnostic as <c>CODE line:column</c>, the form of Appendix E.</summary>
	/// <param name="diagnostic">The diagnostic.</param>
	/// <returns>The text.</returns>
	internal static string Position(Diagnostic diagnostic)
	{
		return diagnostic.Code + " " + Inv(diagnostic.Line) + ":" + Inv(diagnostic.Column);
	}

	/// <summary>Renders the diagnostics of a result as <c>CODE line:column</c> strings, in the order returned.</summary>
	/// <param name="result">The result.</param>
	/// <returns>The rendered diagnostics.</returns>
	internal static string[] Positions(ImportResult result)
	{
		ArgumentNullException.ThrowIfNull(result);
		return [.. result.Diagnostics.Select(Position)];
	}

	/// <summary>The severity that section 6 gives a diagnostic code that a conversion can report.</summary>
	/// <param name="code">The code.</param>
	/// <returns>The severity.</returns>
	internal static DiagnosticSeverity ExpectedSeverity(string code)
	{
		ArgumentNullException.ThrowIfNull(code);
		return code switch
		{
			"TX3050" or "TX0112" or "TX0206" => DiagnosticSeverity.Warning,
			"TX3051" or "TX3052" or "TX0310" => DiagnosticSeverity.Info,
			_ => DiagnosticSeverity.Error,
		};
	}

	/// <summary>Whether a diagnostic code is one of the importer's own codes, TX3xxx.</summary>
	/// <param name="code">The code.</param>
	/// <returns><see langword="true"/> for a code of the importer.</returns>
	internal static bool IsImporterCode(string code)
	{
		ArgumentNullException.ThrowIfNull(code);
		return code.StartsWith("TX3", StringComparison.Ordinal);
	}

	/// <summary>
	/// Asserts the relation between the diagnostics, <c>Succeeded</c> and <c>Text</c> of a result (section 2 of docs/dev/textextract/converter-spec.md): a result succeeded
	/// exactly when it holds no error, and its text is null exactly when it did not.
	/// </summary>
	/// <param name="result">The result.</param>
	internal static void AssertOutcome(ImportResult result)
	{
		ArgumentNullException.ThrowIfNull(result);
		bool hasError = result.Diagnostics.Any(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Equal(!hasError, result.Succeeded);
		if (hasError)
		{
			Assert.Null(result.Text);
		}
		else
		{
			Assert.NotNull(result.Text);
		}
	}

	/// <summary>
	/// Asserts the exact, ordered list of diagnostics of a result as <c>CODE line:column</c> strings, the severity of each code, the
	/// column 1 of every importer diagnostic, that no diagnostic carries a source, that the importer's own diagnostics come first and
	/// are sorted by line, column and code, and the outcome (section 6.5 and section 3.6 of docs/dev/textextract/converter-spec.md).
	/// </summary>
	/// <param name="result">The result.</param>
	/// <param name="expected">The expected diagnostics.</param>
	internal static void AssertDiagnostics(ImportResult result, params ReadOnlySpan<string> expected)
	{
		ArgumentNullException.ThrowIfNull(result);
		Assert.Equal(expected.ToArray(), Positions(result));
		foreach (Diagnostic diagnostic in result.Diagnostics)
		{
			Assert.Equal(ExpectedSeverity(diagnostic.Code), diagnostic.Severity);
			Assert.Null(diagnostic.Source);
			if (IsImporterCode(diagnostic.Code))
			{
				Assert.Equal(1, diagnostic.Column);
			}
		}

		AssertOwnDiagnosticsFirstAndSorted(result.Diagnostics);
		AssertOutcome(result);
	}

	/// <summary>
	/// Asserts that the importer's own diagnostics (TX3xxx) precede those of the verification parse and are sorted by line, then column,
	/// then code (section 3.6 of docs/dev/textextract/converter-spec.md).
	/// </summary>
	/// <param name="diagnostics">The diagnostics of a result.</param>
	internal static void AssertOwnDiagnosticsFirstAndSorted(IReadOnlyList<Diagnostic> diagnostics)
	{
		ArgumentNullException.ThrowIfNull(diagnostics);
		bool readerPartStarted = false;
		Diagnostic? previous = null;
		foreach (Diagnostic diagnostic in diagnostics)
		{
			bool own = IsImporterCode(diagnostic.Code);
			if (!own)
			{
				readerPartStarted = true;
			}

			Assert.False(own && readerPartStarted, "A diagnostic of the importer follows one of the verification parse: " + Describe(diagnostics));
			if (own && previous is { } before && IsImporterCode(before.Code))
			{
				int order = before.Line.CompareTo(diagnostic.Line);
				if (order == 0)
				{
					order = before.Column.CompareTo(diagnostic.Column);
				}

				if (order == 0)
				{
					order = string.CompareOrdinal(before.Code, diagnostic.Code);
				}

				Assert.True(order <= 0, "The diagnostics of the importer are not sorted by line, column and code: " + Describe(diagnostics));
			}

			previous = diagnostic;
		}
	}

	/// <summary>Asserts that a conversion failed with exactly the given importer-side outcome: not succeeded, no text, the listed diagnostics.</summary>
	/// <param name="result">The result.</param>
	/// <param name="expected">The expected diagnostics.</param>
	internal static void AssertFailed(ImportResult result, params ReadOnlySpan<string> expected)
	{
		ArgumentNullException.ThrowIfNull(result);
		Assert.False(result.Succeeded);
		Assert.Null(result.Text);
		AssertDiagnostics(result, expected);
	}

	/// <summary>Asserts that a conversion succeeded with the given diagnostics and exactly the given text.</summary>
	/// <param name="result">The result.</param>
	/// <param name="expectedText">The expected converted text.</param>
	/// <param name="expected">The expected diagnostics.</param>
	internal static void AssertConverted(ImportResult result, string expectedText, params ReadOnlySpan<string> expected)
	{
		ArgumentNullException.ThrowIfNull(result);
		Assert.True(result.Succeeded, "Unexpected diagnostics: " + Describe(result.Diagnostics));
		Assert.Equal(expectedText, result.Text);
		AssertDiagnostics(result, expected);
	}

	/// <summary>
	/// The change notice of section 10 for a template, as the four comment lines followed by the blank line, every line ended by a
	/// line feed.
	/// </summary>
	/// <param name="sourcePath">The source path, inserted verbatim.</param>
	/// <param name="upstreamTag">The upstream tag, inserted verbatim.</param>
	/// <returns>The notice.</returns>
	internal static string Notice(string sourcePath, string upstreamTag)
	{
		ArgumentNullException.ThrowIfNull(sourcePath);
		ArgumentNullException.ThrowIfNull(upstreamTag);
		return Lines(
			"# Converted from " + sourcePath + " of the ntc-templates project, release " + upstreamTag + ".",
			"# Changed: converted to the TextExtract template syntax; otherwise unmodified.",
			"# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.",
			"# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.",
			string.Empty);
	}

	/// <summary>Splits a text into its lines the way the specification does: LF ends a line, a final LF starts no further line.</summary>
	/// <param name="text">The text, with LF line endings.</param>
	/// <returns>The lines, without terminators.</returns>
	internal static string[] SplitLines(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		if (text.Length == 0)
		{
			return [];
		}

		string trimmed = text.EndsWith('\n') ? text[..^1] : text;
		return trimmed.Split('\n');
	}

	/// <summary>The same text with every line feed replaced by CR LF.</summary>
	/// <param name="text">The text, with LF line endings.</param>
	/// <returns>The text.</returns>
	internal static string WithCrLf(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		return text.Replace("\n", "\r\n", StringComparison.Ordinal);
	}

	/// <summary>The same text with every line feed replaced by a lone CR.</summary>
	/// <param name="text">The text, with LF line endings.</param>
	/// <returns>The text.</returns>
	internal static string WithLoneCr(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		return text.Replace("\n", "\r", StringComparison.Ordinal);
	}

	/// <summary>The same text without its final line feed, when it has one.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text.</returns>
	internal static string WithoutFinalLineFeed(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		return text.EndsWith('\n') ? text[..^1] : text;
	}

	/// <summary>The same text behind a byte-order mark.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text.</returns>
	internal static string WithByteOrderMark(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		return BYTE_ORDER_MARK + text;
	}

	/// <summary>
	/// A small legacy template for tests of single rules: the values <c>A</c> and <c>B</c> (both <c>\S+</c>), the state <c>Start</c> with the
	/// given rule lines (from line 5), and two further states <c>Done</c> and <c>Other</c> that a rule can name as a transition target.
	/// </summary>
	/// <param name="startRules">The complete rule lines of the state <c>Start</c>, indentation included.</param>
	/// <returns>The legacy text.</returns>
	internal static string RuleScaffold(params ReadOnlySpan<string> startRules)
	{
		StringBuilder builder = new();
		builder.Append(Lines(@"Value A (\S+)", @"Value B (\S+)", string.Empty, "Start"));
		foreach (string rule in startRules)
		{
			builder.Append(rule).Append('\n');
		}

		builder.Append(Lines(string.Empty, "Done", "  ^d ${B}", string.Empty, "Other", "  ^o ${B}"));
		return builder.ToString();
	}

	/// <summary>
	/// Converts one rule line inside <see cref="RuleScaffold(ReadOnlySpan{string})"/>, which must succeed, and returns the output line of
	/// that rule (the line after <c>state Start</c>).
	/// </summary>
	/// <param name="rule">The complete legacy rule line, indentation included.</param>
	/// <returns>The output rule line.</returns>
	internal static string ConvertedRuleLine(string rule)
	{
		ArgumentNullException.ThrowIfNull(rule);
		string[] lines = SplitLines(ConvertText(RuleScaffold(rule)));
		int start = Array.IndexOf(lines, "state Start");
		Assert.True(start >= 0, "The output has no 'state Start' line.");
		return lines[start + 1];
	}

	/// <summary>Converts a legacy text that must fail and returns the result, after checking the failed outcome.</summary>
	/// <param name="legacy">The legacy text.</param>
	/// <returns>The failed result.</returns>
	internal static ImportResult ConvertFailing(string legacy)
	{
		ImportResult result = ConvertLegacy(legacy);
		Assert.False(result.Succeeded);
		Assert.Null(result.Text);
		AssertOutcome(result);
		return result;
	}

	/// <summary>Gets a culture by name, or the invariant culture when the platform does not know it (for example under invariant globalization).</summary>
	/// <param name="name">The culture name.</param>
	/// <returns>The culture.</returns>
	internal static CultureInfo CultureOrInvariant(string name)
	{
		ArgumentNullException.ThrowIfNull(name);
		try
		{
			return CultureInfo.GetCultureInfo(name);
		}
		catch (CultureNotFoundException)
		{
			return CultureInfo.InvariantCulture;
		}
	}

	/// <summary>Asserts that a list handed out by the API cannot be modified through the interface.</summary>
	/// <param name="list">The list.</param>
	internal static void AssertReadOnly(IReadOnlyList<Diagnostic> list)
	{
		ArgumentNullException.ThrowIfNull(list);
		Assert.False(list is Diagnostic[], "The API handed out an array.");
		Assert.False(list is List<Diagnostic>, "The API handed out a mutable List<Diagnostic>.");
		if (list is IList<Diagnostic> mutable)
		{
			Assert.True(mutable.IsReadOnly);
			Assert.Throws<NotSupportedException>(() => mutable.Add(default));
		}
	}

	/// <summary>Asserts that an exception names a property, in its parameter name or in its message.</summary>
	/// <param name="exception">The exception.</param>
	/// <param name="property">The property.</param>
	internal static void AssertNamesTheProperty(ArgumentException exception, string property)
	{
		ArgumentNullException.ThrowIfNull(exception);
		ArgumentNullException.ThrowIfNull(property);
		bool named = (exception.ParamName?.Contains(property, StringComparison.Ordinal) ?? false)
			|| exception.Message.Contains(property, StringComparison.Ordinal);
		Assert.True(named, "The exception does not name '" + property + "': " + exception.Message);
	}
}

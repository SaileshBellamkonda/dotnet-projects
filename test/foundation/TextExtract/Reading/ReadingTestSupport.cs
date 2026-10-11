// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Shared helpers of the template-reading tests: building template text, rendering diagnostics and asserting the outcome of a
/// <see cref="TextExtractTemplate.Parse(string, TemplateOptions?)"/> call.
/// </summary>
internal static class ReadingTestSupport
{
	/// <summary>The base template of Appendix E, which produces no diagnostic itself.</summary>
	internal const string BASE_TEMPLATE = "textextract 1\nfield OK `y`\nstate S\n  match `{{OK}}`\n";

	/// <summary>Builds a template text from its lines, each ended by a line feed (a final one included).</summary>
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

	/// <summary>Formats an integer with the invariant culture.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The text.</returns>
	internal static string Inv(int value)
	{
		return value.ToString(CultureInfo.InvariantCulture);
	}

	/// <summary>Renders a diagnostic as <c>CODE line:column</c>, the form of Appendix E.</summary>
	/// <param name="diagnostic">The diagnostic.</param>
	/// <returns>The text.</returns>
	internal static string Position(Diagnostic diagnostic)
	{
		return diagnostic.Code + " " + Inv(diagnostic.Line) + ":" + Inv(diagnostic.Column);
	}

	/// <summary>Renders the diagnostics of a result as <c>CODE line:column</c> strings, in the order returned.</summary>
	/// <param name="result">The parse result.</param>
	/// <returns>The rendered diagnostics.</returns>
	internal static string[] Positions(TemplateParseResult result)
	{
		return [.. result.Diagnostics.Select(Position)];
	}

	/// <summary>The severity that section 6.2 of the TextExtract specification assigns to a template diagnostic code.</summary>
	/// <param name="code">The code.</param>
	/// <returns>The severity.</returns>
	internal static DiagnosticSeverity ExpectedSeverity(string code)
	{
		return code switch
		{
			"TX0112" or "TX0206" => DiagnosticSeverity.Warning,
			"TX0310" => DiagnosticSeverity.Info,
			_ => DiagnosticSeverity.Error,
		};
	}

	/// <summary>Wraps template options around a set of limits, leaving the timeout at its default.</summary>
	/// <param name="limits">The limits.</param>
	/// <returns>The options.</returns>
	internal static TemplateOptions Limited(TemplateLimits limits)
	{
		return TemplateOptions.Default with { Limits = limits };
	}

	/// <summary>Asserts the relation between the diagnostics, <c>Succeeded</c> and <c>Template</c> of a result.</summary>
	/// <param name="result">The parse result.</param>
	internal static void AssertOutcome(TemplateParseResult result)
	{
		bool hasError = result.Diagnostics.Any(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Equal(!hasError, result.Succeeded);
		if (hasError)
		{
			Assert.Null(result.Template);
		}
		else
		{
			Assert.NotNull(result.Template);
		}
	}

	/// <summary>
	/// Asserts the exact, ordered list of diagnostics of a result as <c>CODE line:column</c> strings, the severity that section 6.2
	/// gives each code, that no diagnostic carries a source, and the relation between the diagnostics and the outcome.
	/// </summary>
	/// <param name="result">The parse result.</param>
	/// <param name="expected">The expected diagnostics.</param>
	internal static void AssertDiagnostics(TemplateParseResult result, params ReadOnlySpan<string> expected)
	{
		Assert.Equal(expected.ToArray(), Positions(result));
		foreach (Diagnostic diagnostic in result.Diagnostics)
		{
			Assert.Equal(ExpectedSeverity(diagnostic.Code), diagnostic.Severity);
			Assert.Null(diagnostic.Source);
		}

		AssertOutcome(result);
	}

	/// <summary>
	/// Asserts that a result holds exactly one diagnostic with the given code, severity and position, and the matching outcome.
	/// </summary>
	/// <param name="result">The parse result.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="severity">The expected severity.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	internal static void AssertOnly(TemplateParseResult result, string code, DiagnosticSeverity severity, int line, int column)
	{
		Diagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal(code, diagnostic.Code);
		Assert.Equal(severity, diagnostic.Severity);
		Assert.Equal(line, diagnostic.Line);
		Assert.Equal(column, diagnostic.Column);
		Assert.Null(diagnostic.Source);
		AssertOutcome(result);
	}

	/// <summary>Asserts that a result holds a diagnostic with the given code, severity and position (among others).</summary>
	/// <param name="result">The parse result.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="severity">The expected severity.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	internal static void AssertContains(TemplateParseResult result, string code, DiagnosticSeverity severity, int line, int column)
	{
		Assert.Contains(
			result.Diagnostics,
			diagnostic => diagnostic.Code == code && diagnostic.Severity == severity && diagnostic.Line == line && diagnostic.Column == column);
	}

	/// <summary>Returns the single diagnostic with the given code, failing when there is none or several.</summary>
	/// <param name="result">The parse result.</param>
	/// <param name="code">The code.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic Single(TemplateParseResult result, string code)
	{
		return Assert.Single(result.Diagnostics, diagnostic => diagnostic.Code == code);
	}

	/// <summary>Reads a template that must have no error and returns it.</summary>
	/// <param name="source">The template text.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The template.</returns>
	internal static TextExtractTemplate ParseValid(string source, TemplateOptions? options = null)
	{
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);
		Assert.True(
			result.Succeeded,
			"Unexpected diagnostics: " + string.Join("; ", result.Diagnostics.Select(static diagnostic => diagnostic.ToString())));
		Assert.NotNull(result.Template);
		return result.Template;
	}

	/// <summary>Reads a template that must be valid and have no diagnostic at all, and returns it.</summary>
	/// <param name="source">The template text.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The template.</returns>
	internal static TextExtractTemplate ParseClean(string source, TemplateOptions? options = null)
	{
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);
		Assert.True(
			result.Diagnostics.Count == 0,
			"Unexpected diagnostics: " + string.Join("; ", result.Diagnostics.Select(static diagnostic => diagnostic.ToString())));
		Assert.True(result.Succeeded);
		Assert.NotNull(result.Template);
		return result.Template;
	}

	/// <summary>Asserts that a list of names equals the expected names, in order and ordinally.</summary>
	/// <param name="actual">The names the API returned.</param>
	/// <param name="expected">The expected names.</param>
	internal static void AssertNames(IEnumerable<string> actual, params ReadOnlySpan<string> expected)
	{
		Assert.Equal(expected.ToArray(), actual.ToArray());
	}

	/// <summary>Looks a culture up by name, answering <see langword="false"/> when the platform does not provide it.</summary>
	/// <param name="name">The culture name.</param>
	/// <param name="culture">The culture, when found.</param>
	/// <returns><see langword="true"/> when the culture exists.</returns>
	internal static bool TryGetCulture(string name, [NotNullWhen(true)] out CultureInfo? culture)
	{
		try
		{
			culture = CultureInfo.GetCultureInfo(name);
			return true;
		}
		catch (CultureNotFoundException)
		{
			culture = null;
			return false;
		}
	}

	/// <summary>Asserts that a list handed out by the API cannot be modified through the interface.</summary>
	/// <typeparam name="T">The element type.</typeparam>
	/// <param name="list">The list.</param>
	/// <param name="sample">An element to try to add.</param>
	internal static void AssertReadOnly<T>(IReadOnlyList<T> list, T sample)
	{
		Assert.False(list is T[], "The API handed out an array.");
		Assert.False(list is List<T>, "The API handed out a mutable List<T>.");
		if (list is IList<T> mutable)
		{
			Assert.True(mutable.IsReadOnly);
			Assert.Throws<NotSupportedException>(() => mutable.Add(sample));
		}
	}
}

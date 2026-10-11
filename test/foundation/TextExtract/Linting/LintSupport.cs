// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Helpers of the linter tests: compile a template and lint it with the token of the running test.
/// </summary>
internal static class LintSupport
{
	/// <summary>
	/// Compiles a template, which must read without error, and lints it.
	/// </summary>
	/// <param name="template">The template text; a final line end is added when missing.</param>
	/// <returns>The findings.</returns>
	internal static IReadOnlyList<Diagnostic> Lint(string template)
	{
		return TemplateLinter.Lint(Compile(template), TestContext.Current.CancellationToken);
	}

	/// <summary>
	/// Compiles a template and returns the findings that carry a code.
	/// </summary>
	/// <param name="template">The template text.</param>
	/// <param name="code">The code to keep.</param>
	/// <returns>The findings with the code, in the order of the linter.</returns>
	internal static Diagnostic[] Lint(string template, string code)
	{
		return [.. Lint(template).Where(diagnostic => diagnostic.Code == code)];
	}

	/// <summary>
	/// Writes a template of format version 1 with one field and one rule whose pattern is the given text.
	/// </summary>
	/// <param name="pattern">The text of the pattern of the rule.</param>
	/// <returns>The template text.</returns>
	internal static string OneRule(string pattern)
	{
		return "textextract 1\nfield A `\\S+`\nstate Start\n  match `" + pattern + "` then emit\n";
	}

	/// <summary>
	/// Renders findings as <c>CODE line:column</c> for an assertion on order and position.
	/// </summary>
	/// <param name="findings">The findings.</param>
	/// <returns>One text for each finding.</returns>
	internal static string[] Render(IEnumerable<Diagnostic> findings)
	{
		return [.. findings.Select(static finding => finding.Code + " " + Inv(finding.Line) + ":" + Inv(finding.Column))];
	}
}

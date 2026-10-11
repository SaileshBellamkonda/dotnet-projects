// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Linting.LintSupport;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Tests of <c>TX0609</c>, a typed field whose pattern cannot produce any text that its type accepts. The check is conservative:
/// it reports only what it can show, so every clean case here includes patterns it must stay silent about.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TypeFindingTests
{
	private static string OneField(int version, string pattern, string type) =>
		"textextract " + Inv(version) + "\nfield A `" + pattern + "` as " + type + "\nstate Start\n  match `{{A}}` then emit\n";

	/// <summary>The finding is information at the name of the field and names the field and the type.</summary>
	[Fact]
	public void Lint_PatternThatCannotProduceTheType_ReportsTheField()
	{
		// Arrange
		string template = OneField(2, "[a-z]+", "int");

		// Act
		Diagnostic finding = Assert.Single(Lint(template, "TX0609"));

		// Assert
		Assert.Equal(["TX0609 2:7"], Render([finding]));
		Assert.Equal(DiagnosticSeverity.Info, finding.Severity);
		Assert.Equal("The pattern of field 'A' cannot match any text of type int, so no captured text of the field has a typed value.", finding.Message);
	}

	/// <summary>Patterns whose every text has a character the type cannot hold, or starts with one it cannot start with.</summary>
	/// <param name="version">The format version.</param>
	/// <param name="pattern">The field pattern.</param>
	/// <param name="type">The type word.</param>
	[Theory]
	[InlineData(2, "[a-z]+", "uint")]
	[InlineData(2, "\\d+\\.\\d+", "int")]
	[InlineData(2, "\\d+%", "uint")]
	[InlineData(2, "-\\d+", "uint")]
	[InlineData(2, "%\\d+", "int")]
	[InlineData(2, "x?%\\d*", "int")]
	[InlineData(2, "(?i)(up|down)", "bool")]
	[InlineData(2, "\\d+", "bool")]
	[InlineData(2, "[g-z]+", "ipv4")]
	[InlineData(2, "\\.\\d+", "ipv4")]
	[InlineData(2, "[g-z.]+", "ipv6")]
	[InlineData(2, "[g-z]{4}", "mac")]
	[InlineData(2, "\\d+ weeks", "duration")]
	[InlineData(2, "\\d+\\.\\d+K", "bytes")]
	[InlineData(2, "\\d+ [QZ]+", "bytes")]
	[InlineData(2, "(?:x|y)\\d+", "int")]
	[InlineData(2, "\\d{3,}x", "int")]
	[InlineData(2, "(?=1)", "int")]
	[InlineData(3, "\\d+,\\d+", "decimal")]
	[InlineData(3, "\\.\\d+", "decimal")]
	[InlineData(3, "[g-z/]+", "cidr4")]
	[InlineData(3, "[g-z]+", "cidr6")]
	[InlineData(3, "\\d+ fortnights", "duration")]
	public void Lint_NeverConvertingPattern_IsReported(int version, string pattern, string type)
	{
		// Arrange & Act
		Diagnostic[] findings = Lint(OneField(version, pattern, type), "TX0609");

		// Assert
		Assert.Equal(["TX0609 2:7"], Render(findings));
	}

	/// <summary>Patterns that can produce a text of the type, and patterns the check cannot rule out, are not reported.</summary>
	/// <param name="version">The format version.</param>
	/// <param name="pattern">The field pattern.</param>
	/// <param name="type">The type word.</param>
	[Theory]
	[InlineData(2, "\\S+", "int")]
	[InlineData(2, "\\S+", "uint")]
	[InlineData(2, "\\S+", "bool")]
	[InlineData(2, "\\S+", "ipv4")]
	[InlineData(2, "\\S+", "ipv6")]
	[InlineData(2, "\\S+", "mac")]
	[InlineData(2, "\\S+", "duration")]
	[InlineData(2, "\\S+", "bytes")]
	[InlineData(3, "\\S+", "decimal")]
	[InlineData(3, "\\S+", "cidr4")]
	[InlineData(3, "\\S+", "cidr6")]
	[InlineData(2, "\\d+", "int")]
	[InlineData(2, "[+-]?\\d+", "int")]
	[InlineData(2, "-?\\d+", "uint")]
	[InlineData(2, "%?\\d+", "uint")]
	[InlineData(2, "(?:n/a|\\d+)", "int")]
	[InlineData(2, "(?:\\d+|n/a)", "int")]
	[InlineData(2, "[a-z]*\\d+", "int")]
	[InlineData(2, "(?:%x){0}\\d", "int")]
	[InlineData(2, "ENABLED|DISABLED", "bool")]
	[InlineData(2, "Yes|No", "bool")]
	[InlineData(2, "\\d+(\\.\\d+){3}", "ipv4")]
	[InlineData(2, "[0-9A-F:]+", "ipv6")]
	[InlineData(2, "[g-z:]+", "ipv6")]
	[InlineData(2, "::ffff:[0-9.]+", "ipv6")]
	[InlineData(2, "[0-9a-f]{4}\\.[0-9a-f]{4}\\.[0-9a-f]{4}", "mac")]
	[InlineData(2, "(?:[0-9A-F]{2}-){5}[0-9A-F]{2}", "mac")]
	[InlineData(2, "\\d+:\\d\\d:\\d\\d", "duration")]
	[InlineData(2, "\\d+w\\d+d\\d+h\\d+m\\d+s\\d+ms", "duration")]
	[InlineData(2, "\\d+ [KMGT]i?B", "bytes")]
	[InlineData(3, "\\d+\\.\\d+K", "bytes")]
	[InlineData(3, "\\d+ weeks?, \\d+ days?, \\d+ hours?, \\d+ minutes?, \\d+ seconds?", "duration")]
	[InlineData(3, "[+-]?\\d+(\\.\\d+)?", "decimal")]
	[InlineData(3, "\\d+\\.\\d+\\.\\d+\\.\\d+/\\d+", "cidr4")]
	[InlineData(3, "[0-9a-f:.]+/\\d+", "cidr6")]
	[InlineData(2, "\\p{L}+", "int")]
	[InlineData(2, "x(?#c)*\\d", "int")]
	[InlineData(2, "(?=x)\\d+", "int")]
	[InlineData(2, "\\d{100000}", "int")]
	[InlineData(2, "(?:(?:(?:1{64}){64}){64}){64}", "int")]
	public void Lint_PatternThatCanProduceTheType_IsNotReported(int version, string pattern, string type)
	{
		// Arrange & Act
		Diagnostic[] findings = Lint(OneField(version, pattern, type), "TX0609");

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>A pattern built from fragments is judged by its expansion.</summary>
	[Fact]
	public void Lint_PatternOfFragments_IsJudgedByItsExpansion()
	{
		// Arrange
		string template = "textextract 3\n"
			+ "fragment word `[g-z]+`\n"
			+ "fragment number `\\d+`\n"
			+ "field BAD `{{@word}}` as int\n"
			+ "field GOOD `{{@number}}` as int\n"
			+ "state Start\n"
			+ "  match `{{BAD}} {{GOOD}}` then emit\n";

		// Act
		Diagnostic[] findings = Lint(template, "TX0609");

		// Assert
		Assert.Equal(["TX0609 4:7"], Render(findings));
	}

	/// <summary>A default gives empty cells a typed value, but no captured text converts, so the field is still reported.</summary>
	[Fact]
	public void Lint_FieldWithADefault_IsStillReported()
	{
		// Arrange
		string template = "textextract 3\nfield A `[a-z]+` as int default \"5\"\nstate Start\n  match `{{A}}` then emit\n";

		// Act
		Diagnostic[] findings = Lint(template, "TX0609");

		// Assert
		Assert.Equal(["TX0609 2:7"], Render(findings));
	}

	/// <summary>A field without a type is never reported, whatever its pattern.</summary>
	[Fact]
	public void Lint_UntypedField_IsNotReported()
	{
		// Arrange
		string template = "textextract 2\nfield A `[a-z]+`\nstate Start\n  match `{{A}}` then emit\n";

		// Act
		Diagnostic[] findings = Lint(template, "TX0609");

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>
	/// A rule that ignores white space in its pattern also ignores it in the field patterns it holds, so the field is not judged: the
	/// engine does capture a text of the type.
	/// </summary>
	[Fact]
	public void Lint_FieldReferencedInAnExtendedModeRule_IsNotJudged()
	{
		// Arrange
		string template = "textextract 2\nfield A `1 2` as int\nstate Start\n  match `(?x) {{A}} $` then emit\n";

		// Act
		Diagnostic[] findings = Lint(template, "TX0609");
		ExtractResult result = Compile(template).Extract("12\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(findings);
		Assert.True(result.Records[0]["A"].TryGetInt64(out long value));
		Assert.Equal(12, value);
	}
}

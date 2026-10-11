// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Linting.LintSupport;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Tests of <c>TX0608</c>, a template that emits at the end of the input, carries a field and requires none, so that a record that
/// holds only carried values can be emitted.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CarryFindingTests
{
	private const string TRAP =
		"textextract 1\n"
		+ "field V `\\d+`\n"
		+ "field HOST `\\S+` carry\n"
		+ "state Start\n"
		+ "  match `host {{HOST}}$`\n"
		+ "  match `row {{V}}$` then emit\n";

	/// <summary>The trap is reported once, as information at the name of the carried field, and the extraction shows it.</summary>
	[Fact]
	public void Lint_CarriedFieldAtEndEmitAndNoRequiredField_ReportsTheCarriedField()
	{
		// Arrange
		TextExtractTemplate template = Compile(TRAP);

		// Act
		Diagnostic finding = Assert.Single(Lint(TRAP, "TX0608"));
		ExtractResult result = template.Extract("host h1\nrow 7\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["TX0608 3:7"], Render([finding]));
		Assert.Equal(DiagnosticSeverity.Info, finding.Severity);
		Assert.Equal(
			"Field 'HOST' is carried, the pending record is emitted at the end of the input and no field is required, so a record that holds only carried values can be emitted.",
			finding.Message);
		Assert.Equal(2, result.Records.Count);
		Assert.Equal("h1", result.Records[1]["HOST"].Text);
		Assert.Equal(string.Empty, result.Records[1]["V"].Text);
	}

	/// <summary>A written <c>at-end emit</c> is the same as none.</summary>
	[Fact]
	public void Lint_WrittenAtEndEmit_IsReported()
	{
		// Arrange
		string template = TRAP.Replace("state Start\n", "at-end emit\nstate Start\n", StringComparison.Ordinal);

		// Act
		Diagnostic[] findings = Lint(template, "TX0608");

		// Assert
		Assert.Equal(["TX0608 3:7"], Render(findings));
	}

	/// <summary>Two carried fields give one finding, at the first of them; a carried list counts too.</summary>
	[Fact]
	public void Lint_TwoCarriedFields_ReportsTheFirstOnce()
	{
		// Arrange
		string template = "textextract 1\nfield L `\\S+` collect carry\nfield HOST `\\S+` carry\nstate Start\n  match `{{L}} {{HOST}}` then emit\n";

		// Act
		Diagnostic finding = Assert.Single(Lint(template, "TX0608"));

		// Assert
		Assert.Equal(["TX0608 2:7"], Render([finding]));
		Assert.Contains("'L'", finding.Message, StringComparison.Ordinal);
	}

	/// <summary>Discarding the pending record, requiring a field and carrying nothing each remove the trap.</summary>
	/// <param name="template">A template without the trap.</param>
	[Theory]
	[InlineData("textextract 1\nfield V `\\d+`\nfield HOST `\\S+` carry\nat-end discard\nstate Start\n  match `{{HOST}} {{V}}` then emit\n")]
	[InlineData("textextract 1\nfield V `\\d+` required\nfield HOST `\\S+` carry\nstate Start\n  match `{{HOST}} {{V}}` then emit\n")]
	[InlineData("textextract 1\nfield V `\\d+`\nfield HOST `\\S+` carry required\nstate Start\n  match `{{HOST}} {{V}}` then emit\n")]
	[InlineData("textextract 1\nfield V `\\d+`\nfield HOST `\\S+`\nstate Start\n  match `{{HOST}} {{V}}` then emit\n")]
	public void Lint_TemplateWithoutTheTrap_ReportsNothing(string template)
	{
		// Arrange & Act
		Diagnostic[] findings = Lint(template, "TX0608");

		// Assert
		Assert.Empty(findings);
	}
}

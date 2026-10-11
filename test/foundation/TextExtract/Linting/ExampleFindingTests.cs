// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Linting.LintSupport;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Tests of the way the linter reports the failing examples of a template of format version 2: the warnings of
/// <see cref="TextExtractTemplate.CheckExamples(ExtractOptions?, CancellationToken)"/> are passed through unchanged, with their own codes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExampleFindingTests
{
	private const string BODY = "textextract 2\nfield IFACE `\\S+`\nfield MTU `\\d+` as int\nstate Start\n  match `{{IFACE}}\\s+{{MTU}}` then emit\n";
	private const string PASSING = "example \"ok\"\n  input `Gi0/1 1500`\n  expect IFACE \"Gi0/1\", MTU 1500\n";
	private const string WRONG_CELL = "example \"bad cell\"\n  input `Gi0/1 1500`\n  expect IFACE \"Gi0/1\", MTU 9000\n";
	private const string WRONG_COUNT = "example \"bad count\"\n  input `Gi0/1 1500`\n";

	private static readonly string[] EXAMPLE_CODES = [DiagnosticCodes.TX1110, DiagnosticCodes.TX1111, DiagnosticCodes.TX1112];

	/// <summary>A failing example is reported with the code and the message of the example check, at the line of its <c>example</c> keyword.</summary>
	[Fact]
	public void Lint_FailingExample_ReportsTheWarningOfTheExampleCheck()
	{
		// Arrange
		TextExtractTemplate template = Compile(BODY + PASSING + WRONG_CELL);

		// Act
		IReadOnlyList<Diagnostic> findings = TemplateLinter.Lint(template, TestContext.Current.CancellationToken);

		// Assert
		Diagnostic finding = Assert.Single(findings);
		Assert.Equal(DiagnosticCodes.TX1111, finding.Code);
		Assert.Equal("Example 'bad cell': record 1, field 'MTU' expects 9000 and the input gives 1500.", finding.Message);
		Assert.Equal(["TX1111 9:1"], Render(findings));
		Assert.Equal(template.CheckExamples(cancellationToken: TestContext.Current.CancellationToken), findings);
	}

	/// <summary>The three codes of the example check pass through, each in the position of its example.</summary>
	[Fact]
	public void Lint_ExamplesThatFailInEachWay_ReportTheCodesOfTheExampleCheck()
	{
		// Arrange
		string failedRun = "example \"aborted\"\n  input `boom`\n  expect IFACE \"x\"\n";
		TextExtractTemplate template = Compile(BODY + "  match `boom` then abort\n" + WRONG_COUNT + WRONG_CELL + failedRun);

		// Act
		IReadOnlyList<Diagnostic> findings = TemplateLinter.Lint(template, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["TX1110 7:1", "TX1111 9:1", "TX1112 12:1"], Render(findings));
		Assert.Equal(template.CheckExamples(cancellationToken: TestContext.Current.CancellationToken), findings);
	}

	/// <summary>The clean twin: an example that passes gives no finding at all.</summary>
	[Fact]
	public void Lint_PassingExample_ReportsNothing()
	{
		// Arrange & Act
		IReadOnlyList<Diagnostic> findings = Lint(BODY + PASSING);

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>A template of format version 1 has no example, so there is nothing to pass through.</summary>
	[Fact]
	public void Lint_TemplateOfVersionOne_ReportsNoExampleFinding()
	{
		// Arrange & Act
		IReadOnlyList<Diagnostic> findings = Lint("textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then emit\n");

		// Assert
		Assert.DoesNotContain(findings, static finding => finding.Code is DiagnosticCodes.TX1110 or DiagnosticCodes.TX1111 or DiagnosticCodes.TX1112);
	}

	/// <summary>The warnings of the examples are not computed again: no other code stands for them.</summary>
	[Fact]
	public void Lint_FailingExample_AddsNoCodeOfItsOwn()
	{
		// Arrange
		TextExtractTemplate template = Compile(BODY + WRONG_CELL + WRONG_COUNT);

		// Act
		IReadOnlyList<Diagnostic> findings = TemplateLinter.Lint(template, TestContext.Current.CancellationToken);

		// Assert
		Assert.All(findings, static finding => Assert.Contains(finding.Code, EXAMPLE_CODES));
		Assert.Equal(2, findings.Count);
	}
}

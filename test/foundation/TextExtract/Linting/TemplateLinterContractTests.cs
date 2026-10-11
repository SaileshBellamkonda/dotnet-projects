// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Shared;

using static GoldBull.TextExtract.Linting.LintSupport;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Tests of the contract of <see cref="TemplateLinter"/>: its shape, the order and determinism of the findings, their severities, the
/// handling of a missing template and of cancellation, and a template without any finding.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateLinterContractTests
{
	// Findings at several lines: a state, a field and a keyword name at the positions of their names, and two rules. The linter
	// finds the state that is never entered first, and its line is the last.
	private const string MANY_FINDINGS =
		"textextract 1\n"
		+ "field input `\\S+`\n"
		+ "field B `\\d+`\n"
		+ "state Start\n"
		+ "  match `{{input}}` then emit\n"
		+ "  match `{{input}}` then emit\n"
		+ "  match `(a+)+$` then reset\n"
		+ "state Loop\n"
		+ "  match `{{B}}` then goto Loop\n";

	private const string CLEAN =
		"textextract 1\nfield A `\\S+`\nfield B `\\d+`\nstate Start\n  match `{{A}}\\s+{{B}}` then emit\n  match `\\s*$`\n";

	/// <summary>The linter is a static class of the root namespace with one public method.</summary>
	[Fact]
	public void TemplateLinter_Type_IsAPublicStaticClassWithOneMethod()
	{
		// Arrange
		Type type = typeof(TemplateLinter);

		// Act
		MethodInfo[] methods = [.. type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)];

		// Assert
		Assert.True(type.IsPublic && type.IsAbstract && type.IsSealed, "TemplateLinter is not a public static class.");
		Assert.Equal("GoldBull.TextExtract", type.Namespace);
		MethodInfo method = Assert.Single(methods);
		Assert.Equal("Lint", method.Name);
		Assert.Equal(typeof(IReadOnlyList<Diagnostic>), method.ReturnType);
		Assert.Equal([typeof(TextExtractTemplate), typeof(CancellationToken)], method.GetParameters().Select(static parameter => parameter.ParameterType));
		Assert.True(method.GetParameters()[1].HasDefaultValue);
	}

	/// <summary>The findings are ordered by line, then code, whatever order the linter found them in.</summary>
	[Fact]
	public void Lint_FindingsAtSeveralLines_AreOrderedByTheirPositions()
	{
		// Arrange & Act
		IReadOnlyList<Diagnostic> findings = Lint(MANY_FINDINGS);

		// Assert
		Assert.Equal(["TX0606 2:7", "TX0602 3:7", "TX0603 6:0", "TX0604 7:0", "TX0601 8:7"], Render(findings));
	}

	/// <summary>Two findings about one name are at the same position and ordered by code.</summary>
	[Fact]
	public void Lint_TwoFindingsAboutOneName_AreAtOnePositionAndOrderedByCode()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nfield input `\\S+`\nstate Start\n  match `{{A}}` then emit\n  match `bad {{input}}` then abort\n";

		// Act
		IReadOnlyList<Diagnostic> findings = Lint(template);

		// Assert
		Assert.Equal(["TX0602 3:7", "TX0606 3:7"], Render(findings));
	}

	/// <summary>Findings of one code follow the positions of the names they are about: fields first, then states, as a template declares them.</summary>
	[Fact]
	public void Lint_FindingsOfOneCode_FollowThePositionsOfTheNames()
	{
		// Arrange
		string template = "textextract 1\nfield input `\\S+`\nfield example `\\d+`\nstate Start\n  match `{{input}}{{example}}` then goto expect\nstate expect\n  match `x` then goto Start\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0606);

		// Assert
		Assert.Equal(["input", "example", "expect"], findings.Select(static finding => finding.Message.Split('\'')[1]));
		Assert.Equal(["TX0606 2:7", "TX0606 3:7", "TX0606 6:7"], Render(findings));
	}

	/// <summary>Linting twice, and linting a second compilation of the same text, gives the same findings in the same order.</summary>
	[Fact]
	public void Lint_SameTemplateTwice_ReturnsEqualFindings()
	{
		// Arrange
		TextExtractTemplate first = Compile(MANY_FINDINGS);
		TextExtractTemplate second = Compile(MANY_FINDINGS);

		// Act
		IReadOnlyList<Diagnostic> once = TemplateLinter.Lint(first, TestContext.Current.CancellationToken);
		IReadOnlyList<Diagnostic> again = TemplateLinter.Lint(first, TestContext.Current.CancellationToken);
		IReadOnlyList<Diagnostic> other = TemplateLinter.Lint(second, TestContext.Current.CancellationToken);

		// Assert
		Assert.NotEmpty(once);
		Assert.Equal(once, again);
		Assert.Equal(once, other);
	}

	/// <summary>Findings never have the severity of an error, and carry a code that has a name.</summary>
	[Fact]
	public void Lint_Findings_AreWarningsOrInfosWithKnownCodes()
	{
		// Arrange & Act
		IReadOnlyList<Diagnostic> findings = Lint(MANY_FINDINGS + "  match `x` then goto START\nstate START\n  match `y`\n");

		// Assert
		Assert.NotEmpty(findings);
		Assert.All(findings, static finding =>
		{
			Assert.NotEqual(DiagnosticSeverity.Error, finding.Severity);
			Assert.NotNull(DiagnosticCodes.GetName(finding.Code));
			Assert.Null(finding.Source);
		});
		Assert.Contains(findings, static finding => finding.Severity == DiagnosticSeverity.Info);
		Assert.Contains(findings, static finding => finding.Severity == DiagnosticSeverity.Warning);
	}

	/// <summary>The dead rule, the carry trap and the type that never converts are infos, ordered among the findings by their positions.</summary>
	[Fact]
	public void Lint_DeadRuleCarryTrapAndTypeMismatch_AreInfosOrderedByTheirPositions()
	{
		// Arrange
		string template = "textextract 2\nfield A `[a-z]+` carry as int\nstate Start\n  match `{{A}}` then emit\n  match `.*`\n  match `x` then emit\n";

		// Act
		IReadOnlyList<Diagnostic> findings = Lint(template);

		// Assert
		Assert.Equal(["TX0608 2:7", "TX0609 2:7", "TX0607 6:0"], Render(findings));
		Assert.All(findings, static finding => Assert.Equal(DiagnosticSeverity.Info, finding.Severity));
	}

	/// <summary>The returned list cannot be changed by the caller.</summary>
	[Fact]
	public void Lint_Result_IsReadOnly()
	{
		// Arrange
		IReadOnlyList<Diagnostic> findings = Lint(MANY_FINDINGS);

		// Act & Assert
		ListContract.AssertReadOnlyList(findings, new Diagnostic("TX0604", DiagnosticSeverity.Warning, "m", 1, 1));
		ListContract.AssertReadOnlyList(Lint(CLEAN), new Diagnostic("TX0604", DiagnosticSeverity.Warning, "m", 1, 1));
	}

	/// <summary>A template without a problem has no finding.</summary>
	[Fact]
	public void Lint_CleanTemplate_ReturnsAnEmptyList()
	{
		// Arrange & Act
		IReadOnlyList<Diagnostic> findings = Lint(CLEAN);

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>A missing template is an argument error.</summary>
	[Fact]
	public void Lint_NullTemplate_ThrowsArgumentNullException()
	{
		// Arrange & Act & Assert
		Assert.Throws<ArgumentNullException>("template", () => TemplateLinter.Lint(null!, TestContext.Current.CancellationToken));
	}

	/// <summary>A token that is already cancelled throws before any finding is made, with and without rules and examples.</summary>
	/// <param name="body">The template text.</param>
	[Theory]
	[InlineData(CLEAN)]
	[InlineData(MANY_FINDINGS)]
	[InlineData("textextract 2\nfield A `\\S+`\nstate Start\n  match `{{A}}` then emit\nexample \"e\"\n  input `x`\n  expect A \"x\"\n")]
	public void Lint_CancelledToken_ThrowsOperationCanceledException(string body)
	{
		// Arrange
		TextExtractTemplate template = Compile(body);
		using CancellationTokenSource source = new();
		source.Cancel();

		// Act & Assert
		Assert.Throws<OperationCanceledException>(() => TemplateLinter.Lint(template, source.Token));
	}

	/// <summary>A token that is never cancelled changes nothing: the default token gives the same findings.</summary>
	[Fact]
	[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The test is about the default token.")]
	public void Lint_DefaultToken_GivesTheSameFindings()
	{
		// Arrange
		TextExtractTemplate template = Compile(MANY_FINDINGS);

		// Act
		IReadOnlyList<Diagnostic> withDefault = TemplateLinter.Lint(template);
		IReadOnlyList<Diagnostic> withToken = TemplateLinter.Lint(template, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(withToken, withDefault);
	}

	/// <summary>The linter changes nothing in a template: extraction gives the same records before and after.</summary>
	[Fact]
	public void Lint_Template_DoesNotChangeExtraction()
	{
		// Arrange
		TextExtractTemplate template = Compile(CLEAN);
		string text = "alpha 1\nbeta 22\n\n";
		ExtractResult before = template.Extract(text, cancellationToken: TestContext.Current.CancellationToken);

		// Act
		_ = TemplateLinter.Lint(template, TestContext.Current.CancellationToken);
		ExtractResult after = template.Extract(text, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(before.Records, after.Records);
		Assert.Equal(before.Diagnostics, after.Diagnostics);
		Assert.Equal(2, after.Records.Count);
	}

	/// <summary>Many threads linting one template get the same findings: the linter keeps no state.</summary>
	[Fact]
	public void Lint_SameTemplateOnManyThreads_GivesTheSameFindings()
	{
		// Arrange
		TextExtractTemplate template = Compile(MANY_FINDINGS);
		CancellationToken token = TestContext.Current.CancellationToken;
		IReadOnlyList<Diagnostic> expected = TemplateLinter.Lint(template, token);

		// Act
		IReadOnlyList<Diagnostic>[] results = new IReadOnlyList<Diagnostic>[8];
		Parallel.For(0, results.Length, index => results[index] = TemplateLinter.Lint(template, token));

		// Assert
		Assert.All(results, result => Assert.Equal(expected, result));
	}
}

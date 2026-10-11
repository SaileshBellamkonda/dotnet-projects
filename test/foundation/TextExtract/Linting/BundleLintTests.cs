// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Conformance;

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Runs the linter over every template of the bundle. The templates are listed through the catalog of the bundle, never from a folder
/// of the tests, so the test keeps working where the bundle lives.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BundleLintTests(ConformanceBundle bundle) : IClassFixture<ConformanceBundle>
{
	private static readonly string[] LINTER_CODES =
	[
		DiagnosticCodes.TX0601,
		DiagnosticCodes.TX0602,
		DiagnosticCodes.TX0603,
		DiagnosticCodes.TX0604,
		DiagnosticCodes.TX0605,
		DiagnosticCodes.TX0606,
		DiagnosticCodes.TX0607,
		DiagnosticCodes.TX0608,
		DiagnosticCodes.TX0609,
		DiagnosticCodes.TX1110,
		DiagnosticCodes.TX1111,
		DiagnosticCodes.TX1112,
	];

	/// <summary>No template of the bundle makes the linter throw, and every finding is a warning or info of a code the linter owns, in order.</summary>
	[Fact]
	public void Lint_EveryBundledTemplate_ReturnsOrderedWarningsAndInfosOfTheLinter()
	{
		// Arrange
		IReadOnlyList<BundledTemplate> templates = BundledTemplates.Enumerate(bundle);
		List<string> problems = [];

		// Act
		foreach (BundledTemplate bundled in templates)
		{
			TemplateParseResult parsed = TextExtractTemplate.Parse(bundled.Text);
			if (!parsed.Succeeded)
			{
				problems.Add(bundled.Name + ": does not parse");
				continue;
			}

			IReadOnlyList<Diagnostic> findings = TemplateLinter.Lint(parsed.Template, TestContext.Current.CancellationToken);
			for (int i = 0; i < findings.Count; i++)
			{
				Diagnostic finding = findings[i];
				if (finding.Severity == DiagnosticSeverity.Error || !LINTER_CODES.Contains(finding.Code) || finding.Source is not null)
				{
					problems.Add(bundled.Name + ": " + finding);
				}

				if (i > 0 && Compare(findings[i - 1], finding) > 0)
				{
					problems.Add(bundled.Name + ": out of order at " + finding);
				}
			}
		}

		// Assert
		Assert.NotEmpty(templates);
		Assert.True(problems.Count == 0, "Linting the bundle found problems: " + string.Join("; ", problems.Take(5)));
	}

	private static int Compare(Diagnostic left, Diagnostic right)
	{
		if (left.Line != right.Line)
		{
			return left.Line.CompareTo(right.Line);
		}

		return left.Column != right.Column ? left.Column.CompareTo(right.Column) : string.CompareOrdinal(left.Code, right.Code);
	}
}

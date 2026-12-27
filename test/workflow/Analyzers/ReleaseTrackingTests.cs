// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Analyzers;

/// <summary>
/// The release tracking files of the analyzer against the rules it can report. The files are copied beside the tests.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReleaseTrackingTests
{
	/// <summary>
	/// Every rule has one release row with its category and severity, and every row belongs to a rule.
	/// </summary>
	[Fact]
	public void ReleaseRows_MatchTheSupportedDiagnostics()
	{
		List<string> rows =
		[
			.. Directory.EnumerateFiles(AppContext.BaseDirectory, "AnalyzerReleases.*.md")
				.SelectMany(File.ReadLines)
				.Where(static line => line.StartsWith("GBWF", StringComparison.Ordinal))
				.Select(static line => string.Join('|', line.Split('|').Take(3).Select(static cell => cell.Trim())))
				.Order(StringComparer.Ordinal),
		];

		List<string> rules =
		[
			.. new WorkflowDeterminismAnalyzer().SupportedDiagnostics
				.Select(static rule => $"{rule.Id}|{rule.Category}|{rule.DefaultSeverity}")
				.Order(StringComparer.Ordinal),
		];

		Assert.Equal(rules, rows);
	}

	/// <summary>
	/// The nine rules are warnings in the category of the product, without a help link.
	/// </summary>
	[Fact]
	public void Rules_AreTheNineWarningsWithoutAHelpLink()
	{
		IReadOnlyList<DiagnosticDescriptor> rules = new WorkflowDeterminismAnalyzer().SupportedDiagnostics;

		Assert.Equal(
			Enumerable.Range(1, 9).Select(static number => $"GBWF00{number}"),
			rules.Select(static rule => rule.Id).Order(StringComparer.Ordinal));
		Assert.All(rules, static rule =>
		{
			Assert.Equal(("GoldBull.Workflow", DiagnosticSeverity.Warning, true), (rule.Category, rule.DefaultSeverity, rule.IsEnabledByDefault));
			Assert.Empty(rule.HelpLinkUri);
		});
	}
}

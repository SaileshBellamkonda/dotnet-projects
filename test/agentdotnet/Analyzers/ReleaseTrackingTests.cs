// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// The release tracking files of the analyzers against the rules they can report. The files are copied beside the tests.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReleaseTrackingTests
{
	private static IEnumerable<DiagnosticDescriptor> Rules =>

	[
		.. new EffectAnalyzer().SupportedDiagnostics,
		.. new FireAndForgetAnalyzer().SupportedDiagnostics,
		.. new ScopeEscapeAnalyzer().SupportedDiagnostics,
		.. new ScopeTokenAnalyzer().SupportedDiagnostics,
		.. new OwnershipAnalyzer().SupportedDiagnostics,
		.. new RefinementBypassAnalyzer().SupportedDiagnostics,
	];

	[Fact]
	public void ReleaseRows_MatchTheSupportedDiagnostics()
	{
		List<string> rows =
		[
			.. Directory.EnumerateFiles(AppContext.BaseDirectory, "AnalyzerReleases.*.md")
				.SelectMany(File.ReadLines)
				.Where(static line => line.StartsWith("GBAG", StringComparison.Ordinal))
				.Select(static line => string.Join('|', line.Split('|').Take(3).Select(static cell => cell.Trim())))
				.Order(StringComparer.Ordinal),
		];

		List<string> rules =
		[
			.. Rules
				.Select(static rule => $"{rule.Id}|{rule.Category}|{rule.DefaultSeverity}")
				.Order(StringComparer.Ordinal),
		];

		Assert.Equal(rules, rows);
	}

	[Fact]
	public void Rules_AreWarningsOfTheProductWithoutAHelpLink() => Assert.All(Rules, static rule =>
	{
		Assert.Equal(("GoldBull.AgentDotNet", DiagnosticSeverity.Warning, true), (rule.Category, rule.DefaultSeverity, rule.IsEnabledByDefault));
		Assert.Empty(rule.HelpLinkUri);
	});
}

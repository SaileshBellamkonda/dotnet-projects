// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Generators;

/// <summary>
/// The release tracking files of the generator against the rule it can report. The files are copied beside the tests.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReleaseTrackingTests
{
	[Fact]
	public void ReleaseRows_MatchTheReportedDiagnostics()
	{
		DiagnosticDescriptor rule = DiagnosticDescriptors.CannotGenerate;

		string row = Assert.Single(
			Directory.EnumerateFiles(AppContext.BaseDirectory, "AnalyzerReleases.*.md").SelectMany(File.ReadLines),
			static line => line.StartsWith("GBAG", StringComparison.Ordinal));

		Assert.Equal($"{rule.Id}|{rule.Category}|{rule.DefaultSeverity}", string.Join('|', row.Split('|').Take(3).Select(static cell => cell.Trim())));
	}
}

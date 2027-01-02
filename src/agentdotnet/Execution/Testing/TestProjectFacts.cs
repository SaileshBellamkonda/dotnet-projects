// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Diagnostics;

using Microsoft.Build.Evaluation;
using Microsoft.Build.Execution;

namespace GoldBull.AgentDotNet.Execution.Testing;

/// <summary>
/// Reads which report option a test project understands and how many frameworks it runs for.
/// </summary>
/// <param name="ReportOption">The option that makes the run write a TRX report, or <see langword="null"/> when there is none.</param>
/// <param name="Frameworks">The number of target frameworks.</param>
/// <param name="Error">Why the project could not be evaluated, redacted, or <see langword="null"/> when it was.</param>
/// <param name="CollectsCoverage">Whether the project references the code coverage extension of Microsoft.Testing.Platform.</param>
internal sealed record TestProjectFacts(string? ReportOption, int Frameworks, string? Error = null, bool CollectsCoverage = false)
{
	/// <summary>The report option of an xUnit v3 project, which also takes the filters of xUnit.</summary>
	public const string XUNIT_REPORT = "--report-xunit-trx";

	public static TestProjectFacts Read(string project)
	{
		try
		{
			return Evaluate(project);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			// The run itself says what is wrong with the project; without its packages no report is asked for.
			return new TestProjectFacts(null, 1, SecretRedactor.Redact(exception.Message));
		}
	}

	private static TestProjectFacts Evaluate(string project)
	{
		using ProjectCollection collection = new();
		ProjectInstance outer = new(project, null, null, collection);
		string[] frameworks = outer.GetPropertyValue("TargetFrameworks").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		ProjectInstance[] instances = frameworks.Length == 0
			? [outer]
			: [.. frameworks.Select(framework => new ProjectInstance(project, new Dictionary<string, string> { ["TargetFramework"] = framework }, null, collection))];

		HashSet<string> packages = new(StringComparer.OrdinalIgnoreCase);
		foreach (ProjectInstance instance in instances)
		{
			packages.UnionWith(instance.GetItems("PackageReference").Select(static item => item.EvaluatedInclude));
			packages.UnionWith(RestoredPackages(instance.GetPropertyValue("ProjectAssetsFile")));
		}

		bool xunit = packages.Any(static name => name.Equals("xunit.v3", StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith("xunit.v3.mtp", StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith("xunit.v3.core", StringComparison.OrdinalIgnoreCase));
		string? option = xunit
			? XUNIT_REPORT
			: packages.Contains("Microsoft.Testing.Extensions.TrxReport") ? "--report-trx" : null;
		return new TestProjectFacts(option, instances.Length, CollectsCoverage: packages.Contains("Microsoft.Testing.Extensions.CodeCoverage"));
	}

	// A package can arrive through another one; only a restore names those.
	private static IEnumerable<string> RestoredPackages(string assetsFile)
	{
		if (!File.Exists(assetsFile))
		{
			return [];
		}

		using JsonDocument assets = JsonDocument.Parse(File.ReadAllBytes(assetsFile));
		return assets.RootElement.TryGetProperty("libraries", out JsonElement libraries)
			? [.. libraries.EnumerateObject().Select(static library => library.Name.Split('/')[0])]
			: [];
	}
}

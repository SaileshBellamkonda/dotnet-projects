// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Build.Evaluation;
using Microsoft.Build.Execution;

namespace GoldBull.AgentDotNet.Execution.Init;

/// <summary>
/// What the evaluation of a project says about its packages, imported files included. No target runs.
/// </summary>
internal sealed record PackageFacts(
	IReadOnlySet<string> References,
	bool ManagesVersionsCentrally,
	string? VersionsFile,
	IReadOnlySet<string> Versions)
{
	public static PackageFacts Read(string project)
	{
		using ProjectCollection collection = new();
		ProjectInstance outer = new(project, null, null, collection);
		string[] frameworks = outer.GetPropertyValue("TargetFrameworks").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		ProjectInstance[] instances =
		[
			outer,
			.. frameworks.Select(framework => new ProjectInstance(project, new Dictionary<string, string> { ["TargetFramework"] = framework }, null, collection)),
		];

		string versionsFile = outer.GetPropertyValue("DirectoryPackagesPropsPath");
		return new PackageFacts(
			Names(instances, "PackageReference", "GlobalPackageReference"),
			string.Equals(outer.GetPropertyValue("ManagePackageVersionsCentrally"), "true", StringComparison.OrdinalIgnoreCase),
			versionsFile.Length == 0 ? null : Path.GetFullPath(versionsFile),
			Names(instances, "PackageVersion", "GlobalPackageReference"));
	}

	private static HashSet<string> Names(ProjectInstance[] instances, params string[] itemTypes)
		=> instances
			.SelectMany(instance => itemTypes.SelectMany(instance.GetItems))
			.Select(static item => item.EvaluatedInclude)
			.ToHashSet(StringComparer.OrdinalIgnoreCase);
}

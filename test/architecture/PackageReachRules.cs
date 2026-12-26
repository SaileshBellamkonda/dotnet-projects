// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Finds the packages that projects reach, for the rules that keep a package away from some of them.
/// </summary>
internal static class PackageReachRules
{
	/// <summary>
	/// Finds the banned packages that a chosen project, or a project it reaches, declares or gets from the shared build files.
	/// </summary>
	/// <param name="graph">The graph holding the chosen projects and every project they reference.</param>
	/// <param name="central">The centrally injected items.</param>
	/// <param name="manifests">The manifests keyed by project name; a missing entry contributes nothing.</param>
	/// <param name="isRoot">Chooses the projects the rule holds for.</param>
	/// <param name="isBanned">Chooses the packages those projects may not reach, by id.</param>
	/// <returns>One line per chosen project, carrying project and package; empty when the rule holds.</returns>
	public static List<string> Find(
		ProjectReferenceGraph graph,
		CentralReferences central,
		IReadOnlyDictionary<string, ProjectManifest> manifests,
		Func<ProjectNode, bool> isRoot,
		Func<string, bool> isBanned)
	{
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentNullException.ThrowIfNull(central);
		ArgumentNullException.ThrowIfNull(manifests);
		ArgumentNullException.ThrowIfNull(isRoot);
		ArgumentNullException.ThrowIfNull(isBanned);

		return
		[
			.. graph.Projects
				.Where(isRoot)
				.SelectMany(root => NetTillerStandaloneRules.ClosureOf(graph, root, central)
					.Prepend(root)
					.SelectMany(project => (manifests.GetValueOrDefault(project.Name) ?? ProjectManifest.Empty).PackageReferences
						.Concat(central.PackagesFor(project.Name))
						.Where(isBanned)
						.Select(package => $"{root.Name}: {project.Name} references {package}")))
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];
	}
}

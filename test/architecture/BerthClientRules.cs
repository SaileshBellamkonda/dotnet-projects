// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Keeps the .NET Docker API client out of the Berth projects, which drive a container engine through its command line.
/// </summary>
internal static class BerthClientRules
{
	/// <summary>
	/// The package id prefixes that bring the client in: the client's own packages, and the Testcontainers packages, which depend on it.
	/// </summary>
	private static readonly ImmutableArray<string> _clientPackagePrefixes = ["Docker.DotNet", "Testcontainers"];

	/// <summary>
	/// Reports whether a project is one of the Berth projects, under <c>src/</c> or <c>test/</c>.
	/// </summary>
	/// <param name="project">The project.</param>
	/// <returns><see langword="true"/> for a project below <c>src/berth/</c> or <c>test/berth/</c>.</returns>
	public static bool IsBerthProject(ProjectNode project)
	{
		ArgumentNullException.ThrowIfNull(project);

		return project.RelativePath.StartsWith("src/berth/", StringComparison.Ordinal)
			|| project.RelativePath.StartsWith("test/berth/", StringComparison.Ordinal);
	}

	/// <summary>
	/// Finds the client packages that a Berth project, or a project it reaches, declares or gets from the shared build files.
	/// </summary>
	/// <param name="graph">The graph holding the Berth projects and every project they reference.</param>
	/// <param name="central">The centrally injected items.</param>
	/// <param name="manifests">The manifests keyed by project name; a missing entry contributes nothing.</param>
	/// <returns>One line per Berth project, carrying project and package; empty when the rule holds.</returns>
	public static List<string> FindClientPackages(
		ProjectReferenceGraph graph,
		CentralReferences central,
		IReadOnlyDictionary<string, ProjectManifest> manifests)
	{
		ArgumentNullException.ThrowIfNull(graph);
		ArgumentNullException.ThrowIfNull(central);
		ArgumentNullException.ThrowIfNull(manifests);

		return
		[
			.. graph.Projects
				.Where(IsBerthProject)
				.SelectMany(root => NetTillerStandaloneRules.ClosureOf(graph, root, central)
					.Prepend(root)
					.SelectMany(project => (manifests.GetValueOrDefault(project.Name) ?? ProjectManifest.Empty).PackageReferences
						.Concat(central.PackagesFor(project.Name))
						.Where(IsClientPackage)
						.Select(package => $"{root.Name}: {project.Name} references {package}")))
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];
	}

	private static bool IsClientPackage(string package)
		=> _clientPackagePrefixes.Any(prefix => package.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
}

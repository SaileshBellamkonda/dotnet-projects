// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// One project of the nettiller product that the library-verb rule judges.
/// </summary>
/// <param name="Name">The project name without its extension.</param>
/// <param name="Folder">The repository-relative folder of the project file, using forward slashes.</param>
internal sealed record LibraryProject(string Name, string Folder);

/// <summary>
/// The rule that every library of the nettiller product exposes at least one builder verb, so that a host adds the library with a call on the builder.
/// </summary>
/// <remarks>
/// <para>
/// The libraries are the projects of the derived list of the product (<see cref="NetTillerStandaloneRules.DeriveNetTillerProjects"/>): every project file below <c>src/nettiller</c> without a <c>Workflow</c> or <c>DTFx</c> segment in its name
/// or its folder. A verb is a feature verb that <see cref="FeatureVerbRules.CollectVerbs"/> finds in the sources of the project, not one of the helper methods that record and check features. The projects that need no verb are exempt by exact
/// name (the core and the test-lab helper) or by segment (every project with a <c>Workflow</c> or <c>DTFx</c> segment). The exemptions are not checked for staleness.
/// </para>
/// </remarks>
internal static class LibraryVerbRules
{
	/// <summary>
	/// The name that findings of this rule start with.
	/// </summary>
	public const string RULE = "library-verb";

	private const string SOURCE_ROOT = "src/nettiller/";

	/// <summary>
	/// Gets the projects that need no verb, by exact name.
	/// </summary>
	public static ImmutableArray<string> ExemptNames { get; } = ["NetTiller.Core", "NetTiller.ContainerLab"];

	/// <summary>
	/// Determines whether a project needs no verb.
	/// </summary>
	/// <param name="projectName">The project name without its extension.</param>
	/// <returns><see langword="true"/> for a name in <see cref="ExemptNames"/> and for a name with a <c>Workflow</c> or <c>DTFx</c> segment.</returns>
	public static bool IsExempt(string projectName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(projectName);

		return ExemptNames.Contains(projectName, StringComparer.Ordinal) || NetTillerStandaloneRules.HasEngineSegment(projectName);
	}

	/// <summary>
	/// Finds the libraries: the projects of the derived list of the product, with their folders.
	/// </summary>
	/// <param name="trackedPaths">The repository-relative paths of the tracked files, using forward slashes.</param>
	/// <returns>The libraries in the ordinal order of their names.</returns>
	public static ImmutableArray<LibraryProject> FindLibraries(IEnumerable<string> trackedPaths)
	{
		ArgumentNullException.ThrowIfNull(trackedPaths);

		string[] paths = [.. trackedPaths.Select(static path => path.Replace('\\', '/'))];
		HashSet<string> names = new(NetTillerStandaloneRules.DeriveNetTillerProjects(paths), StringComparer.Ordinal);

		return
		[
			.. paths
				.Where(static path => IsProjectFile(path))
				.Select(static path => new LibraryProject(Path.GetFileNameWithoutExtension(path), path[..path.LastIndexOf('/')]))
				.Where(library => names.Contains(library.Name))
				.DistinctBy(static library => library.Name, StringComparer.Ordinal)
				.OrderBy(static library => library.Name, StringComparer.Ordinal),
		];
	}

	/// <summary>
	/// Finds the folder of every project file below <c>src/nettiller</c>, the engine-facing projects included, so that a file can be attributed to the project that holds it.
	/// </summary>
	/// <param name="trackedPaths">The repository-relative paths of the tracked files, using forward slashes.</param>
	/// <returns>The folders, once each, in ordinal order.</returns>
	public static ImmutableArray<string> FindProjectFolders(IEnumerable<string> trackedPaths)
	{
		ArgumentNullException.ThrowIfNull(trackedPaths);

		return
		[
			.. trackedPaths
				.Select(static path => path.Replace('\\', '/'))
				.Where(static path => IsProjectFile(path))
				.Select(static path => path[..path.LastIndexOf('/')])
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];
	}

	/// <summary>
	/// Finds the project that holds a file: the one whose folder is the longest prefix of the path, on whole path segments.
	/// </summary>
	/// <param name="projectFolders">The folders of the projects, from <see cref="FindProjectFolders"/>.</param>
	/// <param name="path">The repository-relative path of the file.</param>
	/// <returns>The folder of the project, or the path itself when no project holds the file.</returns>
	public static string ProjectFolderOf(IReadOnlyCollection<string> projectFolders, string path)
	{
		ArgumentNullException.ThrowIfNull(projectFolders);
		ArgumentException.ThrowIfNullOrWhiteSpace(path);

		return projectFolders
			.Where(folder => path.StartsWith(folder + "/", StringComparison.Ordinal))
			.OrderByDescending(static folder => folder.Length)
			.FirstOrDefault() ?? path;
	}

	/// <summary>
	/// Finds the libraries that expose no builder verb.
	/// </summary>
	/// <param name="libraries">The libraries to judge, from <see cref="FindLibraries"/>.</param>
	/// <param name="verbs">The verbs of the sources, each mapped to the folder of its project.</param>
	/// <returns>One finding per library that is not exempt (<see cref="IsExempt"/>) and has no verb, in the order of the libraries; empty when every library has one.</returns>
	public static IReadOnlyList<SourceViolation> Check(IEnumerable<LibraryProject> libraries, IReadOnlyList<FeatureVerb> verbs)
	{
		ArgumentNullException.ThrowIfNull(libraries);
		ArgumentNullException.ThrowIfNull(verbs);

		HashSet<string> withVerbs = new(verbs.Where(static verb => !FeatureVerbRules.IsHelperName(verb.Name)).Select(static verb => verb.Project), StringComparer.Ordinal);

		return
		[
			.. libraries
				.Where(library => !IsExempt(library.Name) && !withVerbs.Contains(library.Folder))
				.Select(static library => new SourceViolation(
					library.Folder,
					0,
					RULE,
					$"{library.Name} exposes no builder verb: a library of the product is added with a call on the builder, so it needs at least one public static Add, Use, Remove, Update or Configure method that extends INetTillerBuilder or a scope builder.")),
		];
	}

	private static bool IsProjectFile(string path) =>
		path.StartsWith(SOURCE_ROOT, StringComparison.Ordinal) && path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase);
}

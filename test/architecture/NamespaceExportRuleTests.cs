// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces CLAUDE.md's Rule 3: for every folder containing public types, the owning project's
/// <c>build/Project.props</c> declares a <c>&lt;Using&gt;</c> so a consumer gets it automatically through the
/// centrally-injected import chain (<c>Directory.Build.targets</c>' <c>ImportProjectReferenceBuildFiles</c>
/// target), rather than needing an explicit <c>using</c> for every project it references.
/// </summary>
/// <remarks>
/// A namespace containing only non-public types needs no entry — nothing in it is visible to a consumer, so an
/// entry would import nothing. A <c>&lt;Using&gt;</c> for one specific type (rather than its whole namespace) also
/// satisfies this rule for that namespace, matching an existing, deliberate pattern (for example
/// <c>Workflow</c>'s <c>Attributes</c> namespace, imported one attribute type at a time by alias) — so
/// coverage is checked per namespace, not per declaration shape.
/// </remarks>
public class NamespaceExportRuleTests
{
	private static readonly Regex _namespaceDeclaration = new(
		"""^namespace\s+(GoldBull(?:\.[A-Za-z0-9_]+)*)\s*;""",
		RegexOptions.Compiled | RegexOptions.Multiline | RegexOptions.CultureInvariant,
		TimeSpan.FromSeconds(5));

	private static readonly Regex _publicTypeDeclaration = new(
		"""^\s*public\s+(?:sealed\s+|abstract\s+|static\s+|partial\s+|readonly\s+)*(?:class|interface|record|struct|enum|delegate)\s""",
		RegexOptions.Compiled | RegexOptions.Multiline | RegexOptions.CultureInvariant,
		TimeSpan.FromSeconds(5));

	/// <summary>
	/// Verifies that every namespace containing at least one public type is covered by a <c>&lt;Using&gt;</c> in its
	/// owning project's <c>build/Project.props</c>. Apps.* hosts are exempt: they are never published and never
	/// referenced by another project, so they have nothing to export.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void PackableProjects_ShouldExportEveryNamespaceContainingAPublicType()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		string sourceRoot = Path.Combine(graph.RepositoryRoot, "src");
		// project.RelativePath always uses forward slashes; Path.GetFullPath normalizes the combined path to the
		// platform's own separator so it compares correctly against the backslash-separated paths
		// Directory.EnumerateFiles returns on Windows.
		ImmutableArray<(ProjectNode Project, string Directory)> projectDirectories =
		[
			.. graph.Projects
				.Select(project => (project, Directory: Path.GetFullPath(Path.Combine(graph.RepositoryRoot, Path.GetDirectoryName(project.RelativePath)!))))
				.OrderByDescending(static candidate => candidate.Directory.Length)
		];

		// Group every source file under its most specific (deepest) owning project directory in a single pass,
		// so a nested project (for example Ui.Shell, under Ui's own directory) claims its
		// own files rather than having them attributed to the outer project.
		// src/foundation/AnalyzerSources has no project: each Roslyn analyzer compiles its files into itself as internal
		// types, so they export nothing. Any other file without an owning project still fails the rule.
		string sharedAnalyzerSources = Path.GetFullPath(Path.Combine(sourceRoot, "foundation", "AnalyzerSources")) + Path.DirectorySeparatorChar;
		ILookup<string, string> filesByProjectDirectory = Directory
			.EnumerateFiles(sourceRoot, "*.cs", SearchOption.AllDirectories)
			.Where(file => !IsInExcludedDirectory(graph.RepositoryRoot, file))
			.Where(file => !Path.GetFullPath(file).StartsWith(sharedAnalyzerSources, StringComparison.OrdinalIgnoreCase))
			.ToLookup(file => OwningProjectDirectory(projectDirectories, file));

		Dictionary<string, string> fileContents = filesByProjectDirectory
			.SelectMany(static group => group)
			.ToDictionary(static file => file, File.ReadAllText, StringComparer.Ordinal);

		HashSet<string> knownNamespaces = new(
			fileContents.Values.SelectMany(text => _namespaceDeclaration.Matches(text).Select(static match => match.Groups[1].Value)),
			StringComparer.Ordinal);

		List<string> violations = [];

		// Act
		foreach ((ProjectNode project, string projectDirectory) in projectDirectories.Where(static candidate => candidate.Project.Tier != ProjectTier.App))
		{
			HashSet<string> requiredNamespaces = new(
				filesByProjectDirectory[projectDirectory]
					.Select(file => fileContents[file])
					.Where(static text => _publicTypeDeclaration.IsMatch(text))
					.SelectMany(text => _namespaceDeclaration.Matches(text).Select(static match => match.Groups[1].Value)),
				StringComparer.Ordinal);

			if (requiredNamespaces.Count == 0)
			{
				continue;
			}

			ImmutableArray<string> declared = ReadProjectUsings(Path.Combine(projectDirectory, "build", "Project.props"));

			violations.AddRange(requiredNamespaces
				.Where(ns => !IsCovered(ns, declared, knownNamespaces))
				.Select(ns => $"{project.Name}: {ns}"));
		}

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Public namespaces missing a build/Project.props <Using> entry", violations));
	}

	/// <summary>
	/// Resolves the most specific project directory that contains <paramref name="filePath"/> — the file's own
	/// project, not an ancestor whose directory the file's project happens to nest under (for example
	/// <c>Ui.Shell</c> nests under the <c>Ui</c> project's directory but is a separate project).
	/// </summary>
	/// <param name="projectDirectoriesByDescendingLength">
	/// Every project paired with its absolute directory, ordered longest-directory-first so the first match found
	/// is always the most specific one.
	/// </param>
	/// <param name="filePath">The absolute path of the file to resolve.</param>
	/// <returns>The absolute directory of the file's owning project.</returns>
	private static string OwningProjectDirectory(ImmutableArray<(ProjectNode Project, string Directory)> projectDirectoriesByDescendingLength, string filePath)
	{
		string fileDirectory = Path.GetDirectoryName(filePath)!;

		return projectDirectoriesByDescendingLength
			.First(candidate => fileDirectory.Equals(candidate.Directory, StringComparison.OrdinalIgnoreCase)
				|| fileDirectory.StartsWith(candidate.Directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
			.Directory;
	}

	/// <summary>
	/// Reads the <c>&lt;Using Include="..."&gt;</c> entries declared in a <c>build/Project.props</c> file's
	/// <c>Project Usings</c> item group.
	/// </summary>
	/// <param name="propsFile">The absolute path of the <c>build/Project.props</c> file.</param>
	/// <returns>The declared entries, or an empty array when the file does not exist.</returns>
	private static ImmutableArray<string> ReadProjectUsings(string propsFile)
	{
		if (!File.Exists(propsFile))
		{
			return [];
		}

		return
		[
			.. XDocument.Load(propsFile)
				.Descendants("ItemGroup")
				.Where(static group => (string?)group.Attribute("Label") == "Project Usings")
				.Descendants("Using")
				.Select(static element => element.Attribute("Include")?.Value)
				.Where(static include => !string.IsNullOrWhiteSpace(include))
				.Select(static include => include!)
		];
	}

	/// <summary>
	/// Reports whether <paramref name="ns"/> is covered by a declared entry: either an exact namespace-level match,
	/// or a type-level entry whose parent namespace is <paramref name="ns"/> — but only when that entry is not
	/// itself a real namespace elsewhere in the tree, which would make it a sub-namespace rather than a type.
	/// </summary>
	private static bool IsCovered(string ns, ImmutableArray<string> declared, HashSet<string> knownNamespaces)
		=> declared.Any(entry => entry == ns || (ParentOf(entry) == ns && !knownNamespaces.Contains(entry)));

	private static string ParentOf(string typeOrNamespace)
	{
		int lastDot = typeOrNamespace.LastIndexOf('.');
		return lastDot < 0 ? typeOrNamespace : typeOrNamespace[..lastDot];
	}

	/// <summary>
	/// Reports whether a discovered file sits inside a directory this rule never scans — build output or a
	/// dependency tree, neither of which is author-declared source.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root. Folders above it are not examined.</param>
	/// <param name="file">The absolute path of the discovered file.</param>
	/// <returns><see langword="true"/> when the path below the root passes through an excluded directory.</returns>
	private static bool IsInExcludedDirectory(string repositoryRoot, string file)
		=> Path
			.GetRelativePath(repositoryRoot, file)
			.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
			.Any(static segment =>
				segment.Equals("node_modules", StringComparison.OrdinalIgnoreCase)
				|| segment.Equals("bin", StringComparison.OrdinalIgnoreCase)
				|| segment.Equals("obj", StringComparison.OrdinalIgnoreCase));
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class ProductArchitectureRuleTests
{
	/// <summary>
	/// Compares the projects that the root build file forces to <c>IsAotCompatible=false</c> with the projects that must and must not be forced. Only a group whose assignment carries no condition of its own counts: a
	/// guarded assignment (<c>'$(IsAotCompatible)' == ''</c>) is dead behind the root default that has already set the property.
	/// </summary>
	/// <param name="rootProps">The root <c>Directory.Build.props</c>.</param>
	/// <param name="mustBeForced">The project names that must be forced off.</param>
	/// <param name="mustKeepTheDefault">The project names that must not be forced off.</param>
	/// <returns>One line per name on the wrong side; empty when both lists are right.</returns>
	private static List<string> FindAotForcingMismatches(XDocument rootProps, IEnumerable<string> mustBeForced, IEnumerable<string> mustKeepTheDefault)
	{
		List<string?> conditions =
		[
			.. rootProps.Descendants("PropertyGroup")
				.Where(static group => group.Elements("IsAotCompatible").Any(static element => element.Attribute("Condition") is null
					&& string.Equals(element.Value.Trim(), "false", StringComparison.OrdinalIgnoreCase)))
				.Select(static group => group.Attribute("Condition")?.Value),
		];

		bool IsForced(string name) => conditions.Any(condition => MSBuildConditionEvaluator.AppliesTo(condition, name));

		return
		[
			.. mustBeForced.Distinct(StringComparer.Ordinal).Where(name => !IsForced(name)).Select(static name => $"{name} is not forced to IsAotCompatible=false by the root build file"),
			.. mustKeepTheDefault.Distinct(StringComparer.Ordinal).Where(IsForced).Select(static name => $"{name} is forced to IsAotCompatible=false by the root build file"),
		];
	}

	/// <summary>
	/// Finds the project files that set <c>IsAotCompatible</c> to <c>true</c> themselves, which a project file can do whatever the build files above it say.
	/// </summary>
	/// <param name="projects">The project names with their parsed project files.</param>
	/// <returns>One line per project that opts in.</returns>
	private static List<string> FindAotOptIns(IEnumerable<(string Name, XDocument Document)> projects) =>
	[
		.. projects
			.Where(static project => project.Document.Descendants("IsAotCompatible").Any(static element => string.Equals(element.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase)))
			.Select(static project => $"{project.Name} sets IsAotCompatible=true"),
	];

	/// <summary>
	/// Loads the build files that can set a property of a project: every <c>Directory.Build.props</c> from the repository root down to the project folder, each of which imports its parent first, and then the project file.
	/// </summary>
	/// <param name="repositoryRoot">The absolute repository root.</param>
	/// <param name="relativePath">The project file path relative to the repository root.</param>
	/// <returns>The documents in the order MSBuild reads their assignments.</returns>
	private static List<XDocument> LoadBuildDocuments(string repositoryRoot, string relativePath)
	{
		List<string> folders = [repositoryRoot];

		foreach (string segment in relativePath.Split('/')[..^1])
		{
			folders.Add(Path.Combine(folders[^1], segment));
		}

		return
		[
			.. folders.Select(static folder => Path.Combine(folder, "Directory.Build.props")).Where(File.Exists).Select(static file => XDocument.Load(file)),
			XDocument.Load(Path.Combine(repositoryRoot, relativePath)),
		];
	}

	/// <summary>
	/// Reads the value that <c>IsAotCompatible</c> ends with for a project.
	/// </summary>
	/// <param name="buildDocuments">The build files in the order MSBuild reads them.</param>
	/// <param name="projectName">The project name, which the name conditions are evaluated against.</param>
	/// <returns><see langword="true"/> when the project claims AOT compatibility.</returns>
	private static bool ClaimsAotCompatibility(IEnumerable<XDocument> buildDocuments, string projectName)
	{
		string? value = null;

		foreach (XElement element in buildDocuments.SelectMany(static document => document.Descendants("IsAotCompatible")))
		{
			bool applies = element.AncestorsAndSelf()
				.Select(static node => node.Attribute("Condition")?.Value)
				.All(condition => string.Equals(condition?.Replace(" ", string.Empty, StringComparison.Ordinal), "'$(IsAotCompatible)'==''", StringComparison.Ordinal)
					? value is null
					: MSBuildConditionEvaluator.AppliesTo(condition, projectName));

			if (applies)
			{
				value = element.Value.Trim();
			}
		}

		return string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>
	/// Finds the declared and injected references from a claiming library to a project without the claim, and the allow-list entries that are stale or unexplained.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <param name="claiming">The names of the projects that claim AOT compatibility.</param>
	/// <param name="central">The references the shared build files inject.</param>
	/// <param name="allowed">The references that may stay, each with its reason.</param>
	/// <returns>One line per finding, in ordinal order.</returns>
	private static List<string> FindAotClaimBreaks(ProjectReferenceGraph graph, HashSet<string> claiming, CentralReferences central, IReadOnlyList<(string From, string To, string Reason)> allowed)
	{
		// CodeTools is the source generator: it runs in the compiler and no package depends on it.
		List<(string From, string To)> breaks =
		[
			.. graph.Projects
				.Where(project => project.Tier != ProjectTier.App && claiming.Contains(project.Name))
				.SelectMany(project => project.References.Select(static edge => edge.Name)
					.Concat(central.ProjectsFor(project.Name))
					.Distinct(StringComparer.Ordinal)
					.Where(name => name != "CodeTools" && name != project.Name && graph.Find(name) is not null && !claiming.Contains(name))
					.Select(name => (project.Name, name))),
		];

		List<string> findings =
		[
			.. breaks
				.Where(edge => !allowed.Any(entry => entry.From == edge.From && entry.To == edge.To))
				.Select(static edge => $"{edge.From} claims AOT compatibility and references {edge.To}, which does not"),
			.. allowed.Where(entry => !breaks.Contains((entry.From, entry.To))).Select(static entry => $"the allow-list entry {entry.From} -> {entry.To} matches no reference"),
			.. allowed.Where(static entry => string.IsNullOrWhiteSpace(entry.Reason)).Select(static entry => $"the allow-list entry {entry.From} -> {entry.To} has no reason"),
		];

		findings.Sort(StringComparer.Ordinal);
		return findings;
	}

	/// <summary>
	/// Asserts that the lines that a rule produced are the expected lines, in the same order and with the same repeats. A failure names every line that is missing and every line that is unexpected and, always, the order the rule produced.
	/// </summary>
	/// <param name="expected">The expected lines, in the order the rule orders them.</param>
	/// <param name="actual">The lines that the rule produced.</param>
	private static void AssertLines(IEnumerable<string> expected, IEnumerable<string> actual)
	{
		List<string> expectedLines = [.. expected];
		List<string> actualLines = [.. actual];
		List<string> missing = [.. expectedLines.Except(actualLines, StringComparer.Ordinal).Order(StringComparer.Ordinal)];
		List<string> unexpected = [.. actualLines.Except(expectedLines, StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		Assert.True(
			expectedLines.SequenceEqual(actualLines, StringComparer.Ordinal),
			$"{ViolationMessage.Describe("Expected lines that are missing", missing)}{Environment.NewLine}{ViolationMessage.Describe("Lines that are not expected", unexpected)}{Environment.NewLine}{ViolationMessage.Describe("Lines the rule produced, in order", actualLines)}");
	}

	private static List<string> FindUnsanctionedCrossProductReferences(ProjectReferenceGraph graph)
	{
		List<string> violations = [];

		foreach (ProjectNode project in graph.Projects.Where(static p => p.Tier != ProjectTier.App))
		{
			string? sanctioned = SanctionedEngineTarget(project);

			foreach (ProjectEdge edge in project.References.OrderBy(static edge => edge.Name, StringComparer.Ordinal))
			{
				if (graph.Find(edge.Name) is not { } reference
					|| reference.Product == project.Product
					|| reference.Product == "foundation"
					|| string.Equals(reference.Name, sanctioned, StringComparison.Ordinal)
					|| IsSanctionedAnalyzer(project, edge)
					|| IsSanctionedSsh(project, reference))
				{
					continue;
				}

				violations.Add($"{project.Name} ({project.Product}) -> {reference.Name} ({reference.Product}) in {project.RelativePath}");
			}
		}

		return violations;
	}

	private static List<string> FindUnsanctionedCrossProductReaches(ProjectReferenceGraph graph)
	{
		List<string> violations = [];

		foreach (ProjectNode project in graph.Projects.Where(static p => p.Tier != ProjectTier.App))
		{
			HashSet<string> permittedViaException = new(
				SanctionedEngineTarget(project) is { } sanctioned && graph.Find(sanctioned) is { } target
					? graph.TransitiveDependenciesOf(target).Prepend(target).Select(static p => p.Name)
					: Enumerable.Empty<string>(),
				StringComparer.Ordinal);
			permittedViaException.UnionWith(SshReachedThroughTransport(graph, project));

			foreach (ProjectNode dependency in graph.TransitiveDependenciesOf(project).OrderBy(static dependency => dependency.Name, StringComparer.Ordinal))
			{
				if (dependency.Product == project.Product || dependency.Product == "foundation" || permittedViaException.Contains(dependency.Name) || IsSanctionedSsh(project, dependency))
				{
					continue;
				}

				violations.Add($"{project.Name} ({project.Product}) reaches {dependency.Name} ({dependency.Product})");
			}
		}

		return violations;
	}

	/// <summary>
	/// Finds every non-composition-root project of one engine family that reaches a project of the other, directly or transitively.
	/// </summary>
	/// <param name="graph">The project graph.</param>
	/// <returns>One <c>"A reaches B"</c> line per crossing; empty when the families are isolated.</returns>
	private static List<string> FindEngineFamilyCrossings(ProjectReferenceGraph graph)
	{
		List<string> violations = [];

		foreach (ProjectNode project in graph.Projects.Where(static p => p.Tier != ProjectTier.App))
		{
			bool fromDTFx = IsDTFxFamily(project.Name);
			bool fromWorkflow = IsWorkflowFamily(project.Name);

			if (!fromDTFx && !fromWorkflow)
			{
				continue;
			}

			violations.AddRange(graph.TransitiveDependenciesOf(project)
				.Where(dependency => (fromDTFx && IsWorkflowFamily(dependency.Name)) || (fromWorkflow && IsDTFxFamily(dependency.Name)))
				.Select(dependency => $"{project.Name} reaches {dependency.Name}")
				.Order(StringComparer.Ordinal));
		}

		return violations;
	}

	/// <summary>
	/// Finds every <c>ProjectReference</c> of the project files beneath the search folders that resolves into a folder directly under the repository root.
	/// </summary>
	/// <param name="repositoryRoot">The absolute repository root.</param>
	/// <param name="searchFolders">The folders under the root whose project files are checked.</param>
	/// <param name="forbiddenFolder">The folder under the root that nothing may reference.</param>
	/// <returns>One <c>"project -> target"</c> line per offending reference, relative to the root with forward slashes; empty when the rule holds.</returns>
	private static List<string> FindReferencesIntoFolder(string repositoryRoot, IEnumerable<string> searchFolders, string forbiddenFolder)
	{
		string forbidden = Path.GetFullPath(Path.Combine(repositoryRoot, forbiddenFolder)) + Path.DirectorySeparatorChar;
		List<string> violations = [];

		foreach (string folder in searchFolders)
		{
			string directory = Path.Combine(repositoryRoot, folder);

			if (!Directory.Exists(directory))
			{
				continue;
			}

			foreach (string projectFile in Directory.EnumerateFiles(directory, "*.csproj", SearchOption.AllDirectories).Where(file => !ProjectReferenceGraph.IsInExcludedDirectory(repositoryRoot, file)))
			{
				string projectDirectory = Path.GetDirectoryName(projectFile)!;

				foreach (string include in XDocument.Load(projectFile)
					.Descendants("ProjectReference")
					.Select(static element => element.Attribute("Include")?.Value)
					.Where(static include => !string.IsNullOrWhiteSpace(include) && !include.Contains("$(", StringComparison.Ordinal))
					.Select(static include => include!))
				{
					string target = Path.GetFullPath(Path.Combine(projectDirectory, include.Replace('\\', Path.DirectorySeparatorChar)));

					if (target.StartsWith(forbidden, StringComparison.Ordinal))
					{
						violations.Add($"{RelativeToRoot(repositoryRoot, projectFile)} -> {RelativeToRoot(repositoryRoot, target)}");
					}
				}
			}
		}

		return violations;
	}

	private static string RelativeToRoot(string repositoryRoot, string path) => Path.GetRelativePath(repositoryRoot, path).Replace('\\', '/');

	private static void WriteProject(DirectoryInfo root, string relativePath, params IReadOnlyList<string> references)
	{
		string file = Path.Combine(root.FullName, relativePath);
		Directory.CreateDirectory(Path.GetDirectoryName(file)!);
		XElement project = new("Project", new XAttribute("Sdk", "Microsoft.NET.Sdk"), new XElement("ItemGroup", references.Select(static reference => new XElement("ProjectReference", new XAttribute("Include", reference)))));
		project.Save(file);
	}

	private static ProjectNode SyntheticIn(string product, string relativeFolder, string name, params IReadOnlyList<string> references) =>
		Synthetic(name, references) with { Product = product, RelativePath = $"src/{product}/{relativeFolder}/{name}.csproj" };

	private static ProjectNode Synthetic(string name, params IReadOnlyList<string> references) =>
		new(
			name,
			$"src/synthetic/{name}/{name}.csproj",
			ProjectTier.Library,
			null,
			[.. references.Select(static reference => new ProjectEdge(reference, $"/synthetic/{reference}/{reference}.csproj"))]);

	private static ProjectReferenceGraph SyntheticGraph(params IReadOnlyList<ProjectNode> nodes) => ProjectReferenceGraph.Create("/synthetic", nodes);

	/// <summary>
	/// Reads the <c>PackageReference</c> Include values a project declares directly in its own <c>.csproj</c> file.
	/// </summary>
	/// <param name="graph">The graph the project belongs to, used to resolve its absolute path.</param>
	/// <param name="project">The project to read.</param>
	/// <returns>The declared package names, in declaration order.</returns>
	private static IEnumerable<string> ReadPackageReferences(ProjectReferenceGraph graph, ProjectNode project)
		=> XDocument.Load(Path.Combine(graph.RepositoryRoot, project.RelativePath))
			.Descendants("PackageReference")
			.Select(static element => element.Attribute("Include")?.Value)
			.Where(static include => !string.IsNullOrWhiteSpace(include))
			.Select(static include => include!);
}

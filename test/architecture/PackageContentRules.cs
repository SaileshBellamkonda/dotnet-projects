// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// A package of <c>package-content.json</c>: what the packed file of a project must hold.
/// </summary>
/// <param name="Id">The package id.</param>
/// <param name="Project">The repository-relative path of the project.</param>
/// <param name="Readme">The read-me the package declares, or <see langword="null"/> when it has none.</param>
/// <param name="Files">The entries the package must hold, beside the read-me.</param>
internal sealed record ListedPackage(string Id, string Project, string? Readme, ImmutableArray<string> Files);

/// <summary>
/// What a library project packs beside its assembly.
/// </summary>
/// <param name="Project">The repository-relative path of the project.</param>
/// <param name="PackageId">The id of its package.</param>
/// <param name="Readme">The value of <c>PackageReadmeFile</c>, or <see langword="null"/> when the project sets none.</param>
/// <param name="StaticAssets">The package entries of its static web assets.</param>
internal sealed record PackingProject(string Project, string PackageId, string? Readme, ImmutableArray<string> StaticAssets);

/// <summary>
/// Keeps <c>package-content.json</c>, the list that <c>scripts/pwsh/Test-PackageContent.ps1</c> holds the packed files
/// to, in step with the files of the projects, and keeps the CI workflow running that script.
/// </summary>
/// <remarks>
/// The script opens the packages and these rules read the sources, so each covers what the other cannot see: a package
/// that lost a file the project still has, and a file that left a project, or joined it, without the list.
/// </remarks>
internal static class PackageContentRules
{
	/// <summary>The list of the files the packages must hold.</summary>
	public const string MANIFEST_PATH = "package-content.json";

	/// <summary>The CI workflow.</summary>
	public const string WORKFLOW_PATH = ".github/workflows/build-and-publish.yml";

	/// <summary>The command of the build job that checks the script itself.</summary>
	public const string SELF_TEST_COMMAND = "./scripts/pwsh/Test-PackageContent.ps1 -SelfTest";

	/// <summary>The command of the pack job that checks the packages.</summary>
	public const string CHECK_COMMAND = "./scripts/pwsh/Test-PackageContent.ps1 -PackageDirectory artifacts/nupkg";

	/// <summary>The folder of a package that holds its static web assets.</summary>
	private const string ASSET_FOLDER = "staticwebassets/";

	/// <summary>The folder of a project whose files are static web assets.</summary>
	private const string WEB_ROOT = "wwwroot/";

	/// <summary>The notice that a package with fonts ships.</summary>
	private const string FONT_NOTICE = "THIRD-PARTY-NOTICES.Fonts.md";

	/// <summary>The licence file that stands beside the fonts of a family.</summary>
	private const string FONT_LICENSE = "OFL.txt";

	/// <summary>The folder of a package that holds third-party scripts.</summary>
	private const string VENDOR_FOLDER = ASSET_FOLDER + "vendor/";

	/// <summary>The notice that a package with third-party scripts ships.</summary>
	private const string SCRIPT_NOTICE = "THIRD-PARTY-NOTICES.Scripts.md";

	/// <summary>The files of a Razor class library package that list its static web assets.</summary>
	private static readonly ImmutableArray<string> _assetListFiles =
		["build/Microsoft.AspNetCore.StaticWebAssets.props", "build/Microsoft.AspNetCore.StaticWebAssetEndpoints.props"];

	/// <summary>The folder below which every project packs code copied from testcontainers-dotnet.</summary>
	private const string BERTH_FOLDER = "src/berth/";

	/// <summary>The notice that a package with that copied code ships.</summary>
	private const string BERTH_NOTICE = "THIRD-PARTY-NOTICES.testcontainers-dotnet.md";

	/// <summary>
	/// Reads the list.
	/// </summary>
	/// <param name="json">The text of <c>package-content.json</c>.</param>
	/// <returns>The listed packages.</returns>
	public static ImmutableArray<ListedPackage> ParseList(string json)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(json);

		JsonObject packages = JsonNode.Parse(json)!["packages"]!.AsObject();

		return [.. packages.Select(static pair => ParsePackage(pair.Key, pair.Value!.AsObject()))];
	}

	/// <summary>
	/// Reads, for every project under <c>src/</c> that ships as a library, the read-me and the static files it packs.
	/// </summary>
	/// <param name="graph">The projects of the repository.</param>
	/// <returns>One entry for each project outside <c>src/apps/</c>.</returns>
	public static ImmutableArray<PackingProject> ReadProjects(ProjectReferenceGraph graph)
	{
		ArgumentNullException.ThrowIfNull(graph);

		IReadOnlyList<string> files = RepositoryFiles.Enumerate(graph.RepositoryRoot, "src");
		string[] folders = [.. graph.Projects.Select(static project => FolderOf(project.RelativePath))];

		return
		[
			.. graph.Projects
				.Where(static project => project.Tier != ProjectTier.App)
				.Select(project =>
				{
					string folder = FolderOf(project.RelativePath);

					return new PackingProject(
						project.RelativePath,
						"GoldBull." + project.Name,
						ReadmeOf(Path.Combine(graph.RepositoryRoot, project.RelativePath)),
						StaticAssetsOf(files, folder, folders.Where(other => other.StartsWith(folder + "/", StringComparison.Ordinal))));
				}),
		];
	}

	/// <summary>
	/// Names the package entries of the static web assets of a project: the files of its <c>wwwroot</c> and the scripts
	/// that stand beside its components.
	/// </summary>
	/// <param name="files">Repository-relative paths with forward slashes.</param>
	/// <param name="projectFolder">The folder of the project.</param>
	/// <param name="nestedFolders">The folders of the projects nested in it, whose files are theirs.</param>
	/// <returns>The entries, in ordinal order.</returns>
	public static ImmutableArray<string> StaticAssetsOf(IEnumerable<string> files, string projectFolder, IEnumerable<string> nestedFolders)
	{
		ArgumentNullException.ThrowIfNull(files);
		ArgumentException.ThrowIfNullOrWhiteSpace(projectFolder);
		ArgumentNullException.ThrowIfNull(nestedFolders);

		string root = projectFolder + "/";
		string[] nested = [.. nestedFolders.Select(static folder => folder + "/")];

		return
		[
			.. files
				.Where(file => file.StartsWith(root, StringComparison.Ordinal) && !nested.Any(folder => file.StartsWith(folder, StringComparison.Ordinal)))
				.Select(file => AssetEntryOf(file[root.Length..]))
				.OfType<string>()
				.Order(StringComparer.Ordinal),
		];
	}

	/// <summary>
	/// Judges the list against the projects.
	/// </summary>
	/// <param name="listed">The listed packages.</param>
	/// <param name="projects">The library projects.</param>
	/// <returns>One message per problem; empty when the list and the projects agree.</returns>
	public static List<string> FindListViolations(IReadOnlyCollection<ListedPackage> listed, IReadOnlyCollection<PackingProject> projects)
	{
		ArgumentNullException.ThrowIfNull(listed);
		ArgumentNullException.ThrowIfNull(projects);

		List<string> violations =
		[
			.. projects
				.Where(project => (project.Readme is not null || !project.StaticAssets.IsEmpty || IsBerthProject(project.Project))
					&& !listed.Any(package => string.Equals(package.Project, project.Project, StringComparison.Ordinal)))
				.Select(static project => $"{project.Project}: packs static files, a read-me or copied code and {MANIFEST_PATH} does not list its package"),
		];

		foreach (ListedPackage package in listed)
		{
			PackingProject? project = projects.FirstOrDefault(candidate => string.Equals(candidate.Project, package.Project, StringComparison.Ordinal));
			if (project is null)
			{
				violations.Add($"{package.Id}: '{package.Project}' is not a library project under src/");
				continue;
			}

			violations.AddRange(FindPackageViolations(package, project));
		}

		return violations;
	}

	/// <summary>
	/// Judges whether the workflow runs the script: its self-test in the build job, and the check of the packages after
	/// they are packed and before they are uploaded.
	/// </summary>
	/// <param name="workflow">The text of the workflow.</param>
	/// <returns>One message per problem; empty when the script is wired.</returns>
	public static List<string> FindWorkflowViolations(string workflow)
	{
		ArgumentNullException.ThrowIfNull(workflow);

		List<string> violations = [];
		if (!JobLines(workflow, "build").Contains("run: " + SELF_TEST_COMMAND, StringComparer.Ordinal))
		{
			violations.Add($"build: no step runs {SELF_TEST_COMMAND}");
		}

		string[] pack = JobLines(workflow, "pack");
		int packed = Array.FindIndex(pack, static line => line.StartsWith("run: dotnet pack ", StringComparison.Ordinal));
		int check = Array.IndexOf(pack, "run: " + CHECK_COMMAND);
		int upload = Array.FindIndex(pack, static line => line.StartsWith("uses: actions/upload-artifact@", StringComparison.Ordinal));
		if (packed < 0 || check < packed || upload < check)
		{
			violations.Add($"pack: no step runs {CHECK_COMMAND} after 'dotnet pack' and before the upload");
		}

		return violations;
	}

	/// <summary>
	/// Reads one entry of the list.
	/// </summary>
	/// <param name="id">The package id, the key of the entry.</param>
	/// <param name="entry">The entry.</param>
	/// <returns>The listed package.</returns>
	private static ListedPackage ParsePackage(string id, JsonObject entry) => new(
		id,
		entry["project"]!.GetValue<string>(),
		entry["readme"]?.GetValue<string>(),
		[.. entry["files"]!.AsArray().Select(static file => file!.GetValue<string>())]);

	/// <summary>
	/// Judges one listed package against its project.
	/// </summary>
	/// <param name="package">The listed package.</param>
	/// <param name="project">Its project.</param>
	/// <returns>One message per problem.</returns>
	private static IEnumerable<string> FindPackageViolations(ListedPackage package, PackingProject project)
	{
		if (!string.Equals(package.Id, project.PackageId, StringComparison.Ordinal))
		{
			yield return $"{package.Id}: the package of '{project.Project}' is '{project.PackageId}'";
		}

		if (!string.Equals(package.Readme, project.Readme, StringComparison.Ordinal))
		{
			yield return $"{package.Id}: the list names the read-me '{package.Readme}' and the project '{project.Readme}'";
		}

		foreach (string asset in project.StaticAssets.Except(package.Files, StringComparer.Ordinal))
		{
			yield return $"{package.Id}: the static file '{asset}' of the project is not listed";
		}

		foreach (string entry in package.Files.Where(file => file.StartsWith(ASSET_FOLDER, StringComparison.Ordinal) && !project.StaticAssets.Contains(file, StringComparer.Ordinal)))
		{
			yield return $"{package.Id}: '{entry}' is listed and the project has no such file";
		}

		if (!project.StaticAssets.IsEmpty)
		{
			string[] loaders = [.. _assetListFiles, $"build/{package.Id}.props", $"buildTransitive/{package.Id}.props"];
			foreach (string loader in loaders.Except(package.Files, StringComparer.Ordinal))
			{
				yield return $"{package.Id}: '{loader}', without which a consumer does not serve the static files, is not listed";
			}
		}

		string[] fonts = [.. package.Files.Where(static file => file.EndsWith(".woff2", StringComparison.Ordinal))];
		foreach (string license in fonts.Select(static font => font[..(font.LastIndexOf('/') + 1)] + FONT_LICENSE).Distinct(StringComparer.Ordinal))
		{
			if (!package.Files.Contains(license, StringComparer.Ordinal))
			{
				yield return $"{package.Id}: the font licence '{license}' is not listed";
			}
		}

		if (fonts.Length > 0 && !package.Files.Contains(FONT_NOTICE, StringComparer.Ordinal))
		{
			yield return $"{package.Id}: ships fonts and '{FONT_NOTICE}' is not listed";
		}

		if (package.Files.Any(static file => file.StartsWith(VENDOR_FOLDER, StringComparison.Ordinal))
			&& !package.Files.Contains(SCRIPT_NOTICE, StringComparer.Ordinal))
		{
			yield return $"{package.Id}: ships third-party scripts and '{SCRIPT_NOTICE}' is not listed";
		}

		if (IsBerthProject(package.Project) && !package.Files.Contains(BERTH_NOTICE, StringComparer.Ordinal))
		{
			yield return $"{package.Id}: ships copied code and '{BERTH_NOTICE}' is not listed";
		}
	}

	/// <summary>
	/// Tells whether a project packs code copied from testcontainers-dotnet.
	/// </summary>
	/// <param name="projectPath">The repository-relative path of the project, with forward slashes.</param>
	/// <returns><see langword="true"/> for a project below <c>src/berth/</c>.</returns>
	private static bool IsBerthProject(string projectPath) => projectPath.StartsWith(BERTH_FOLDER, StringComparison.Ordinal);

	/// <summary>
	/// Names the package entry of a file of a project, if it is a static web asset.
	/// </summary>
	/// <param name="relativePath">The path of the file below the folder of the project.</param>
	/// <returns>The entry, or <see langword="null"/> when the file is not a static web asset.</returns>
	private static string? AssetEntryOf(string relativePath)
	{
		if (relativePath.StartsWith(WEB_ROOT, StringComparison.Ordinal))
		{
			return ASSET_FOLDER + relativePath[WEB_ROOT.Length..];
		}

		return relativePath.EndsWith(".razor.js", StringComparison.Ordinal) ? ASSET_FOLDER + relativePath : null;
	}

	/// <summary>
	/// Gets the folder of a project file.
	/// </summary>
	/// <param name="projectPath">The repository-relative path of the project, with forward slashes.</param>
	/// <returns>The folder, with forward slashes and no trailing one.</returns>
	private static string FolderOf(string projectPath) => projectPath[..projectPath.LastIndexOf('/')];

	/// <summary>
	/// Reads <c>PackageReadmeFile</c> of a project file.
	/// </summary>
	/// <param name="projectFile">The absolute path of the project file.</param>
	/// <returns>The value, or <see langword="null"/> when the project sets none.</returns>
	private static string? ReadmeOf(string projectFile) => XDocument.Load(projectFile).Descendants("PackageReadmeFile").LastOrDefault()?.Value.Trim();

	/// <summary>
	/// Gets the trimmed lines of one job of the workflow: everything indented below its key.
	/// </summary>
	/// <param name="workflow">The text of the workflow.</param>
	/// <param name="job">The key of the job.</param>
	/// <returns>The lines; empty when there is no such job.</returns>
	private static string[] JobLines(string workflow, string job)
	{
		string[] lines = workflow.ReplaceLineEndings("\n").Split('\n');
		int start = Array.IndexOf(lines, $"  {job}:");

		return start < 0
			? []
			: [.. lines.Skip(start + 1).TakeWhile(static line => string.IsNullOrWhiteSpace(line) || line.StartsWith("    ", StringComparison.Ordinal)).Select(static line => line.Trim())];
	}
}

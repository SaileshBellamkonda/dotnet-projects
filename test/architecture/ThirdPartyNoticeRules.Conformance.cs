// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

internal static partial class ThirdPartyNoticeRules
{
	/// <summary>
	/// Judges the version-file marker of the vendored template folders against the tracked files.
	/// </summary>
	/// <param name="folders">The folders, as <see cref="VendoredTemplateFolders"/> lists them.</param>
	/// <param name="trackedFiles">The tracked files below <c>src/</c>, as repository-relative paths.</param>
	/// <returns>
	/// One message per problem; empty when the list and the tracked files agree. The problems are: a listed folder that lacks the
	/// version file, and a tracked version file whose folder is not listed. The central props file sets the family property for every
	/// project that holds the file, so an unlisted folder would ship a notice without its exemption and conformance wiring, and a
	/// listed folder without the file would ship no notice.
	/// </returns>
	public static List<string> FindVendoredFolderViolations(IReadOnlyList<string> folders, IReadOnlyCollection<string> trackedFiles)
	{
		ArgumentNullException.ThrowIfNull(folders);
		ArgumentNullException.ThrowIfNull(trackedFiles);

		HashSet<string> tracked = new(trackedFiles, StringComparer.Ordinal);
		HashSet<string> listed = new(folders, StringComparer.Ordinal);
		string versionSuffix = "/" + VENDORED_VERSION_FILE;
		List<string> violations = [];

		foreach (string folder in folders.Distinct(StringComparer.Ordinal))
		{
			if (!tracked.Contains(folder + versionSuffix))
			{
				violations.Add($"Vendored template folder '{folder}' has no {VENDORED_VERSION_FILE} file");
			}
		}

		foreach (string file in trackedFiles.Where(file => file.EndsWith(versionSuffix, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
		{
			string folder = file[..^versionSuffix.Length];

			if (!listed.Contains(folder))
			{
				violations.Add($"'{file}' marks '{folder}' as a vendored template folder, which the list of vendored template folders does not name");
			}
		}

		return violations;
	}

	/// <summary>
	/// Judges the list of conformance test projects against the test projects that bake the vendored template folders.
	/// </summary>
	/// <param name="listed">The listed projects, as <see cref="ConformanceProjects"/> gives them.</param>
	/// <param name="projects">The repository-relative path and the text of every test project of the repository.</param>
	/// <returns>
	/// One message per problem; empty when the listed projects are exactly the ones that bake <see cref="CONFORMANCE_BUNDLE_KEY"/>. The
	/// problems are: a project that bakes the key but is not listed, and a listed project that is not among the projects or does not bake the key.
	/// </returns>
	/// <exception cref="System.Xml.XmlException">A project text is not well-formed XML.</exception>
	public static List<string> FindConformanceDiscoveryViolations(IReadOnlyList<string> listed, IEnumerable<(string Path, string Text)> projects)
	{
		ArgumentNullException.ThrowIfNull(listed);
		ArgumentNullException.ThrowIfNull(projects);

		HashSet<string> baking = new(StringComparer.Ordinal);
		HashSet<string> all = new(StringComparer.Ordinal);

		foreach ((string path, string text) in projects)
		{
			all.Add(path);

			if (BakesKey(XDocument.Parse(text)))
			{
				baking.Add(path);
			}
		}

		List<string> violations =
		[
			.. baking
				.Where(path => !listed.Contains(path, StringComparer.Ordinal))
				.Order(StringComparer.Ordinal)
				.Select(static path => $"Project '{path}' bakes '{CONFORMANCE_BUNDLE_KEY}' but is not in the list of conformance projects"),
			.. listed
				.Where(path => !baking.Contains(path))
				.Select(path => all.Contains(path)
					? $"The listed conformance project '{path}' does not bake '{CONFORMANCE_BUNDLE_KEY}'"
					: $"The listed conformance project '{path}' is not a test project of the repository"),
		];

		return violations;
	}

	/// <summary>
	/// Judges the conformance test projects: each lists every vendored template folder and bakes the list.
	/// </summary>
	/// <param name="folders">The folders, as <see cref="VendoredTemplateFolders"/> lists them.</param>
	/// <param name="projects">The repository-relative path and the text of each conformance test project.</param>
	/// <returns>
	/// One message per problem; empty when every project lists exactly the folders and bakes them under
	/// <see cref="CONFORMANCE_BUNDLE_KEY"/> from its item list. The include path of an item is resolved against the folder of the
	/// project, so a path of the wrong depth names another folder. The problems are: a folder that a project does not list, a listed
	/// folder that is not in the list of folders, and a project that does not bake the key from its item list.
	/// </returns>
	/// <exception cref="System.Xml.XmlException">A project text is not well-formed XML.</exception>
	public static List<string> FindConformanceWiringViolations(IReadOnlyList<string> folders, IEnumerable<(string Path, string Text)> projects)
	{
		ArgumentNullException.ThrowIfNull(folders);
		ArgumentNullException.ThrowIfNull(projects);

		List<string> violations = [];

		foreach ((string path, string text) in projects)
		{
			XDocument document = XDocument.Parse(text);
			List<string> listed =
			[
				.. document
					.Descendants()
					.Where(static element => string.Equals(element.Name.LocalName, CONFORMANCE_FOLDER_ITEM, StringComparison.Ordinal))
					.Select(item => ResolveFolder(path, (string?)item.Attribute("Include") ?? string.Empty))
			];

			violations.AddRange(
				folders
					.Where(folder => !listed.Contains(folder, StringComparer.Ordinal))
					.Select(folder => $"Project '{path}' does not list the vendored template folder '{folder}' as a {CONFORMANCE_FOLDER_ITEM} item"));
			violations.AddRange(
				listed
					.Where(item => !folders.Contains(item, StringComparer.Ordinal))
					.Select(item => $"Project '{path}' lists the folder '{item}' as a {CONFORMANCE_FOLDER_ITEM} item, which the list of vendored template folders does not name"));

			if (!BakesItemList(document))
			{
				violations.Add($"Project '{path}' does not bake '{CONFORMANCE_BUNDLE_KEY}' from its {CONFORMANCE_FOLDER_ITEM} items, as {CONFORMANCE_BAKED_VALUE}");
			}
		}

		return violations;
	}

	/// <summary>
	/// Resolves the include path of a folder item, which a project writes relative to its own folder, to a repository-relative path.
	/// </summary>
	/// <param name="projectPath">The repository-relative path of the project file.</param>
	/// <param name="include">The include path, with either kind of separator; <c>.</c> and <c>..</c> segments are resolved.</param>
	/// <returns>
	/// The repository-relative path with forward slashes. A path that climbs above the repository root keeps the surplus <c>..</c>
	/// segments, so it never equals a folder of the repository.
	/// </returns>
	private static string ResolveFolder(string projectPath, string include)
	{
		List<string> segments = [.. projectPath.Replace('\\', '/').Split('/')[..^1]];

		foreach (string part in include.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
		{
			if (string.Equals(part, ".", StringComparison.Ordinal))
			{
				continue;
			}

			if (string.Equals(part, "..", StringComparison.Ordinal) && segments.Count > 0 && !string.Equals(segments[^1], "..", StringComparison.Ordinal))
			{
				segments.RemoveAt(segments.Count - 1);
			}
			else
			{
				segments.Add(part);
			}
		}

		return string.Join('/', segments);
	}

	/// <summary>
	/// Reports whether a conformance test project bakes the vendored template folders from its item list.
	/// </summary>
	/// <param name="project">The project file.</param>
	/// <returns>
	/// <see langword="true"/> when an assembly attribute item has <see cref="CONFORMANCE_BUNDLE_KEY"/> as its first parameter and, as its
	/// second parameter, exactly <see cref="CONFORMANCE_BAKED_VALUE"/>: another separator or transform is not the form the readers split.
	/// </returns>
	private static bool BakesItemList(XDocument project) =>
		BakingAttributes(project)
			.Any(static attribute => attribute
				.Elements()
				.Any(static value => string.Equals(value.Name.LocalName, "_Parameter2", StringComparison.Ordinal) && string.Equals(value.Value.Trim(), CONFORMANCE_BAKED_VALUE, StringComparison.Ordinal)));

	/// <summary>
	/// Reports whether a test project bakes <see cref="CONFORMANCE_BUNDLE_KEY"/> at all, in whatever form.
	/// </summary>
	/// <param name="project">The project file.</param>
	/// <returns><see langword="true"/> when an assembly attribute item has the key as its first parameter.</returns>
	private static bool BakesKey(XDocument project) => BakingAttributes(project).Any();

	/// <summary>
	/// Finds the assembly attribute items whose first parameter is <see cref="CONFORMANCE_BUNDLE_KEY"/>.
	/// </summary>
	/// <param name="project">The project file.</param>
	/// <returns>The parent elements of the first parameters that name the key.</returns>
	private static IEnumerable<XElement> BakingAttributes(XDocument project) =>
		project
			.Descendants()
			.Where(static element => string.Equals(element.Name.LocalName, "_Parameter1", StringComparison.Ordinal) && string.Equals(element.Value.Trim(), CONFORMANCE_BUNDLE_KEY, StringComparison.Ordinal))
			.Select(static key => key.Parent)
			.OfType<XElement>();
}

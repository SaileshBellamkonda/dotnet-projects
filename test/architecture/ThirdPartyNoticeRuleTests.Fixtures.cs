// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class ThirdPartyNoticeRuleTests
{
	/// <summary>
	/// The heading of the repository-only section of the sample.
	/// </summary>
	private const string REPOSITORY_ONLY_HEADING = "Gamma fixtures (repository only, not packaged)";

	/// <summary>
	/// The condition of the property group that derives the family property of the vendored templates, as a fixed literal of the
	/// form that the central props file is held to.
	/// </summary>
	private const string VALID_MARKER_CONDITION = " '$(EmbedsVendoredTemplates)' == '' And Exists('$(MSBuildProjectDirectory)/templates/NTC_TEMPLATES_VERSION') ";

	/// <summary>
	/// The condition of the sample target of the family Alpha: its property and the packable gate.
	/// </summary>
	private const string ALPHA_GATE = "'$(EmbedsAlpha)' == 'true' And '$(IsPackable)' == 'true'";

	/// <summary>
	/// The condition of the sample target of the family Beta: its property and the packable gate.
	/// </summary>
	private const string BETA_GATE = "'$(EmbedsBeta)' == 'true' And '$(IsPackable)' == 'true'";

	/// <summary>
	/// The condition of the sample target of a single package, as the real file gates the target of one package: its project name and
	/// the packable gate.
	/// </summary>
	private const string CORE_GATE = "'$(MSBuildProjectName)' == 'Package.Core' And '$(IsPackable)' == 'true'";

	/// <summary>
	/// The condition of the sample target of the package that owns the sample notice: its project name and the packable gate.
	/// </summary>
	private const string OWNER_GATE = "'$(MSBuildProjectName)' == 'Package.Owner' And '$(IsPackable)' == 'true'";

	/// <summary>
	/// The file that a sample target writes, as a fixed literal.
	/// </summary>
	private const string SHARED_OUTPUT = "obj/THIRD-PARTY-NOTICES.md";

	/// <summary>
	/// The place in the package where a sample target packs its file, as a fixed literal.
	/// </summary>
	private const string SHARED_PACKAGE_PATH = "THIRD-PARTY-NOTICES.md";

	/// <summary>
	/// Reads the text of a file of the real repository.
	/// </summary>
	/// <param name="relativePath">The repository-relative path.</param>
	/// <returns>The text of the file.</returns>
	private static string ReadRepositoryText(string relativePath)
	{
		string? text = RepositoryFiles.ReadText(ProjectReferenceGraph.Instance.RepositoryRoot, relativePath);
		Assert.True(text is not null, $"{relativePath} is binary or unreadable.");

		return text;
	}

	/// <summary>
	/// Reads the tracked C# files below <c>src/</c> of the real repository.
	/// </summary>
	/// <returns>The repository-relative path and the text of each file; a binary file is skipped.</returns>
	private static List<(string Path, string Text)> ReadRepositorySources()
	{
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<(string Path, string Text)> sources = [];

		foreach (string folder in ThirdPartyNoticeRules.ScannedFolders)
		{
			foreach (string path in RepositoryFiles.Enumerate(repositoryRoot, folder).Where(ThirdPartyNoticeRules.IsScannedSource))
			{
				if (RepositoryFiles.ReadText(repositoryRoot, path) is { } text)
				{
					sources.Add((path, text));
				}
			}
		}

		return sources;
	}

	/// <summary>
	/// Joins the lines of the sample notices file.
	/// </summary>
	/// <returns>The sample as notices text.</returns>
	private static string Notices() => string.Join('\n', _noticesLines);

	/// <summary>
	/// Builds a sample targets file.
	/// </summary>
	/// <param name="targets">The <c>Target</c> elements, as <see cref="TargetXml"/> builds them.</param>
	/// <returns>The text of an MSBuild file that holds the targets.</returns>
	private static string TargetsXml(params IReadOnlyList<string> targets) =>
		"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<Project>\n\t<PropertyGroup><Unrelated>true</Unrelated></PropertyGroup>\n" + string.Join('\n', targets) + "\n</Project>";

	/// <summary>
	/// Builds one target the way the real file writes it: the command is an attribute whose quotes are the entity <c>&amp;quot;</c>.
	/// </summary>
	/// <param name="name">The name of the target.</param>
	/// <param name="heading">The heading that the target extracts.</param>
	/// <returns>The text of the <c>Target</c> element.</returns>
	private static string TargetXml(string name, string heading) =>
		$"\t<Target Name=\"{name}\" BeforeTargets=\"_GetPackageFiles\"><Exec Command=\"pwsh -NoProfile -File &quot;script.ps1&quot; -SourcePath &quot;notices.md&quot; -SectionHeading &quot;{heading}&quot; -OutputPath &quot;out.md&quot;\" /></Target>";

	/// <summary>
	/// Builds one target with a <c>Condition</c> attribute, otherwise as <see cref="TargetXml(string, string)"/> builds it.
	/// </summary>
	/// <param name="name">The name of the target.</param>
	/// <param name="heading">The heading that the target extracts.</param>
	/// <param name="condition">The condition of the target; the attribute is left out when it is empty.</param>
	/// <returns>The text of the <c>Target</c> element.</returns>
	private static string TargetXml(string name, string heading, string condition) =>
		string.IsNullOrEmpty(condition)
			? TargetXml(name, heading)
			: $"\t<Target Name=\"{name}\" BeforeTargets=\"_GetPackageFiles\" Condition=\"{condition}\"><Exec Command=\"pwsh -NoProfile -File &quot;script.ps1&quot; -SourcePath &quot;notices.md&quot; -SectionHeading &quot;{heading}&quot; -OutputPath &quot;out.md&quot;\" /></Target>";

	/// <summary>
	/// Builds one target the way the real file writes it, with the file it writes and the place where it packs it: the output path is
	/// a property of the target, the script gets it as <c>-OutputPath</c>, and a <c>None</c> item packs the file.
	/// </summary>
	/// <param name="name">The name of the target.</param>
	/// <param name="heading">The heading that the target extracts.</param>
	/// <param name="condition">The condition of the target; the attribute is left out when it is empty.</param>
	/// <param name="output">The file that the target writes.</param>
	/// <param name="packagePath">The place in the package where the file is packed.</param>
	/// <returns>The text of the <c>Target</c> element.</returns>
	private static string PackingTargetXml(string name, string heading, string condition, string output, string packagePath) =>
		$"\t<Target Name=\"{name}\" BeforeTargets=\"_GetPackageFiles\"" + (string.IsNullOrEmpty(condition) ? string.Empty : $" Condition=\"{condition}\"") + ">"
		+ $"<PropertyGroup><_{name}Output>{output}</_{name}Output></PropertyGroup>"
		+ $"<Exec Command=\"pwsh -NoProfile -File &quot;script.ps1&quot; -SourcePath &quot;notices.md&quot; -SectionHeading &quot;{heading}&quot; -OutputPath &quot;$(_{name}Output)&quot;\" />"
		+ $"<ItemGroup><None Include=\"$(_{name}Output)\" Pack=\"true\" PackagePath=\"{packagePath}\" Visible=\"false\" /></ItemGroup></Target>";

	/// <summary>
	/// Reads the packable projects of the real repository: the tracked project files below <c>src/</c> and the tracked files that mark
	/// a project as a member of the vendored templates family.
	/// </summary>
	/// <returns>One entry per packable project.</returns>
	private static List<NoticeProject> ReadRepositoryProjects()
	{
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;
		IReadOnlyList<string> tracked = RepositoryFiles.Enumerate(repositoryRoot, "src");
		List<(string Path, string Text)> projectFiles = [.. tracked.Where(static path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)).Select(path => (path, ReadRepositoryText(path)))];

		return ThirdPartyNoticeRules.ReadProjects(projectFiles, tracked);
	}

	/// <summary>
	/// Matches the project-name clause of a target's condition, as the real file writes it, and captures the name.
	/// </summary>
	/// <returns>The compiled pattern, with the group <c>name</c>.</returns>
	[GeneratedRegex(@"\$\(MSBuildProjectName\)'\s*==\s*'(?<name>[^']+)'", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex NamedProjectGate();

	/// <summary>
	/// Builds a sample central props file that sets properties inside a property group.
	/// </summary>
	/// <param name="properties">The names of the properties to set to <c>true</c>.</param>
	/// <returns>The text of an MSBuild props file.</returns>
	private static string Props(params IReadOnlyList<string> properties) =>
		"<Project><PropertyGroup Condition=\" '$(IsPackable)' == 'true' \">" + string.Concat(properties.Select(static property => $"<{property}>true</{property}>")) + "</PropertyGroup></Project>";

	/// <summary>
	/// Builds a sample props file that sets the family property of the vendored templates in a property group with a condition.
	/// </summary>
	/// <param name="condition">The condition of the property group; the attribute is left out when it is empty.</param>
	/// <param name="value">The value of the property, written as it is.</param>
	/// <returns>The text of an MSBuild props file.</returns>
	private static string VendoredProps(string condition, string value) =>
		"<Project><PropertyGroup" + (string.IsNullOrEmpty(condition) ? string.Empty : " Condition=\"" + condition + "\"") + "><EmbedsVendoredTemplates>" + value + "</EmbedsVendoredTemplates></PropertyGroup></Project>";

	/// <summary>
	/// Builds a sample conformance test project: the folder items and the assembly attribute that bakes them.
	/// </summary>
	/// <param name="includes">The include paths of the folder items.</param>
	/// <returns>The text of the project file.</returns>
	private static string ConformanceProject(IReadOnlyList<string> includes) =>
		"<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup>"
		+ string.Concat(includes.Select(static include => $"<VendoredTemplateFolder Include=\"{include}\" />"))
		+ "</ItemGroup><ItemGroup><AssemblyAttribute Include=\"System.Reflection.AssemblyMetadataAttribute\"><_Parameter1>TextExtractBundleDirectory</_Parameter1><_Parameter2>@(VendoredTemplateFolder->'%(FullPath)', ';')</_Parameter2></AssemblyAttribute></ItemGroup></Project>";
}

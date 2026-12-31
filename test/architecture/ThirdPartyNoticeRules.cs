// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// One MSBuild target of the package-notice targets file, as far as the notice rules need it: its name and the section headings
/// that its <c>Exec</c> commands extract with <c>-SectionHeading "..."</c>.
/// </summary>
/// <param name="Name">The <c>Name</c> attribute of the target; empty when the attribute is missing.</param>
/// <param name="Headings">
/// The decoded heading of every <c>-SectionHeading</c> argument found in the <c>Command</c> attributes of the <c>Exec</c> tasks of the
/// target, in document order. A healthy target has exactly one.
/// </param>
/// <param name="Condition">The <c>Condition</c> attribute of the target; empty when the attribute is missing.</param>
/// <param name="OutputPath">
/// The file that the packaging script writes: the <c>-OutputPath "..."</c> argument of the first <c>Exec</c> that has one, with the
/// properties that the target itself sets substituted; empty when no <c>Exec</c> has the argument.
/// </param>
/// <param name="PackagePath">
/// The <c>PackagePath</c> of the first <c>None</c> item of the target that has <c>Pack="true"</c>, the place in the package where the
/// notice ends up; empty when the target packs nothing.
/// </param>
internal sealed record NoticeTarget(string Name, ImmutableArray<string> Headings, string Condition, string OutputPath, string PackagePath);

/// <summary>
/// A packable project as far as the notice targets are concerned: its name and the properties it has set to <c>true</c>. It is the
/// input of the rule that judges which targets match one project.
/// </summary>
/// <param name="Name">The name of the project, which is what <c>$(MSBuildProjectName)</c> evaluates to.</param>
/// <param name="TrueProperties">The names of the properties that are <c>true</c> for the project, the family properties among them.</param>
internal sealed record NoticeProject(string Name, ImmutableArray<string> TrueProperties);

/// <summary>
/// A notice that exactly one package ships, because that package holds the code or the files the notice is about: the section and the package that owns it.
/// </summary>
/// <param name="Heading">The heading of the section.</param>
/// <param name="ProjectName">The name of the project of the package that holds the code or the files and so ships the notice.</param>
internal sealed record NoticeOwner(string Heading, string ProjectName);

/// <summary>
/// A family of packages that ship the same notice section: one target packs the section for every project of the family, so that
/// a further package of the family needs no new target.
/// </summary>
/// <param name="Heading">The heading of the section that every package of the family ships.</param>
/// <param name="Property">
/// The name of the MSBuild property that marks a project as a member of the family. The one target of the family is gated on it,
/// and the central props file sets it, so that no project file carries it.
/// </param>
internal sealed record NoticeFamily(string Heading, string Property);

/// <summary>
/// The third-party notice rules: the notices file, the targets that pack its sections, and the source code stay consistent, so
/// that a notice cannot silently go missing or linger.
/// </summary>
/// <remarks>
/// <para>
/// The repository ships third-party notices per package. The notices file has one level-2 section per package; the targets file
/// has one target per packaged section, and each target runs the packaging script with the exact heading of its section. A
/// section whose heading contains <c>(repository only</c> describes files that stay in the repository and has no target. The
/// script fails the pack build when a heading is missing or duplicated, but only when that package is packed, and nothing
/// notices a section that no target extracts or a notice that no longer has a reason to exist. These rules close those gaps in
/// every test run.
/// </para>
/// <para>
/// The functions take text and lists and touch no file, so the negative controls can feed them synthetic input. The headings are
/// read the way the packaging script reads them: HTML comments are removed first, then the lines that start with <c>## </c>
/// count (a <c>### </c> line is a subsection). The targets are read with an XML parser, so the <c>&amp;quot;</c> entities of the
/// <c>Command</c> attribute are decoded before the heading is matched. The comparison between a target and a heading is ordinal,
/// because the script matches the heading exactly.
/// </para>
/// <para>
/// The source rule ties the notices to the repository's own text: when a source, test, documentation, sample, script or build file
/// says that it is ported, derived, based on, adapted from, informed by or inspired by a product that has a notice requirement, the
/// notices file must have a section for that product, so that removing the section while a file still claims the provenance is
/// reported, and so is the provenance a notice no longer covers. The notices file itself, which has to name the products and where
/// they come from, is not judged, and neither is the test file of this rule, which holds the sample lines of its controls. A word
/// that only contains a phrase (<c>imported</c>, <c>exported</c>, <c>supported</c>) is not a phrase, and the name of the TextFSM
/// template format (the <c>.textfsm</c> file extension, TextFSM <c>format</c> or <c>syntax</c>) is not a claim of provenance.
/// </para>
/// <para>
/// The family rules cover a section that more than one package ships. The target of such a section is gated on a family property
/// that the central props file sets, never on a project name, so that a package of the family needs no new target; a second
/// family needs one more row of <see cref="Families"/> and its own target. The folders that hold the vendored templates of the
/// family are listed once, in <see cref="VendoredTemplateFolders"/>: the committed-reference rule derives one exemption per folder
/// from the list, each folder holds the version file that the central props file keys the family property on, and each conformance
/// test project must list every folder in its item list and bake the list in one fixed form. The product-name scan, not these rules,
/// requires the pinned content-hash entry of each vendored folder. The props file sets the family property from that version file
/// and from nothing else, and every test project that bakes the list is named in <see cref="ConformanceProjects"/>.
/// </para>
/// <para>
/// The packed-file rule covers a package that more than one target matches, for example a package that embeds vendored templates and
/// also owns a rule whose notice is a section of its own. Every target runs the same script with its own heading, so the targets must
/// not write the same intermediate file or pack it to the same place in the package: the later one would overwrite the earlier one,
/// or the package would take one file for the path, and one section would ship without a sign. The rule evaluates the condition of
/// each target for each packable project of the repository (<see cref="ReadProjects"/>), as far as a condition compares the project
/// name or a property with a text. A condition of another shape (an <c>Or</c>, a function such as <c>Exists</c>) never excludes a
/// project, so the rule errs toward reporting a sharing that cannot happen. A condition that compares a property the rule does not
/// know (for example <c>'$(Configuration)' == 'Release'</c>) is read, is evaluated against an empty value and excludes every project,
/// which would hide a sharing that can happen: the test <c>PackedFileData_OfTheRealRepository_IsNotEmpty</c> fails when that happens
/// to a target of the real file.
/// </para>
/// </remarks>
internal static partial class ThirdPartyNoticeRules
{
	/// <summary>
	/// The repository-relative path of the notices file.
	/// </summary>
	public const string NOTICES_FILE = "THIRD-PARTY-NOTICES.md";

	/// <summary>
	/// The repository-relative path of the MSBuild file with the notice targets.
	/// </summary>
	public const string TARGETS_FILE = "build/PackageThirdPartyNotices.targets";

	/// <summary>
	/// The text in a heading that marks a section as describing files that stay in the repository: such a section has no target.
	/// </summary>
	public const string REPOSITORY_ONLY_MARKER = "(repository only";

	/// <summary>
	/// The repository-relative path of the file with the tests of the rules, which holds sample lines that claim a provenance.
	/// </summary>
	public const string RULE_TESTS_FILE = "test/architecture/ThirdPartyNoticeRuleTests.cs";

	/// <summary>
	/// The repository-relative path of the central props file that sets the property of every notice family.
	/// </summary>
	public const string PROPS_FILE = "build/AfterMicrosoftNetSdkProps.props";

	/// <summary>
	/// The MSBuild property that holds the name of the project: the target of a family is never gated on it.
	/// </summary>
	public const string PROJECT_NAME_PROPERTY = "MSBuildProjectName";

	/// <summary>
	/// The family property of the vendored templates: the central props file sets it, and the target of the family is gated on it.
	/// </summary>
	public const string VENDORED_TEMPLATES_PROPERTY = "EmbedsVendoredTemplates";

	/// <summary>
	/// The family property of the packages that hold the modified copy of testcontainers-dotnet: the central props file sets it, and the
	/// target of the family is gated on it.
	/// </summary>
	public const string TESTCONTAINERS_SOURCE_PROPERTY = "EmbedsTestcontainersSource";

	/// <summary>
	/// The repository-relative folder, with its trailing slash, below which every project is a member of the testcontainers-dotnet family.
	/// </summary>
	private const string BERTH_FOLDER = "src/berth/";

	/// <summary>
	/// The name of the file that marks a folder as vendored templates. The central props file sets the family property for a project
	/// whose <c>templates</c> folder holds it.
	/// </summary>
	public const string VENDORED_VERSION_FILE = "NTC_TEMPLATES_VERSION";

	/// <summary>
	/// The one form in which a conformance test project bakes its vendored template folders: the full path of every item of the
	/// folder list, joined with semicolons.
	/// </summary>
	public const string CONFORMANCE_BAKED_VALUE = "@(VendoredTemplateFolder->'%(FullPath)', ';')";

	/// <summary>
	/// The item that lists the vendored template folders in a conformance test project.
	/// </summary>
	public const string CONFORMANCE_FOLDER_ITEM = "VendoredTemplateFolder";

	/// <summary>
	/// The assembly metadata key under which a conformance test project bakes the folders that its item list names.
	/// </summary>
	public const string CONFORMANCE_BUNDLE_KEY = "TextExtractBundleDirectory";

	/// <summary>
	/// The longest part of a source line that a source violation quotes.
	/// </summary>
	private const int MAX_QUOTED_LENGTH = 120;

	/// <summary>
	/// How many times the properties of a target are substituted into its output path, so that a property that names itself ends.
	/// </summary>
	private const int MAX_PROPERTY_DEPTH = 8;

	/// <summary>
	/// The one product that is also the name of a file format: its mentions as a format name are not a claim of provenance.
	/// </summary>
	private const string FORMAT_PRODUCT = "textfsm";

	/// <summary>
	/// The phrases with which a file says where it comes from. A phrase counts in any case, as whole words only (<c>ported</c> is not
	/// found in <c>imported</c>, <c>exported</c> or <c>supported</c>), and it counts when an uncovered product follows it later on the
	/// same line. The bare <c>ported</c> and <c>derived</c> stand for every longer form that starts with them.
	/// </summary>
	public static readonly ImmutableArray<string> ProvenancePhrases =
		["ported from", "translated from", "derived from", "reimplemented from", "informed by", "based on", "adapted from", "inspired by", "ported", "derived"];

	/// <summary>
	/// The products whose provenance needs a section in the notices file. A product is covered when a heading contains its name
	/// in any case.
	/// </summary>
	public static readonly ImmutableArray<string> ProvenanceProducts = ["textfsm", "oxidized", "netconan", "napalm"];

	/// <summary>
	/// The repository-relative folders whose text files the source rule scans.
	/// </summary>
	public static readonly ImmutableArray<string> ScannedFolders = ["src", "test", "docs", "samples", "scripts", "build"];

	/// <summary>
	/// The file extensions, with the leading dot, of the text files the source rule scans; the comparison ignores case.
	/// </summary>
	public static readonly ImmutableArray<string> ScannedExtensions = [".cs", ".md", ".ps1", ".psm1", ".csproj", ".props", ".targets", ".yml", ".yaml", ".json", ".sql", ".pgsql", ".xml"];

	/// <summary>
	/// The files that the source rule never judges, by exact repository-relative path: the notices file itself, which has to name the
	/// products and where they come from, and the test file of this rule, whose controls feed it sample lines that claim a provenance.
	/// </summary>
	public static readonly ImmutableArray<string> ExemptFiles = [NOTICES_FILE, RULE_TESTS_FILE];

	/// <summary>
	/// The notice families: the sections that more than one package ships, each with the property that gates its one target.
	/// </summary>
	public static readonly ImmutableArray<NoticeFamily> Families = [new("ntc-templates", VENDORED_TEMPLATES_PROPERTY), new("testcontainers-dotnet", TESTCONTAINERS_SOURCE_PROPERTY)];

	/// <summary>
	/// The notices that one package ships, each with the package that owns it. The target of such a notice is gated on the name of that
	/// project, so a notice cannot stay with a package whose code no longer needs it, or move to one whose code does not.
	/// </summary>
	public static readonly ImmutableArray<NoticeOwner> SinglePackageNotices = [new("DurableTask", "DTFx.Core"), new("Oxidized", "NetTiller.Drivers.Huawei"), new("Fonts", "Ui.Shell"), new("Scripts", "Ui"), new("DatabaseTool", "Apps.Cli.Database"), new("distribution-reference", "Berth"), new("OpenConfig gNMI and gNOI protocol definitions", "NetTiller.Protocol.Gnmi")];

	/// <summary>
	/// The repository-relative folders that hold vendored templates, one per package that embeds them. The committed-reference rule
	/// exempts each folder and the conformance test projects list it. A folder joins the list in the change that first tracks files
	/// in it, because an exemption of a folder without tracked files is stale.
	/// </summary>
	public static readonly ImmutableArray<string> VendoredTemplateFolders = ["src/nettiller/Drivers/MikroTik/templates", "src/nettiller/Drivers/PaloAlto/templates", "src/nettiller/Drivers/Juniper/templates", "src/nettiller/Drivers/Fortinet/templates", "src/nettiller/Drivers/Huawei/templates", "src/nettiller/Drivers/Linux/templates", "src/nettiller/Drivers/Vyos/templates", "src/nettiller/Drivers/Arista/templates", "src/nettiller/Drivers/Cisco/templates"];

	/// <summary>
	/// The repository-relative paths of the test projects that bake the vendored template folders into their assembly for the
	/// conformance gate.
	/// </summary>
	public static readonly ImmutableArray<string> ConformanceProjects =
		["test/foundation/TextExtract/TextExtract.Tests.csproj", "test/apps/Cli/TextExtract/Apps.Cli.TextExtract.Tests.csproj"];

	/// <summary>
	/// Judges how the central props file derives the family property of the vendored templates.
	/// </summary>
	/// <param name="propsXml">The text of the central props file.</param>
	/// <returns>
	/// One message per problem; empty when the property is set exactly once, to exactly <c>true</c>, in a property group whose condition
	/// is a conjunction (clauses joined with <c>And</c>, and no <c>Or</c> anywhere, because MSBuild binds <c>And</c> tighter than <c>Or</c>) with one clause that is exactly
	/// <c>Exists('$(MSBuildProjectDirectory)/templates/NTC_TEMPLATES_VERSION')</c>, compared as a whole after the white space is
	/// collapsed: a project folder holding the version file below its <c>templates</c> folder is a member, and nothing else is. A condition
	/// that only contains the text of that clause (negated, or one branch of an <c>Or</c>) is reported.
	/// </returns>
	/// <exception cref="System.Xml.XmlException">The props text is not well-formed XML.</exception>
	public static List<string> FindMarkerDerivationViolations(string propsXml)
	{
		ArgumentNullException.ThrowIfNull(propsXml);

		string exists = $"Exists('$(MSBuildProjectDirectory)/templates/{VENDORED_VERSION_FILE}')";
		List<XElement> settings =
		[
			.. XDocument.Parse(propsXml)
				.Descendants()
				.Where(static element => string.Equals(element.Name.LocalName, VENDORED_TEMPLATES_PROPERTY, StringComparison.Ordinal) && string.Equals(element.Parent?.Name.LocalName, "PropertyGroup", StringComparison.Ordinal))
		];
		List<string> violations = [];

		if (settings.Count != 1)
		{
			violations.Add($"Property '{VENDORED_TEMPLATES_PROPERTY}' must be set exactly once in {PROPS_FILE}, found {settings.Count}");
		}

		foreach (XElement setting in settings)
		{
			if (!string.Equals(setting.Value, "true", StringComparison.Ordinal))
			{
				violations.Add($"Property '{VENDORED_TEMPLATES_PROPERTY}' is set to '{setting.Value}' in {PROPS_FILE}; it must be exactly 'true'");
			}

			string condition = WhiteSpaceRun().Replace((string?)setting.Parent?.Attribute("Condition") ?? string.Empty, " ").Trim();
			if (OrKeyword().IsMatch(condition))
			{
				violations.Add($"The property group that sets '{VENDORED_TEMPLATES_PROPERTY}' in {PROPS_FILE} has no condition {exists} that decides membership alone: the condition uses Or, and MSBuild binds And tighter than Or");
			}
			else if (!AndKeyword().Split(condition).Contains(exists, StringComparer.Ordinal))
			{
				violations.Add($"The property group that sets '{VENDORED_TEMPLATES_PROPERTY}' in {PROPS_FILE} has no condition {exists}");
			}
		}

		return violations;
	}

	/// <summary>
	/// Reports whether a heading marks a section that stays in the repository.
	/// </summary>
	/// <param name="heading">The heading text.</param>
	/// <returns><see langword="true"/> when the heading contains <see cref="REPOSITORY_ONLY_MARKER"/>.</returns>
	public static bool IsRepositoryOnly(string heading)
	{
		ArgumentNullException.ThrowIfNull(heading);

		return heading.Contains(REPOSITORY_ONLY_MARKER, StringComparison.Ordinal);
	}

	/// <summary>
	/// Reads the headings that the <c>Exec</c> tasks of one target extract.
	/// </summary>
	/// <param name="target">The <c>Target</c> element.</param>
	/// <returns>The decoded heading of every <c>-SectionHeading</c> argument, in document order.</returns>
	private static ImmutableArray<string> ReadHeadings(XElement target) =>
	[
		.. target
			.Descendants()
			.Where(static element => string.Equals(element.Name.LocalName, "Exec", StringComparison.Ordinal))
			.Select(static exec => (string?)exec.Attribute("Command") ?? string.Empty)
			.SelectMany(static command => SectionHeadingArgument().Matches(command).Select(static match => match.Groups["heading"].Value))
	];

	/// <summary>
	/// Reads the file that a target has the packaging script write.
	/// </summary>
	/// <param name="target">The <c>Target</c> element.</param>
	/// <returns>The <c>-OutputPath</c> argument with the properties of the target substituted; empty when no <c>Exec</c> has one.</returns>
	private static string ReadOutputPath(XElement target)
	{
		Match argument = OutputPathArgument().Match(
			target
				.Descendants()
				.Where(static element => string.Equals(element.Name.LocalName, "Exec", StringComparison.Ordinal))
				.Select(static exec => (string?)exec.Attribute("Command") ?? string.Empty)
				.FirstOrDefault(static command => OutputPathArgument().IsMatch(command)) ?? string.Empty);

		if (!argument.Success)
		{
			return string.Empty;
		}

		Dictionary<string, string> properties = new(StringComparer.OrdinalIgnoreCase);

		foreach (XElement property in target.Descendants().Where(static element => string.Equals(element.Parent?.Name.LocalName, "PropertyGroup", StringComparison.Ordinal)))
		{
			properties[property.Name.LocalName] = property.Value.Trim();
		}

		string path = argument.Groups["path"].Value;

		for (int pass = 0; pass < MAX_PROPERTY_DEPTH; pass++)
		{
			string next = PropertyReference().Replace(path, reference => properties.TryGetValue(reference.Groups["name"].Value, out string? value) ? value : reference.Value);

			if (string.Equals(next, path, StringComparison.Ordinal))
			{
				break;
			}

			path = next;
		}

		return path;
	}

	/// <summary>
	/// Reads where a target packs its notice.
	/// </summary>
	/// <param name="target">The <c>Target</c> element.</param>
	/// <returns>The <c>PackagePath</c> of the first <c>None</c> item with <c>Pack="true"</c>; empty when there is none.</returns>
	private static string ReadPackagePath(XElement target) =>
		target
			.Descendants()
			.Where(static element => string.Equals(element.Name.LocalName, "None", StringComparison.Ordinal) && string.Equals((string?)element.Attribute("Pack"), "true", StringComparison.OrdinalIgnoreCase))
			.Select(static item => (string?)item.Attribute("PackagePath"))
			.FirstOrDefault(static packagePath => !string.IsNullOrEmpty(packagePath)) ?? string.Empty;

	/// <summary>
	/// Reads what a property of a project is, as far as the conditions of the notice targets ask for it.
	/// </summary>
	/// <param name="project">The project.</param>
	/// <param name="name">The name of the property, compared without regard to case.</param>
	/// <returns>
	/// The name of the project for <see cref="PROJECT_NAME_PROPERTY"/>; <c>true</c> for <c>IsPackable</c> (the rule judges packable projects)
	/// and for a property in <see cref="NoticeProject.TrueProperties"/>; empty for any other property, which is not set.
	/// </returns>
	private static string PropertyValue(NoticeProject project, string name)
	{
		if (string.Equals(name, PROJECT_NAME_PROPERTY, StringComparison.OrdinalIgnoreCase))
		{
			return project.Name;
		}

		return string.Equals(name, "IsPackable", StringComparison.OrdinalIgnoreCase) || project.TrueProperties.Contains(name, StringComparer.OrdinalIgnoreCase) ? "true" : string.Empty;
	}

	/// <summary>
	/// Finds the targets of one project that use the same path, and says so once per path.
	/// </summary>
	/// <param name="project">The project that the targets match.</param>
	/// <param name="matched">The targets that match the project, more than one.</param>
	/// <param name="pathOf">Selects the path to compare.</param>
	/// <param name="verb">What the targets do with the path, for the message: <c>write</c> or <c>pack to</c>.</param>
	/// <param name="consequence">The sentence that says why the sharing is a problem and what to do.</param>
	/// <returns>One message per path that more than one target uses, in the order of first use; the empty path is not judged.</returns>
	private static IEnumerable<string> FindSharedPaths(NoticeProject project, IReadOnlyList<NoticeTarget> matched, Func<NoticeTarget, string> pathOf, string verb, string consequence) =>
		matched
			.Where(target => pathOf(target).Length > 0)
			.GroupBy(pathOf, StringComparer.OrdinalIgnoreCase)
			.Where(static group => group.Count() > 1)
			.Select(group => $"Project '{project.Name}' is matched by the targets {string.Join(", ", group.Select(static target => target.Name))}, which all {verb} '{group.Key}': {consequence}");

	/// <summary>
	/// Matches, at the start of the text after TextFSM, the words that make it the name of the template format.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"^(?:[\s-]+template)?[\s-]+(?:format|syntax)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
	private static partial Regex FormatNameSuffix();

	/// <summary>
	/// Matches an HTML comment, which may span lines.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.CultureInvariant, 2000)]
	private static partial Regex HtmlComment();

	/// <summary>
	/// Matches a <c>-SectionHeading "..."</c> argument of a command line and captures the heading between the quotes.
	/// </summary>
	/// <returns>The compiled pattern, with the group <c>heading</c>.</returns>
	[GeneratedRegex(@"-SectionHeading\s+""(?<heading>[^""]*)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
	private static partial Regex SectionHeadingArgument();

	/// <summary>
	/// Matches a clause that pins the project name, <c>'$(MSBuildProjectName)' == 'Name'</c>, and captures the name.
	/// </summary>
	/// <returns>The compiled pattern, with the group <c>name</c>.</returns>
	[GeneratedRegex(@"'\$\(MSBuildProjectName\)'\s*==\s*'(?<name>[^']+)'", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ProjectNameClause();

	/// <summary>
	/// Matches a <c>-OutputPath "..."</c> argument of a command line and captures the path between the quotes.
	/// </summary>
	/// <returns>The compiled pattern, with the group <c>path</c>.</returns>
	[GeneratedRegex(@"-OutputPath\s+""(?<path>[^""]*)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
	private static partial Regex OutputPathArgument();

	/// <summary>
	/// Matches a reference to a property, <c>$(Name)</c>, and captures the name.
	/// </summary>
	/// <returns>The compiled pattern, with the group <c>name</c>.</returns>
	[GeneratedRegex(@"\$\((?<name>[A-Za-z_][A-Za-z0-9_]*)\)", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex PropertyReference();

	/// <summary>
	/// Matches one clause of a condition that compares a property with a text, <c>'$(Name)' == 'value'</c> or <c>!=</c>, and captures the
	/// name, the operator and the value. A clause of another shape does not match.
	/// </summary>
	/// <returns>The compiled pattern, with the groups <c>name</c>, <c>operator</c> and <c>value</c>.</returns>
	[GeneratedRegex(@"^'\$\((?<name>[A-Za-z_][A-Za-z0-9_]*)\)'\s*(?<operator>==|!=)\s*'(?<value>[^']*)'$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ConditionClause();

	/// <summary>
	/// Matches a run of white space, which a condition of a property group may hold between its clauses.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@"\s+", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex WhiteSpaceRun();

	/// <summary>
	/// Matches the <c>And</c> that joins two clauses of a condition, in any case, with a single blank on each side.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@" And ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
	private static partial Regex AndKeyword();

	/// <summary>
	/// Matches an <c>Or</c> in a condition, in any case, with a single blank on each side: a condition that has one is not read as a conjunction, because MSBuild binds <c>And</c> tighter than <c>Or</c>.
	/// </summary>
	/// <returns>The compiled pattern.</returns>
	[GeneratedRegex(@" Or ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
	private static partial Regex OrKeyword();
}

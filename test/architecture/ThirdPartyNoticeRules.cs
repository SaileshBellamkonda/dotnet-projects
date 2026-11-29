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
	public static readonly ImmutableArray<NoticeFamily> Families = [new("ntc-templates", VENDORED_TEMPLATES_PROPERTY)];

	/// <summary>
	/// The notices that one package ships, each with the package that owns it. The target of such a notice is gated on the name of that
	/// project, so a notice cannot stay with a package whose code no longer needs it, or move to one whose code does not.
	/// </summary>
	public static readonly ImmutableArray<NoticeOwner> SinglePackageNotices = [new("DurableTask", "DTFx.Core"), new("Oxidized", "NetTiller.Drivers.Huawei"), new("Fonts", "Ui.Shell"), new("Scripts", "Ui")];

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
	/// Reads the section headings of the notices file the way the packaging script reads them.
	/// </summary>
	/// <param name="noticesText">The text of the notices file.</param>
	/// <returns>
	/// The trimmed heading text of every <c>## </c> line outside HTML comments, in document order and with duplicates kept, so that
	/// a duplicated heading can be reported. A <c>### </c> line is not a heading.
	/// </returns>
	public static List<string> ParseHeadings(string noticesText)
	{
		ArgumentNullException.ThrowIfNull(noticesText);

		string withoutComments = HtmlComment().Replace(noticesText, string.Empty);

		return
		[
			.. withoutComments
				.Split('\n')
				.Select(static line => line.TrimEnd('\r'))
				.Where(static line => line.Length > 3 && line.StartsWith("## ", StringComparison.Ordinal))
				.Select(static line => line[3..].Trim())
		];
	}

	/// <summary>
	/// Reads the targets of the notice targets file and the headings that each extracts.
	/// </summary>
	/// <param name="targetsXml">The text of the MSBuild file.</param>
	/// <returns>One entry per <c>Target</c> element, in document order.</returns>
	/// <exception cref="System.Xml.XmlException">The text is not well-formed XML.</exception>
	public static List<NoticeTarget> ParseTargets(string targetsXml)
	{
		ArgumentNullException.ThrowIfNull(targetsXml);

		XDocument document = XDocument.Parse(targetsXml);

		return
		[
			.. document
				.Descendants()
				.Where(static element => string.Equals(element.Name.LocalName, "Target", StringComparison.Ordinal))
				.Select(static target => new NoticeTarget((string?)target.Attribute("Name") ?? string.Empty, ReadHeadings(target), (string?)target.Attribute("Condition") ?? string.Empty, ReadOutputPath(target), ReadPackagePath(target)))
		];
	}

	/// <summary>
	/// Judges the notices file and the targets file against each other.
	/// </summary>
	/// <param name="headings">The headings of the notices file, as <see cref="ParseHeadings"/> returns them, duplicates included.</param>
	/// <param name="targets">The targets of the targets file, as <see cref="ParseTargets"/> returns them.</param>
	/// <returns>
	/// One message per problem; empty when the files agree. The problems are: a heading that occurs more than once; a target that
	/// does not extract exactly one heading; a section that more than one target extracts; a packaged section without a target;
	/// a target whose heading is not in the notices file; and a target for a repository-only section. A repository-only section
	/// without a target is correct.
	/// </returns>
	public static List<string> FindConsistencyViolations(IReadOnlyList<string> headings, IReadOnlyList<NoticeTarget> targets)
	{
		ArgumentNullException.ThrowIfNull(headings);
		ArgumentNullException.ThrowIfNull(targets);

		List<string> violations = [];
		HashSet<string> known = new(headings, StringComparer.Ordinal);
		Dictionary<string, List<string>> targetsByHeading = new(StringComparer.Ordinal);

		// The script compares headings without regard to case, so two headings that differ only in case are duplicates too.
		violations.AddRange(
			headings
				.GroupBy(static heading => heading, StringComparer.OrdinalIgnoreCase)
				.Where(static group => group.Count() > 1)
				.Select(static group => $"Section '{group.Key}' appears {group.Count()} times in {NOTICES_FILE}; the packaging script needs unique headings"));

		foreach (NoticeTarget target in targets)
		{
			if (target.Headings.Length == 0)
			{
				violations.Add($"Target '{target.Name}' extracts no section heading: its Exec command has no -SectionHeading \"...\" argument");
			}
			else if (target.Headings.Length > 1)
			{
				violations.Add($"Target '{target.Name}' extracts {target.Headings.Length} section headings ({string.Join("; ", target.Headings.Select(static heading => $"'{heading}'"))}); it must extract exactly one");
			}

			foreach (string heading in target.Headings.Distinct(StringComparer.Ordinal))
			{
				if (!targetsByHeading.TryGetValue(heading, out List<string>? names))
				{
					names = [];
					targetsByHeading[heading] = names;
				}

				names.Add(target.Name);

				if (!known.Contains(heading))
				{
					violations.Add($"Target '{target.Name}' extracts '{heading}', which is not a heading of {NOTICES_FILE}");
				}
				else if (IsRepositoryOnly(heading))
				{
					violations.Add($"Target '{target.Name}' extracts '{heading}', a repository-only section that is never packaged");
				}
			}
		}

		violations.AddRange(
			targetsByHeading
				.Where(static pair => pair.Value.Count > 1)
				.Select(static pair => $"Section '{pair.Key}' is extracted by {pair.Value.Count} targets ({string.Join(", ", pair.Value)}); it needs exactly one"));

		violations.AddRange(
			headings
				.Distinct(StringComparer.Ordinal)
				.Where(heading => !IsRepositoryOnly(heading) && !targetsByHeading.ContainsKey(heading))
				.Select(static heading => $"Packaged section '{heading}' has no target in {TARGETS_FILE}"));

		return violations;
	}

	/// <summary>
	/// Judges the targets of the notice families against the central props file.
	/// </summary>
	/// <param name="targets">The targets of the targets file, as <see cref="ParseTargets"/> returns them.</param>
	/// <param name="families">The notice families.</param>
	/// <param name="propsXml">The text of the central props file.</param>
	/// <returns>
	/// One message per problem; empty when the files agree. The problems are: a family without a target; a target of a family that is
	/// gated on the project name; a target of a family whose condition lacks the family property; and a family property that the
	/// props file does not set. A target that extracts a section of no family is not judged here, so a target for a single package
	/// stays free to name its project.
	/// </returns>
	/// <exception cref="System.Xml.XmlException">The props text is not well-formed XML.</exception>
	public static List<string> FindFamilyViolations(IReadOnlyList<NoticeTarget> targets, IReadOnlyList<NoticeFamily> families, string propsXml)
	{
		ArgumentNullException.ThrowIfNull(targets);
		ArgumentNullException.ThrowIfNull(families);
		ArgumentNullException.ThrowIfNull(propsXml);

		HashSet<string> setProperties = new(
			XDocument.Parse(propsXml)
				.Descendants()
				.Where(static element => string.Equals(element.Parent?.Name.LocalName, "PropertyGroup", StringComparison.Ordinal))
				.Select(static element => element.Name.LocalName),
			StringComparer.Ordinal);
		List<string> violations = [];

		foreach (NoticeFamily family in families)
		{
			List<NoticeTarget> members = [.. targets.Where(target => target.Headings.Contains(family.Heading, StringComparer.Ordinal))];
			string gate = $"'$({family.Property})' == 'true'";

			if (members.Count == 0)
			{
				violations.Add($"Notice family '{family.Heading}' has no target in {TARGETS_FILE}; remove the family or add its target");
			}

			foreach (NoticeTarget target in members)
			{
				if (target.Condition.Contains(PROJECT_NAME_PROPERTY, StringComparison.Ordinal))
				{
					violations.Add($"Target '{target.Name}' of the family '{family.Heading}' is gated on the project name ({PROJECT_NAME_PROPERTY}); gate it on {gate} so that a further package of the family needs no new target");
				}
				else if (!target.Condition.Contains(gate, StringComparison.Ordinal))
				{
					violations.Add($"Target '{target.Name}' of the family '{family.Heading}' is not gated on {gate}");
				}
			}

			if (!setProperties.Contains(family.Property))
			{
				violations.Add($"Property '{family.Property}' of the family '{family.Heading}' is not set in {PROPS_FILE}, so the target of the family never runs");
			}
		}

		return violations;
	}

	/// <summary>
	/// Judges the targets that match one project: each must write and pack a file of its own.
	/// </summary>
	/// <param name="targets">The targets of the targets file, as <see cref="ParseTargets"/> returns them.</param>
	/// <param name="projects">The packable projects to judge, as <see cref="ReadProjects"/> returns them.</param>
	/// <returns>
	/// One message per problem; empty when every project that more than one target matches packs every notice. The problems are: a target
	/// that passes no <c>-OutputPath</c> to the script or packs no file, because the rule cannot judge what it cannot read; and, for a
	/// project that more than one target matches, targets that write the same file (the later one overwrites the earlier one) or pack to
	/// the same place in the package (the package takes one file for a path). Either way one section ships silently. Paths are compared
	/// without regard to case.
	/// </returns>
	public static List<string> FindPackedFileViolations(IReadOnlyList<NoticeTarget> targets, IEnumerable<NoticeProject> projects)
	{
		ArgumentNullException.ThrowIfNull(targets);
		ArgumentNullException.ThrowIfNull(projects);

		List<string> violations = [];

		foreach (NoticeTarget target in targets)
		{
			if (target.OutputPath.Length == 0)
			{
				violations.Add($"Target '{target.Name}' passes no -OutputPath to the packaging script, so the rules cannot tell which file it writes");
			}

			if (target.PackagePath.Length == 0)
			{
				violations.Add($"Target '{target.Name}' packs no file (no None item with Pack=\"true\" and a PackagePath), so its section never ships");
			}
		}

		foreach (NoticeProject project in projects)
		{
			List<NoticeTarget> matched = [.. targets.Where(target => TargetMatches(target, project))];

			if (matched.Count < 2)
			{
				continue;
			}

			violations.AddRange(FindSharedPaths(project, matched, static target => target.OutputPath, "write", "the later one overwrites the earlier one, so one notice section ships silently; give each target its own output file"));
			violations.AddRange(FindSharedPaths(project, matched, static target => target.PackagePath, "pack to", "only one file reaches the package, so one notice section ships silently; give each target its own PackagePath"));
		}

		return violations;
	}

	/// <summary>
	/// Judges the targets of the notices that one package owns: each is gated on the name of its owner and on no other project.
	/// </summary>
	/// <param name="targets">The targets of the targets file, as <see cref="ParseTargets"/> returns them.</param>
	/// <param name="owners">The notices and their owning packages, as <see cref="SinglePackageNotices"/> lists them.</param>
	/// <returns>
	/// One message per problem; empty when every owned notice has targets that name exactly its owner. The problems are: an owned notice
	/// without a target, and a target of an owned notice whose condition is not a conjunction that pins the project name to the owner
	/// (it names another project, names none, names several, or joins clauses with <c>Or</c>, which proves nothing).
	/// </returns>
	public static List<string> FindOwnerViolations(IReadOnlyList<NoticeTarget> targets, IReadOnlyList<NoticeOwner> owners)
	{
		ArgumentNullException.ThrowIfNull(targets);
		ArgumentNullException.ThrowIfNull(owners);

		List<string> violations = [];

		foreach (NoticeOwner owner in owners)
		{
			List<NoticeTarget> members = [.. targets.Where(target => target.Headings.Contains(owner.Heading, StringComparer.Ordinal))];

			if (members.Count == 0)
			{
				violations.Add($"Notice '{owner.Heading}' has no target in {TARGETS_FILE}, but the package '{owner.ProjectName}' owns it");
			}

			foreach (NoticeTarget target in members)
			{
				string condition = WhiteSpaceRun().Replace(target.Condition, " ").Trim();
				List<string> names = [.. ProjectNameClause().Matches(condition).Select(static match => match.Groups["name"].Value)];

				if (OrKeyword().IsMatch(condition) || names.Count != 1 || !string.Equals(names[0], owner.ProjectName, StringComparison.OrdinalIgnoreCase))
				{
					string gated = names.Count == 0 ? "on no project name" : $"on {string.Join(", ", names.Select(static name => $"'{name}'"))}";
					violations.Add($"Target '{target.Name}' packs the notice '{owner.Heading}' and is gated {gated}, but the package that owns the notice is '{owner.ProjectName}': gate the target on that project name alone, with And clauses only");
				}
			}
		}

		return violations;
	}

	/// <summary>
	/// Reports whether a target runs for a project.
	/// </summary>
	/// <param name="target">The target, as <see cref="ParseTargets"/> returns it.</param>
	/// <param name="project">The project.</param>
	/// <returns><see langword="true"/> unless the condition of the target provably excludes the project.</returns>
	public static bool TargetMatches(NoticeTarget target, NoticeProject project)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(project);

		string condition = WhiteSpaceRun().Replace(target.Condition, " ").Trim();

		// No condition runs for every project, and an Or leaves nothing provable (MSBuild binds And tighter than Or), so neither excludes.
		if (condition.Length == 0 || OrKeyword().IsMatch(condition))
		{
			return true;
		}

		foreach (string clause in AndKeyword().Split(condition))
		{
			Match match = ConditionClause().Match(clause.Trim());

			// A clause of another shape (a function such as Exists, a method call) says nothing the rule can use, so it does not exclude.
			if (!match.Success)
			{
				continue;
			}

			bool equal = string.Equals(PropertyValue(project, match.Groups["name"].Value), match.Groups["value"].Value, StringComparison.OrdinalIgnoreCase);

			if (equal != string.Equals(match.Groups["operator"].Value, "==", StringComparison.Ordinal))
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>
	/// Reads the packable projects of the repository as far as the notice targets need them.
	/// </summary>
	/// <param name="projectFiles">The repository-relative path and the text of every project file.</param>
	/// <param name="trackedFiles">The tracked files below <c>src/</c>, as repository-relative paths.</param>
	/// <returns>One entry per project that is not opted out of packing, in the order given.</returns>
	/// <exception cref="System.Xml.XmlException">A project text is not well-formed XML.</exception>
	public static List<NoticeProject> ReadProjects(IEnumerable<(string Path, string Text)> projectFiles, IReadOnlyCollection<string> trackedFiles)
	{
		ArgumentNullException.ThrowIfNull(projectFiles);
		ArgumentNullException.ThrowIfNull(trackedFiles);

		HashSet<string> tracked = new(trackedFiles, StringComparer.Ordinal);
		List<NoticeProject> projects = [];

		foreach ((string path, string text) in projectFiles)
		{
			List<XElement> plain =
			[
				.. XDocument.Parse(text)
					.Descendants()
					.Where(static element => string.Equals(element.Parent?.Name.LocalName, "PropertyGroup", StringComparison.Ordinal) && element.Parent?.Attribute("Condition") is null)
			];

			if (plain.Exists(static element => string.Equals(element.Name.LocalName, "IsPackable", StringComparison.Ordinal) && string.Equals(element.Value.Trim(), "false", StringComparison.OrdinalIgnoreCase)))
			{
				continue;
			}

			List<string> properties = [.. plain.Where(static element => string.Equals(element.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase)).Select(static element => element.Name.LocalName).Distinct(StringComparer.Ordinal)];
			int slash = path.LastIndexOf('/');
			string folder = slash < 0 ? string.Empty : path[..slash];
			string marker = folder.Length == 0 ? $"templates/{VENDORED_VERSION_FILE}" : $"{folder}/templates/{VENDORED_VERSION_FILE}";

			if (tracked.Contains(marker) && !properties.Contains(VENDORED_TEMPLATES_PROPERTY, StringComparer.Ordinal))
			{
				properties.Add(VENDORED_TEMPLATES_PROPERTY);
			}

			projects.Add(new NoticeProject(Path.GetFileNameWithoutExtension(path), [.. properties]));
		}

		return projects;
	}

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
	/// Finds the lines that claim the provenance of a product that no heading of the notices file covers.
	/// </summary>
	/// <param name="headings">The headings of the notices file.</param>
	/// <param name="sources">
	/// The files to judge: the repository-relative path and the text of each. A file that <see cref="IsScannedSource"/> refuses is
	/// skipped, so the caller may hand over every file it has.
	/// </param>
	/// <returns>
	/// One message per offending line, <c>path:line: text</c>, with a one-based line number and the text of the line trimmed and cut
	/// to 120 characters; empty when every product named after a provenance phrase has a section. A product is covered when a
	/// heading contains its name, in any case, and the lines that name a covered product are not reported.
	/// </returns>
	public static List<string> FindSourceViolations(IReadOnlyList<string> headings, IEnumerable<(string Path, string Text)> sources)
	{
		ArgumentNullException.ThrowIfNull(headings);
		ArgumentNullException.ThrowIfNull(sources);

		List<string> uncovered =
		[
			.. ProvenanceProducts.Where(product => !headings.Any(heading => heading.Contains(product, StringComparison.OrdinalIgnoreCase)))
		];
		List<string> violations = [];

		if (uncovered.Count == 0)
		{
			return violations;
		}

		foreach ((string path, string text) in sources)
		{
			if (!IsScannedSource(path))
			{
				continue;
			}

			string[] lines = text.Split('\n');

			for (int index = 0; index < lines.Length; index++)
			{
				string line = lines[index].TrimEnd('\r');

				if (uncovered.Any(product => ClaimsProvenance(line, product)))
				{
					string trimmed = line.Trim();
					violations.Add($"{path}:{index + 1}: {(trimmed.Length > MAX_QUOTED_LENGTH ? trimmed[..MAX_QUOTED_LENGTH] : trimmed)}");
				}
			}
		}

		return violations;
	}

	/// <summary>
	/// Reports whether the source rule judges a file.
	/// </summary>
	/// <param name="path">The repository-relative path, with forward slashes.</param>
	/// <returns>
	/// <see langword="true"/> when the file lies below one of <see cref="ScannedFolders"/>, has one of <see cref="ScannedExtensions"/>
	/// (in any case), and is not one of <see cref="ExemptFiles"/>.
	/// </returns>
	public static bool IsScannedSource(string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		return !ExemptFiles.Contains(path, StringComparer.Ordinal)
			&& ScannedFolders.Any(folder => path.StartsWith(folder + "/", StringComparison.Ordinal))
			&& ScannedExtensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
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

	/// <summary>
	/// Reports whether a line names a product after one of the provenance phrases.
	/// </summary>
	/// <param name="line">The text of one line.</param>
	/// <param name="product">The product name.</param>
	/// <returns>
	/// <see langword="true"/> when a phrase occurs in the line as whole words, in any case, and the product occurs after the end of it,
	/// in any case, other than as the name of the TextFSM format. The first whole-word occurrence of a phrase decides, because a later
	/// one leaves less text to search.
	/// </returns>
	private static bool ClaimsProvenance(string line, string product)
	{
		foreach (string phrase in ProvenancePhrases)
		{
			int start = IndexOfWords(line, phrase);

			if (start >= 0 && NamesProduct(line, start + phrase.Length, product))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Finds the first occurrence of a phrase that neither continues a longer word before it nor into one after it.
	/// </summary>
	/// <param name="line">The text of one line.</param>
	/// <param name="phrase">The phrase.</param>
	/// <returns>The index of the occurrence, or -1; <c>ported</c> is not found in <c>imported</c> or <c>supported</c>.</returns>
	private static int IndexOfWords(string line, string phrase)
	{
		int index = line.IndexOf(phrase, StringComparison.OrdinalIgnoreCase);

		while (index >= 0)
		{
			int end = index + phrase.Length;

			if ((index == 0 || !IsWordCharacter(line[index - 1])) && (end == line.Length || !IsWordCharacter(line[end])))
			{
				return index;
			}

			index = line.IndexOf(phrase, index + 1, StringComparison.OrdinalIgnoreCase);
		}

		return -1;
	}

	/// <summary>
	/// Reports whether a product is named from a position on, other than as the name of a file format.
	/// </summary>
	/// <param name="line">The text of one line.</param>
	/// <param name="from">The index at which the search starts.</param>
	/// <param name="product">The product name.</param>
	/// <returns>
	/// <see langword="true"/> when the product occurs at or after the position, in any case, and at least one occurrence is not a
	/// format name; a format name does not hide a later occurrence.
	/// </returns>
	private static bool NamesProduct(string line, int from, string product)
	{
		int index = line.IndexOf(product, from, StringComparison.OrdinalIgnoreCase);

		while (index >= 0)
		{
			if (!IsFormatName(line, index, product))
			{
				return true;
			}

			index = line.IndexOf(product, index + product.Length, StringComparison.OrdinalIgnoreCase);
		}

		return false;
	}

	/// <summary>
	/// Reports whether an occurrence of a product is only the name of the file format that it reads: the <c>.textfsm</c> file
	/// extension, or TextFSM followed by <c>format</c>, <c>template format</c>, <c>syntax</c> or <c>template syntax</c>.
	/// </summary>
	/// <param name="line">The text of one line.</param>
	/// <param name="index">The index of the occurrence.</param>
	/// <param name="product">The product name.</param>
	/// <returns>
	/// <see langword="true"/> for TextFSM in one of those two forms; always <see langword="false"/> for another product, and for
	/// TextFSM followed by anything else (<c>templates</c>, <c>engine</c>, <c>library</c>), so the exemption stays narrow.
	/// </returns>
	private static bool IsFormatName(string line, int index, string product)
	{
		if (!string.Equals(product, FORMAT_PRODUCT, StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}

		return (index > 0 && line[index - 1] == '.') || FormatNameSuffix().IsMatch(line.AsSpan(index + product.Length));
	}

	/// <summary>
	/// Reports whether a character can continue a word: a letter, a digit or an underscore.
	/// </summary>
	/// <param name="character">The character.</param>
	/// <returns><see langword="true"/> for a letter, a digit or an underscore.</returns>
	private static bool IsWordCharacter(char character) => char.IsLetterOrDigit(character) || character == '_';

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

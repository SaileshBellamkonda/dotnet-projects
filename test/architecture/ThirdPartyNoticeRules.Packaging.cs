// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

internal static partial class ThirdPartyNoticeRules
{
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

			if (path.StartsWith(BERTH_FOLDER, StringComparison.Ordinal) && !properties.Contains(TESTCONTAINERS_SOURCE_PROPERTY, StringComparer.Ordinal))
			{
				properties.Add(TESTCONTAINERS_SOURCE_PROPERTY);
			}

			projects.Add(new NoticeProject(Path.GetFileNameWithoutExtension(path), [.. properties]));
		}

		return projects;
	}
}

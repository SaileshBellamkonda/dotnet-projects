// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// The golden data files of the bundle: the dump of how the engine reads every template of the converted bundle, one section per template in ordinal order of the name, in one file for each vendor. This type builds the files
/// from the templates, reads and writes them, lists the sections of a file and compares two sets of files so that a difference is reported as a few readable lines, not as two multi-megabyte strings.
/// </summary>
/// <remarks>
/// <para>
/// A section is the line <c>template NAME</c>, then the dump of <see cref="TemplateDump"/> indented by two blanks, then one blank line. The lines before the first section are comments that start with <c>#</c>. A file is
/// ASCII, ends with a line feed and has no trailing blank on any line.
/// </para>
/// <para>
/// The vendor of a template is the part of its name before the first underscore (<c>cisco</c> in <c>cisco_ios_show_version</c>), and the file of a vendor is named <c>bundled-templates.VENDOR.golden.txt</c>. The bundle is split
/// in this way because the whole dump is larger than 2 MiB, the size above which the scan of committed files in the architecture tests does not read a file; the largest vendor must stay below that size with CRLF line ends.
/// </para>
/// </remarks>
internal static class BundleGolden
{
	/// <summary>The pattern of the names of the golden data files of the bundle.</summary>
	internal const string FILE_PATTERN = "bundled-templates.*.golden.txt";

	private const string FILE_PREFIX = "bundled-templates.";
	private const string FILE_SUFFIX = ".golden.txt";
	private const string SECTION_PREFIX = "template ";
	private const string INDENT = "  ";
	private const string PREAMBLE_NAME = "(the comment lines at the top)";
	private const int MAX_REPORTED_SECTIONS = 5;
	private const int MAX_REPORTED_LINES = 6;
	private const int MAX_REPORTED_CHARS = 240;

	/// <summary>Gets the name of the golden data file that holds the section of a template.</summary>
	/// <param name="templateName">The name of the template.</param>
	/// <returns>The file name, with the vendor of the template (the part of the name before the first underscore, or the whole name when it has no underscore) in it.</returns>
	/// <exception cref="ArgumentException">The vendor is empty or holds a character other than a lower-case ASCII letter, a digit or a hyphen, so it could not stand in a file name on every file system.</exception>
	internal static string FileNameOf(string templateName)
	{
		ArgumentNullException.ThrowIfNull(templateName);

		int underscore = templateName.IndexOf('_', StringComparison.Ordinal);
		string vendor = underscore < 0 ? templateName : templateName[..underscore];
		if (vendor.Length == 0 || !vendor.All(static character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-'))
		{
			throw new ArgumentException("The vendor '" + vendor + "' of the template '" + templateName + "' is empty or holds a character other than a lower-case ASCII letter, a digit or a hyphen.", nameof(templateName));
		}

		return FILE_PREFIX + vendor + FILE_SUFFIX;
	}

	/// <summary>Builds the text of one golden data file.</summary>
	/// <param name="templates">The templates, in the order they are to appear.</param>
	/// <returns>The text of the file, with LF line ends.</returns>
	/// <exception cref="ArgumentException">A template name is empty or holds a blank or a control character, so it could not stand in a section line.</exception>
	internal static string Build(IReadOnlyList<BundledTemplate> templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

		StringBuilder builder = new();
		builder.Append("# Golden dump of how the engine reads the templates of one vendor of the converted bundle, as format version 1 files.\n");
		builder.Append("# One section per template, in ordinal order of the name. The vendor is the part of the template name before the first underscore.\n");
		builder.Append("# A section is rendered by the dump helper of the conformance tests and lists the end-of-input policy, the counts, the fields with their options,\n");
		builder.Append("# the states with their rules in order (template line, pattern, captured fields, record and flow action) and the diagnostics with code, severity and position.\n");
		builder.Append("# The file is data: a change to the engine or to a template that changes a line below fails the golden test.\n");
		builder.Append("# Regenerate it deliberately by running that test with the environment variable ").Append(GoldenFile.UPDATE_VARIABLE).Append("=1, then review the diff.\n");
		builder.Append('\n');
		foreach (BundledTemplate template in templates)
		{
			if (template.Name.Length == 0 || template.Name.Any(static character => character <= ' ' || character > '~'))
			{
				throw new ArgumentException("The template name '" + template.Name + "' is empty or holds a blank or a character outside printable ASCII.", nameof(templates));
			}

			builder.Append(SECTION_PREFIX).Append(template.Name).Append('\n');
			foreach (string line in TemplateDump.Render(template.Text).Split('\n', StringSplitOptions.RemoveEmptyEntries))
			{
				builder.Append(INDENT).Append(line).Append('\n');
			}

			builder.Append('\n');
		}

		if (templates.Count > 0)
		{
			// The blank line separates two sections; the file ends with the last line of the last one.
			builder.Length--;
		}

		return builder.ToString();
	}

	/// <summary>Builds the text of every golden data file of the bundle: the templates are grouped by vendor, and each group is built as a file.</summary>
	/// <param name="templates">The templates; within a file their order is kept.</param>
	/// <returns>The text of each file by its name, in ordinal order of the names; no file when there is no template.</returns>
	/// <exception cref="ArgumentException">The vendor of a template cannot stand in a file name (see <see cref="FileNameOf"/>), or a name cannot stand in a section line (see <see cref="Build"/>).</exception>
	internal static IReadOnlyDictionary<string, string> BuildFiles(IReadOnlyList<BundledTemplate> templates)
	{
		ArgumentNullException.ThrowIfNull(templates);

		SortedDictionary<string, List<BundledTemplate>> groups = new(StringComparer.Ordinal);
		foreach (BundledTemplate template in templates)
		{
			string fileName = FileNameOf(template.Name);
			if (!groups.TryGetValue(fileName, out List<BundledTemplate>? members))
			{
				members = [];
				groups[fileName] = members;
			}

			members.Add(template);
		}

		SortedDictionary<string, string> files = new(StringComparer.Ordinal);
		foreach (KeyValuePair<string, List<BundledTemplate>> group in groups)
		{
			files[group.Key] = Build(group.Value);
		}

		return files;
	}

	/// <summary>Reads every golden data file of the bundle from the source tree.</summary>
	/// <returns>The text of each file, with LF line ends, by its name, in ordinal order of the names; empty when there is no file.</returns>
	/// <exception cref="InvalidOperationException">The solution file is not above the test binaries.</exception>
	internal static IReadOnlyDictionary<string, string> ReadFiles()
	{
		SortedDictionary<string, string> files = new(StringComparer.Ordinal);
		foreach (string fileName in GoldenFile.FileNames(FILE_PATTERN))
		{
			files[fileName] = GoldenFile.Read(fileName);
		}

		return files;
	}

	/// <summary>Writes the golden data files of the bundle to the source tree and deletes every file of the pattern that is not among them, so a vendor that left the bundle leaves no stale file.</summary>
	/// <param name="files">The text of each file by its name, as <see cref="BuildFiles"/> gives it.</param>
	/// <exception cref="InvalidOperationException">The solution file is not above the test binaries.</exception>
	internal static void WriteFiles(IReadOnlyDictionary<string, string> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		foreach (KeyValuePair<string, string> file in files)
		{
			GoldenFile.Write(file.Key, file.Value);
		}

		foreach (string stale in GoldenFile.FileNames(FILE_PATTERN).Where(name => !files.ContainsKey(name)))
		{
			GoldenFile.Delete(stale);
		}
	}

	/// <summary>Lists the names of the sections of a golden file, in the order they appear.</summary>
	/// <param name="golden">The text of the golden file, with LF line ends.</param>
	/// <returns>The template names.</returns>
	internal static IReadOnlyList<string> Names(string golden)
	{
		ArgumentNullException.ThrowIfNull(golden);

		return [.. golden.Split('\n').Where(static line => line.StartsWith(SECTION_PREFIX, StringComparison.Ordinal)).Select(static line => line[SECTION_PREFIX.Length..])];
	}

	/// <summary>Lists the names of the sections of a set of golden files, file by file in ordinal order of the file names.</summary>
	/// <param name="files">The text of each file by its name, with LF line ends.</param>
	/// <returns>The template names.</returns>
	internal static IReadOnlyList<string> Names(IReadOnlyDictionary<string, string> files)
	{
		ArgumentNullException.ThrowIfNull(files);

		return [.. files.OrderBy(static file => file.Key, StringComparer.Ordinal).SelectMany(static file => Names(file.Value))];
	}

	/// <summary>Compares one golden file with the dump of the current engine.</summary>
	/// <param name="expected">The text of the golden file, with LF line ends.</param>
	/// <param name="actual">The text the current engine gives.</param>
	/// <returns>
	/// <see langword="null"/> when the two are equal; otherwise a report that counts the sections that were added, removed and changed and shows, for the first few changed ones, where the first difference is and the
	/// lines that differ (<c>-</c> for the golden file, <c>+</c> for the engine), each cut to a readable length.
	/// </returns>
	internal static string? Compare(string expected, string actual)
	{
		ArgumentNullException.ThrowIfNull(expected);
		ArgumentNullException.ThrowIfNull(actual);

		return string.Equals(expected, actual, StringComparison.Ordinal) ? null : Report(Sections(expected, PREAMBLE_NAME), Sections(actual, PREAMBLE_NAME));
	}

	/// <summary>Compares the set of golden files with the dump of the current engine.</summary>
	/// <param name="expected">The text of each golden file by its name, with LF line ends.</param>
	/// <param name="actual">The text of each file that the current engine gives, by its name.</param>
	/// <returns>
	/// <see langword="null"/> when both sets have the same files with the same text; otherwise one report over all files, as <see cref="Compare(string, string)"/> gives it for one file. A file that is in only one set shows up
	/// as the sections and the comment lines it holds, added or removed.
	/// </returns>
	internal static string? Compare(IReadOnlyDictionary<string, string> expected, IReadOnlyDictionary<string, string> actual)
	{
		ArgumentNullException.ThrowIfNull(expected);
		ArgumentNullException.ThrowIfNull(actual);

		bool equal = expected.Count == actual.Count && expected.All(file => actual.TryGetValue(file.Key, out string? text) && string.Equals(file.Value, text, StringComparison.Ordinal));
		return equal ? null : Report(Sections(expected), Sections(actual));
	}

	private static string Report(Dictionary<string, string[]> expectedSections, Dictionary<string, string[]> actualSections)
	{
		List<string> removed = [.. expectedSections.Keys.Where(name => !actualSections.ContainsKey(name))];
		List<string> added = [.. actualSections.Keys.Where(name => !expectedSections.ContainsKey(name))];
		List<string> changed = [.. expectedSections.Keys.Where(name => actualSections.TryGetValue(name, out string[]? lines) && !expectedSections[name].AsSpan().SequenceEqual(lines))];

		StringBuilder report = new();
		report.Append("The dump of the engine differs from the golden files ").Append(FILE_PATTERN).Append(": ")
			.Append(Inv(changed.Count)).Append(" sections changed, ").Append(Inv(added.Count)).Append(" added, ").Append(Inv(removed.Count)).Append(" removed.\n");
		report.Append("If the change is intended, regenerate the files by running the golden test with ").Append(GoldenFile.UPDATE_VARIABLE).Append("=1, review the diff and commit it. Lines marked - are in the golden files, lines marked + are what the engine gives now.\n");
		if (changed.Count + added.Count + removed.Count == 0)
		{
			report.Append("Every section is equal; only the order of the sections, the spacing between them or the file they are in differs.\n");
		}

		AppendNames(report, "added", added);
		AppendNames(report, "removed", removed);
		foreach (string name in changed.Take(MAX_REPORTED_SECTIONS))
		{
			AppendChange(report, name, expectedSections[name], actualSections[name]);
		}

		if (changed.Count > MAX_REPORTED_SECTIONS)
		{
			report.Append("... and ").Append(Inv(changed.Count - MAX_REPORTED_SECTIONS)).Append(" more changed sections.\n");
		}

		return report.ToString();
	}

	private static Dictionary<string, string[]> Sections(IReadOnlyDictionary<string, string> files)
	{
		Dictionary<string, string[]> sections = new(StringComparer.Ordinal);
		foreach (KeyValuePair<string, string> file in files.OrderBy(static file => file.Key, StringComparer.Ordinal))
		{
			foreach (KeyValuePair<string, string[]> section in Sections(file.Value, "(the comment lines at the top of " + file.Key + ")"))
			{
				sections[section.Key] = section.Value;
			}
		}

		return sections;
	}

	private static Dictionary<string, string[]> Sections(string text, string preambleName)
	{
		Dictionary<string, List<string>> sections = new(StringComparer.Ordinal);
		List<string> current = [];
		sections[preambleName] = current;
		foreach (string line in text.Split('\n'))
		{
			if (line.StartsWith(SECTION_PREFIX, StringComparison.Ordinal))
			{
				current = [];
				sections[line[SECTION_PREFIX.Length..]] = current;
			}

			current.Add(line);
		}

		return sections.ToDictionary(static pair => pair.Key, static pair => pair.Value.ToArray(), StringComparer.Ordinal);
	}

	private static void AppendNames(StringBuilder report, string label, List<string> names)
	{
		if (names.Count == 0)
		{
			return;
		}

		report.Append(label).Append(": ").Append(string.Join(", ", names.Take(MAX_REPORTED_SECTIONS)));
		report.Append(names.Count > MAX_REPORTED_SECTIONS ? ", ... (" + Inv(names.Count) + " in all)\n" : "\n");
	}

	private static void AppendChange(StringBuilder report, string name, string[] expected, string[] actual)
	{
		int common = Math.Min(expected.Length, actual.Length);
		int prefix = 0;
		while (prefix < common && string.Equals(expected[prefix], actual[prefix], StringComparison.Ordinal))
		{
			prefix++;
		}

		int suffix = 0;
		while (suffix < common - prefix && string.Equals(expected[^(suffix + 1)], actual[^(suffix + 1)], StringComparison.Ordinal))
		{
			suffix++;
		}

		report.Append("changed: ").Append(name).Append(", first difference at line ").Append(Inv(prefix + 1)).Append(" of the section\n");
		AppendLines(report, "-", expected[prefix..(expected.Length - suffix)]);
		AppendLines(report, "+", actual[prefix..(actual.Length - suffix)]);
	}

	private static void AppendLines(StringBuilder report, string marker, string[] lines)
	{
		foreach (string line in lines.Take(MAX_REPORTED_LINES))
		{
			string shown = line.Length <= MAX_REPORTED_CHARS ? line : string.Concat(line.AsSpan(0, MAX_REPORTED_CHARS), "...");
			report.Append(INDENT).Append(marker).Append(' ').Append(shown).Append('\n');
		}

		if (lines.Length > MAX_REPORTED_LINES)
		{
			report.Append(INDENT).Append(marker).Append(" ... (").Append(Inv(lines.Length - MAX_REPORTED_LINES)).Append(" more lines)\n");
		}
	}
}

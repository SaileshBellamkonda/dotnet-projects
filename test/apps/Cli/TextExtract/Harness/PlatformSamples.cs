// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Harness;

/// <summary>
/// The collection and the platform files that the tests of the <c>--platforms</c> option use (section 4 of docs/dev/textextract/converter-spec.md).
/// The collection has fifteen templates (one of them, <c>orphan</c>, named by no entry) and fifteen index entries in nine groups, among
/// them platform patterns that stress the whole-match rule: an alternation, a pattern that is the prefix of a listed name, a pattern
/// that differs only in case and a pattern that matches inside a longer name.
/// </summary>
internal static class PlatformSamples
{
	/// <summary>The name of the platform file the tests write.</summary>
	internal const string FILE_NAME = "platforms.txt";

	/// <summary>The summary of a run on the sample collection that ends without an error.</summary>
	internal const string SUMMARY = "converted 15 templates and 15 index entries; 0 errors, 0 warnings, 0 infos.";

	/// <summary>The observation of the sample collection: the one template no entry names.</summary>
	internal const string ORPHAN_OBSERVATION = "orphan.textfsm: not referenced by the index";

	/// <summary>The name of the template that no entry names.</summary>
	internal const string ORPHAN = "orphan";

	private const string LEGACY_HEADER = "Template, Hostname, Platform, Command";

	/// <summary>Gets the names of the templates of the sample collection, without extension, orphan last.</summary>
	internal static IReadOnlyList<string> TemplateNames =>
	[
		"ios_a", "ios_b", "asa_a", "ftd_a", "hp_a", "junos_a", "linux_a", "set_a", "set_b", "shared", "only_other", "pre_a", "case_a", "vyos_a", ORPHAN,
	];

	/// <summary>Gets the lines of the legacy index of the sample collection.</summary>
	internal static IReadOnlyList<string> LegacyIndexLines =>
	[
		LEGACY_HEADER,
		"# Entries are grouped by platform.",
		"",
		"ios_a.textfsm, .*, cisco_ios, show a",
		"ios_b.textfsm, .*, cisco_ios, show b",
		"",
		"asa_a.textfsm, .*, cisco_(asa|ftd), show asa",
		"ftd_a.textfsm, .*, cisco_ftd, show ftd",
		"",
		"hp_a.textfsm, .*, (hp|aruba)_procurve, show hp",
		"",
		"junos_a.textfsm, .*, juniper_junos, show junos",
		"",
		"linux_a.textfsm, .*, linux, show linux",
		"set_a.textfsm:set_b.textfsm, .*, linux, show set",
		"shared.textfsm, .*, linux, show shared",
		"",
		"shared.textfsm, .*, zz_other, show shared other",
		"ios_a.textfsm, .*, zz_other, show a other",
		"only_other.textfsm, .*, zz_other, show only",
		"",
		"pre_a.textfsm, .*, cisco, show pre",
		"case_a.textfsm, .*, Linux, show case",
		"vyos_a.textfsm, .*, .*vyos.*, show vyos",
	];

	/// <summary>Gets the converted entry lines of the catalog of the sample collection, with the blank lines between its groups; the line before the first entry is the comment.</summary>
	internal static IReadOnlyList<string> ConvertedBody =>
	[
		"catalog 1",
		"",
		"# Entries are grouped by platform.",
		"",
		"entry `cisco_ios` `show a` uses ios_a",
		"entry `cisco_ios` `show b` uses ios_b",
		"",
		"entry `cisco_(asa|ftd)` `show asa` uses asa_a",
		"entry `cisco_ftd` `show ftd` uses ftd_a",
		"",
		"entry `(hp|aruba)_procurve` `show hp` uses hp_a",
		"",
		"entry `juniper_junos` `show junos` uses junos_a",
		"",
		"entry `linux` `show linux` uses linux_a",
		"entry `linux` `show set` uses set_a, set_b",
		"entry `linux` `show shared` uses shared",
		"",
		"entry `zz_other` `show shared other` uses shared",
		"entry `zz_other` `show a other` uses ios_a",
		"entry `zz_other` `show only` uses only_other",
		"",
		"entry `cisco` `show pre` uses pre_a",
		"entry `Linux` `show case` uses case_a",
		"entry `.*vyos.*` `show vyos` uses vyos_a",
	];

	/// <summary>Gets the second line of the notice of the catalog when the converter filters it by the platform file of the given name.</summary>
	/// <param name="platformFileName">The name of the platform file, without a directory.</param>
	/// <returns>The comment line.</returns>
	internal static string FilteredChangedLine(string platformFileName)
	{
		ArgumentNullException.ThrowIfNull(platformFileName);
		return "# Changed: converted to the TextExtract catalog syntax; the entries of platforms not listed in " + platformFileName + " were removed; otherwise unmodified.";
	}

	/// <summary>Writes the sample collection into the source directory of a workspace.</summary>
	/// <param name="workspace">The workspace.</param>
	internal static void Populate(BundleWorkspace workspace)
	{
		ArgumentNullException.ThrowIfNull(workspace);
		workspace.AddSource("LICENSE", SampleTexts.LICENSE_TEXT);
		workspace.AddSource(BundleNames.VERSION_FILE, SampleTexts.DEFAULT_TAG + "\n");
		foreach (string name in TemplateNames)
		{
			workspace.AddSource(name + ".textfsm", SampleTexts.GoodLegacy("A", name));
		}

		workspace.AddSource("index", Texts.Lines([.. LegacyIndexLines]));
	}

	/// <summary>Writes a platform file next to the source and output directories of a workspace.</summary>
	/// <param name="workspace">The workspace.</param>
	/// <param name="lines">The lines of the file, each ended by a line feed.</param>
	/// <returns>The path of the file.</returns>
	internal static string WritePlatforms(BundleWorkspace workspace, params ReadOnlySpan<string> lines)
	{
		return WritePlatformsText(workspace, Texts.Lines(lines));
	}

	/// <summary>Writes a platform file with the given text, as UTF-8 without byte-order mark.</summary>
	/// <param name="workspace">The workspace.</param>
	/// <param name="text">The text, written as given.</param>
	/// <returns>The path of the file.</returns>
	internal static string WritePlatformsText(BundleWorkspace workspace, string text)
	{
		return WritePlatformsBytes(workspace, Texts.Utf8().GetBytes(text));
	}

	/// <summary>Writes a platform file with the given bytes.</summary>
	/// <param name="workspace">The workspace.</param>
	/// <param name="bytes">The bytes.</param>
	/// <returns>The path of the file.</returns>
	internal static string WritePlatformsBytes(BundleWorkspace workspace, byte[] bytes)
	{
		ArgumentNullException.ThrowIfNull(workspace);
		string path = Path.Combine(workspace.Root, FILE_NAME);
		File.WriteAllBytes(path, bytes);
		return path;
	}

	/// <summary>Builds the converted text of one template of the sample collection.</summary>
	/// <param name="name">The name of the template, without extension.</param>
	/// <returns>The text.</returns>
	internal static string ConvertedTemplate(string name)
	{
		ArgumentNullException.ThrowIfNull(name);
		return SampleTexts.ConvertedTemplate(SampleTexts.DEFAULT_PREFIX + name + ".textfsm", SampleTexts.DEFAULT_TAG, SampleTexts.GoodBody("A", name));
	}

	/// <summary>Builds the converted catalog of the sample collection when the converter filters it: the notice with its second line extended, a blank line and the body.</summary>
	/// <param name="platformFileName">The name of the platform file, without a directory.</param>
	/// <param name="body">The lines after the notice and its blank line.</param>
	/// <returns>The text.</returns>
	internal static string FilteredCatalog(string platformFileName, params ReadOnlySpan<string> body)
	{
		string[] notice = SampleTexts.Notice(SampleTexts.DEFAULT_PREFIX + "index", SampleTexts.DEFAULT_TAG, catalog: true);
		List<string> lines = [notice[0], FilteredChangedLine(platformFileName), notice[2], notice[3], ""];
		foreach (string line in body)
		{
			lines.Add(line);
		}

		return Texts.Lines([.. lines]);
	}

	/// <summary>Builds the files that a run on the sample collection writes when the platform file keeps the given templates.</summary>
	/// <param name="templates">The names of the templates that are written.</param>
	/// <param name="catalog">The text of the catalog.</param>
	/// <returns>The expected files: name and text.</returns>
	internal static IReadOnlyDictionary<string, string> ExpectedFiles(IEnumerable<string> templates, string catalog)
	{
		ArgumentNullException.ThrowIfNull(templates);
		ArgumentNullException.ThrowIfNull(catalog);
		Dictionary<string, string> files = new()
		{
			["LICENSE"] = SampleTexts.LICENSE_TEXT,
			[BundleNames.VERSION_FILE] = SampleTexts.DEFAULT_TAG + "\n",
			["index.textextract-catalog"] = catalog,
		};
		foreach (string name in templates)
		{
			files[name + ".textextract"] = ConvertedTemplate(name);
		}

		return files;
	}

	/// <summary>
	/// The catalog body that remains when only the entries of <c>cisco_ios</c>, <c>cisco_asa</c>, <c>juniper_junos</c> and <c>linux</c> are kept: the blank lines
	/// left between two groups by the entries that were removed are one, and the blank lines after the last kept group are gone.
	/// </summary>
	internal static IReadOnlyList<string> KeptBodyOfTheFourPlatforms =>
	[
		"catalog 1",
		"",
		"# Entries are grouped by platform.",
		"",
		"entry `cisco_ios` `show a` uses ios_a",
		"entry `cisco_ios` `show b` uses ios_b",
		"",
		"entry `cisco_(asa|ftd)` `show asa` uses asa_a",
		"",
		"entry `juniper_junos` `show junos` uses junos_a",
		"",
		"entry `linux` `show linux` uses linux_a",
		"entry `linux` `show set` uses set_a, set_b",
		"entry `linux` `show shared` uses shared",
	];

	/// <summary>Gets the lines of the platform file that keeps the four platforms of <see cref="KeptBodyOfTheFourPlatforms"/>.</summary>
	internal static IReadOnlyList<string> FourPlatforms => ["cisco_ios", "cisco_asa", "juniper_junos", "linux"];

	/// <summary>Gets the templates that are written when the four platforms are kept.</summary>
	internal static IReadOnlyList<string> TemplatesOfTheFourPlatforms => ["ios_a", "ios_b", "asa_a", "junos_a", "linux_a", "set_a", "set_b", "shared"];
}

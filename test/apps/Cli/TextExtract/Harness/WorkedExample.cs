// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Harness;

/// <summary>
/// The small example of section 4 of docs/dev/textextract/converter-spec.md: the files of the source directory, the report of <c>convert src out</c> and the files of the
/// output directory, exactly as the specification gives them.
/// </summary>
internal static class WorkedExample
{
	private const string TAG = "v1.2.3";

	/// <summary>Gets the report that the specification gives for the example, line by line.</summary>
	internal static IReadOnlyList<string> ExpectedReport =>
	[
		"cisco_show_a-detail.textfsm: TX3051 Info at 4:1: '{,3}' was rewritten to '{0,3}'.",
		"cisco_show_a.textfsm: TX3051 Info at 5:1: '{,2}' was rewritten to '{0,2}'.",
		"cisco_show_b.textfsm: not referenced by the index",
		"index: template 'cisco_show_c' has no file",
		".gitattributes: ignored",
		"converted 3 templates and 3 index entries; 0 errors, 0 warnings, 2 infos.",
	];

	/// <summary>Gets the files of the output directory by name, with the text that the specification gives for each.</summary>
	internal static IReadOnlyDictionary<string, string> ExpectedOutput => new Dictionary<string, string>
	{
		["LICENSE"] = "Example licence notice.\n",
		["NTC_TEMPLATES_VERSION"] = "v1.2.3\n",
		["cisco_show_a-detail.textextract"] = SampleTexts.ConvertedTemplate(
			"ntc_templates/templates/cisco_show_a-detail.textfsm",
			TAG,
			"textextract 1",
			"",
			@"field A `\S+`",
			"",
			"state Start",
			"  match `a{0,3}{{A}}` then emit"),
		["cisco_show_a.textextract"] = SampleTexts.ConvertedTemplate(
			"ntc_templates/templates/cisco_show_a.textfsm",
			TAG,
			"textextract 1",
			"",
			@"field A `\S+`",
			"",
			"state Start",
			"  match `a {{A}}` then emit",
			"  match `b{0,2}{{A}}` then emit"),
		["cisco_show_b.textextract"] = SampleTexts.ConvertedTemplate(
			"ntc_templates/templates/cisco_show_b.textfsm",
			TAG,
			"textextract 1",
			"",
			@"field B `\S+`",
			"",
			"state Start",
			"  match `b {{B}}` then emit"),
		["index.textextract-catalog"] = SampleTexts.ConvertedCatalog(
			"ntc_templates/templates/index",
			TAG,
			"catalog 1",
			"",
			"entry `cisco_ios` `sh(o(w)?)? a` uses cisco_show_a",
			"entry `cisco_ios` `show a detail` uses cisco_show_a-detail",
			"entry `cisco_ios` `show c` uses cisco_show_c"),
	};

	/// <summary>Gets the names of the output files of the example, in the order the specification lists them.</summary>
	internal static IReadOnlyList<string> OutputNames =>
		["LICENSE", "NTC_TEMPLATES_VERSION", "cisco_show_a-detail.textextract", "cisco_show_a.textextract", "cisco_show_b.textextract", "index.textextract-catalog"];

	/// <summary>Writes the source directory of the example into the source directory of a workspace.</summary>
	/// <param name="workspace">The workspace.</param>
	internal static void Populate(BundleWorkspace workspace)
	{
		ArgumentNullException.ThrowIfNull(workspace);
		workspace.AddSource(".gitattributes", "* -text\n");
		workspace.AddSource("LICENSE", "Example licence notice.\n");
		workspace.AddSource("NTC_TEMPLATES_VERSION", "v1.2.3\n");
		workspace.AddSource(
			"cisco_show_a-detail.textfsm",
			Texts.Lines(@"Value A (\S+)", "", "Start", "  ^a{,3}${A} -> Record"));
		workspace.AddSource(
			"cisco_show_a.textfsm",
			Texts.Lines(@"Value A (\S+)", "", "Start", "  ^a ${A} -> Record", "  ^b{,2}${A} -> Record"));
		workspace.AddSource(
			"cisco_show_b.textfsm",
			Texts.Lines(@"Value B (\S+)", "", "Start", "  ^b ${B} -> Record"));
		workspace.AddSource(
			"index",
			Texts.Lines(
				"Template, Hostname, Platform, Command",
				"cisco_show_a.textfsm, .*, cisco_ios, sh[[ow]] a",
				"cisco_show_a-detail.textfsm, .*, cisco_ios, show a detail",
				"cisco_show_c.textfsm, .*, cisco_ios, show c"));
	}
}

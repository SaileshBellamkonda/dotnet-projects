// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Harness;

/// <summary>
/// The small legacy files the tests write into a source directory and the converted text that the specification gives for them:
/// the change notice of section 10 and the layout of section 3.7 of docs/dev/textextract/converter-spec.md. Nothing here depends on the converter.
/// </summary>
internal static class SampleTexts
{
	/// <summary>The default prefix of the path of a legacy file inside the upstream release (section 4 of docs/dev/textextract/converter-spec.md).</summary>
	internal const string DEFAULT_PREFIX = "ntc_templates/templates/";

	/// <summary>The tag of the small collections.</summary>
	internal const string DEFAULT_TAG = "v1.2.3";

	/// <summary>The content of the <c>LICENSE</c> file of the small collections.</summary>
	internal const string LICENSE_TEXT = "Example licence notice.\n";

	/// <summary>The column header line of a legacy index.</summary>
	internal const string INDEX_HEADER = "Template, Hostname, Platform, Command";

	/// <summary>Builds the four comment lines of the change notice (section 10).</summary>
	/// <param name="sourcePath">The path of the legacy file inside the upstream release.</param>
	/// <param name="tag">The release tag.</param>
	/// <param name="catalog"><see langword="true"/> for the wording of a catalog, <see langword="false"/> for that of a template.</param>
	/// <returns>The four lines.</returns>
	internal static string[] Notice(string sourcePath, string tag, bool catalog)
	{
		ArgumentNullException.ThrowIfNull(sourcePath);
		ArgumentNullException.ThrowIfNull(tag);
		string kind = catalog ? "catalog" : "template";
		return
		[
			"# Converted from " + sourcePath + " of the ntc-templates project, release " + tag + ".",
			"# Changed: converted to the TextExtract " + kind + " syntax; otherwise unmodified.",
			"# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.",
			"# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.",
		];
	}

	/// <summary>Builds the converted text of a template: the notice, a blank line and the body, every line ended by LF.</summary>
	/// <param name="sourcePath">The path of the legacy file inside the upstream release.</param>
	/// <param name="tag">The release tag.</param>
	/// <param name="body">The lines after the notice and its blank line.</param>
	/// <returns>The text.</returns>
	internal static string ConvertedTemplate(string sourcePath, string tag, params ReadOnlySpan<string> body)
	{
		return WithNotice(Notice(sourcePath, tag, catalog: false), body);
	}

	/// <summary>Builds the converted text of a catalog: the notice, a blank line and the body, every line ended by LF.</summary>
	/// <param name="sourcePath">The path of the legacy index inside the upstream release.</param>
	/// <param name="tag">The release tag.</param>
	/// <param name="body">The lines after the notice and its blank line.</param>
	/// <returns>The text.</returns>
	internal static string ConvertedCatalog(string sourcePath, string tag, params ReadOnlySpan<string> body)
	{
		return WithNotice(Notice(sourcePath, tag, catalog: true), body);
	}

	/// <summary>Builds a legacy template with one value, one state and one rule that records.</summary>
	/// <param name="field">The name of the value.</param>
	/// <param name="literal">The literal text that starts the rule pattern.</param>
	/// <returns>The legacy text.</returns>
	internal static string GoodLegacy(string field = "A", string literal = "a")
	{
		return Texts.Lines(
			"Value " + field + @" (\S+)",
			"",
			"Start",
			"  ^" + literal + " ${" + field + "} -> Record");
	}

	/// <summary>Builds the converted lines (after the notice) of <see cref="GoodLegacy(string, string)"/>.</summary>
	/// <param name="field">The name of the value.</param>
	/// <param name="literal">The literal text that starts the rule pattern.</param>
	/// <returns>The lines.</returns>
	internal static string[] GoodBody(string field = "A", string literal = "a")
	{
		return
		[
			"textextract 1",
			"",
			"field " + field + @" `\S+`",
			"",
			"state Start",
			"  match `" + literal + " {{" + field + "}}` then emit",
		];
	}

	/// <summary>Builds a legacy index with one entry per template name, in the order given.</summary>
	/// <param name="names">The template names, without extension.</param>
	/// <returns>The legacy text.</returns>
	internal static string LegacyIndex(params ReadOnlySpan<string> names)
	{
		List<string> lines = [INDEX_HEADER];
		foreach (string name in names)
		{
			lines.Add(name + ".textfsm, .*, p, show " + name);
		}

		return Texts.Lines([.. lines]);
	}

	/// <summary>Builds the converted lines (after the notice) of <see cref="LegacyIndex(ReadOnlySpan{string})"/>.</summary>
	/// <param name="names">The template names, without extension.</param>
	/// <returns>The lines.</returns>
	internal static string[] CatalogBody(params ReadOnlySpan<string> names)
	{
		List<string> lines = ["catalog 1", ""];
		foreach (string name in names)
		{
			lines.Add("entry `p` `show " + name + "` uses " + name);
		}

		return [.. lines];
	}

	private static string WithNotice(string[] notice, ReadOnlySpan<string> body)
	{
		List<string> lines = [.. notice, ""];
		foreach (string line in body)
		{
			lines.Add(line);
		}

		return Texts.Lines([.. lines]);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// Writes the change notice that precedes every converted file.
/// </summary>
/// <remarks>
/// <para>
/// The notice is the four comment lines of the specification followed by a blank line; it is the notice of a changed file
/// that the Apache License 2.0 asks for. The text is exact and nothing else is added or varied here. The converter application
/// extends the second line (the one that says what was changed) of the notice of a catalog that it filters by platform (see
/// <see cref="PlatformFilter"/>), so that the notice stays four comment lines and a blank line; the importer itself never does.
/// </para>
/// </remarks>
internal static class LegacyNotice
{
	/// <summary>
	/// The word that completes the second line for a template.
	/// </summary>
	internal const string TEMPLATE_SYNTAX = "template";

	/// <summary>
	/// The word that completes the second line for a catalog.
	/// </summary>
	internal const string CATALOG_SYNTAX = "catalog";

	/// <summary>
	/// The start of the second line of the notice, the line that says what was changed.
	/// </summary>
	internal const string CHANGED_LINE_START = "# Changed:";

	/// <summary>
	/// The end of the second line of the notice.
	/// </summary>
	internal const string OTHERWISE_UNMODIFIED = "; otherwise unmodified.";

	/// <summary>
	/// Appends the notice and its blank line when the options ask for it.
	/// </summary>
	/// <param name="output">The text written so far.</param>
	/// <param name="options">The options that hold the source path and the release tag.</param>
	/// <param name="syntax">The kind of file: <see cref="TEMPLATE_SYNTAX"/> or <see cref="CATALOG_SYNTAX"/>.</param>
	internal static void Append(StringBuilder output, ImportOptions options, string syntax)
	{
		if (!options.IncludeNotice)
		{
			return;
		}

		output.Append("# Converted from ").Append(options.SourcePath).Append(" of the ntc-templates project, release ").Append(options.UpstreamTag).Append(".\n");
		output.Append("# Changed: converted to the TextExtract ").Append(syntax).Append(" syntax").Append(OTHERWISE_UNMODIFIED).Append('\n');
		output.Append("# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.\n");
		output.Append("# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.\n");
		output.Append('\n');
	}
}

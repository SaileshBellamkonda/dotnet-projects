// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// A place that holds the schema file <c>schemas.json</c> and the schema scripts, one folder per schema. The full-install scripts
/// of a schema are in its folder <c>full</c>.
/// </summary>
internal interface IScriptSource
{
	/// <summary>
	/// Reads the schema file.
	/// </summary>
	/// <returns>The text of <c>schemas.json</c>, or <see langword="null"/> when the source has none.</returns>
	string? ReadSchemaFile();

	/// <summary>
	/// Lists the scripts of all folders.
	/// </summary>
	/// <returns>
	/// One path of the form <c>folder/file.pgsql</c> or <c>folder/full/file.pgsql</c> for each script, in no particular order.
	/// </returns>
	IReadOnlyList<string> ListScripts();

	/// <summary>
	/// Reads one script.
	/// </summary>
	/// <param name="path">A path that <see cref="ListScripts"/> returned.</param>
	/// <returns>The text of the script, without a byte order mark.</returns>
	string ReadScript(string path);
}

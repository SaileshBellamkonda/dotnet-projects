// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// One schema script.
/// </summary>
/// <param name="Schema">The schema the script belongs to, which is also the name of its folder.</param>
/// <param name="Number">
/// The number of the script within its schema, starting at 1. For a full-install script it is the version at which the script
/// creates the schema.
/// </param>
/// <param name="Path">
/// The path of the script in its source, of the form <c>schema/nnnnn-slug.pgsql</c>, or <c>schema/full/nnnnn-slug.pgsql</c>
/// for a full-install script.
/// </param>
internal sealed record DatabaseScript(string Schema, int Number, string Path)
{
	/// <summary>
	/// The folder of a schema that holds its full-install scripts.
	/// </summary>
	internal const string FULL_FOLDER = "full";

	/// <summary>
	/// Gets a value indicating whether the script creates the schema at the version of its number, in place of the scripts up
	/// to that number.
	/// </summary>
	/// <value><see langword="true"/> for a full-install script.</value>
	internal bool Full { get; init; }

	/// <summary>
	/// Gets the name under which the schema file declares the script, of the form <c>schema/nnnnn</c> or
	/// <c>schema/full/nnnnn</c>.
	/// </summary>
	internal string Id => IdOf(Full ? $"{Schema}/{FULL_FOLDER}" : Schema, Number);

	/// <summary>
	/// Forms the name of a script.
	/// </summary>
	/// <param name="schema">The schema of the script.</param>
	/// <param name="number">The number of the script.</param>
	/// <returns>The name, of the form <c>schema/nnnnn</c>.</returns>
	internal static string IdOf(string schema, int number) => string.Create(CultureInfo.InvariantCulture, $"{schema}/{number:D5}");
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// A script source in memory: the schema file and one script for each given name.
/// </summary>
/// <param name="schemaFile">The text of the schema file, or <see langword="null"/> for none.</param>
/// <param name="paths">The paths of the scripts.</param>
internal sealed class ScriptList(string? schemaFile, params string[] paths) : IScriptSource
{
	public string? ReadSchemaFile() => schemaFile;

	public IReadOnlyList<string> ListScripts() => paths;

	public string ReadScript(string path) => "SELECT 1;";

	/// <summary>
	/// Builds a source from declarations of the form <c>schema/n</c>, followed by <c>&lt; schema/n</c> for each required
	/// script and <c>! schema/n</c> for each repair script of a schema that it breaks.
	/// </summary>
	/// <param name="scripts">One declaration for each script, for example <c>logging/2 &lt; core/2</c>.</param>
	/// <returns>The source.</returns>
	internal static ScriptList Of(params string[] scripts)
	{
		Dictionary<string, Dictionary<string, List<string>>> entries = [];
		List<string> paths = [];
		foreach (string script in scripts)
		{
			string[] words = script.Split(' ');
			Dictionary<string, List<string>> entry = new() { ["requires"] = [], ["breaks"] = [] };
			for (int index = 1; index < words.Length; index += 2)
			{
				entry[words[index] == "<" ? "requires" : "breaks"].Add(Id(words[index + 1]));
			}

			entries.Add(Id(words[0]), entry);
			paths.Add(Id(words[0]) + "-step.pgsql");
		}

		return new ScriptList(JsonSerializer.Serialize(entries), [.. paths]);
	}

	// "core/2" stands for "core/00002" and "core/full/2" for "core/full/00002".
	internal static string Id(string shortId)
	{
		int separator = shortId.LastIndexOf('/');

		return string.Create(CultureInfo.InvariantCulture, $"{shortId[..separator]}/{int.Parse(shortId[(separator + 1)..], CultureInfo.InvariantCulture):D5}");
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// The schema file of a source with only some of its scripts.
/// </summary>
/// <param name="source">The source that is read.</param>
/// <param name="paths">The paths to list.</param>
internal sealed class ScriptSubset(IScriptSource source, params string[] paths) : IScriptSource
{
	public string? ReadSchemaFile() => source.ReadSchemaFile();

	public IReadOnlyList<string> ListScripts() => paths;

	public string ReadScript(string path) => source.ReadScript(path);
}

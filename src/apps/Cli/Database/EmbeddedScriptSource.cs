// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// The schema file and the scripts that are built into the tool.
/// </summary>
internal sealed class EmbeddedScriptSource : IScriptSource
{
	private const string PREFIX = "database/";

	private static readonly Assembly _assembly = typeof(EmbeddedScriptSource).Assembly;

	// MSBuild writes the folder separator of the build machine into a resource name, so Windows builds hold backslashes.
	private static readonly FrozenDictionary<string, string> _resources = _assembly.GetManifestResourceNames()
		.Where(static name => name.Replace('\\', '/').StartsWith(PREFIX, StringComparison.Ordinal))
		.ToFrozenDictionary(static name => name.Replace('\\', '/')[PREFIX.Length..], StringComparer.Ordinal);

	/// <inheritdoc />
	public string? ReadSchemaFile() => _resources.ContainsKey(ScriptCatalog.SCHEMA_FILE) ? ReadScript(ScriptCatalog.SCHEMA_FILE) : null;

	/// <inheritdoc />
	public IReadOnlyList<string> ListScripts() => [.. _resources.Keys.Where(static path => path.Contains('/', StringComparison.Ordinal))];

	/// <inheritdoc />
	public string ReadScript(string path)
	{
		using Stream stream = _assembly.GetManifestResourceStream(_resources[path])!;
		using StreamReader reader = new(stream, Encoding.UTF8);

		return reader.ReadToEnd();
	}
}

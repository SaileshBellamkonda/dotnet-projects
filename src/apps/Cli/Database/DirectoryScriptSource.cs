// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// The schema file and the scripts of a folder with the same shape as the built-in ones.
/// </summary>
/// <param name="root">The folder that holds <c>schemas.json</c> and one folder for each schema.</param>
internal sealed class DirectoryScriptSource(string root) : IScriptSource
{
	/// <inheritdoc />
	public string? ReadSchemaFile()
	{
		string path = Path.Combine(root, ScriptCatalog.SCHEMA_FILE);

		FileInfo file = new(path);
		if (!file.Exists)
		{
			return null;
		}

		// Checked before the file is read into memory.
		return file.Length > ScriptCatalog.MAXIMUM_SCHEMA_FILE_LENGTH ? throw ScriptCatalog.SchemaFileTooLarge() : File.ReadAllText(path);
	}

	/// <inheritdoc />
	/// <remarks>
	/// A file whose extension differs from <c>.pgsql</c> only in case is listed too, so that the catalog reports it and does
	/// not leave it out silently.
	/// </remarks>
	/// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
	public IReadOnlyList<string> ListScripts() =>
	[
		// One more than the catalog accepts is enough for it to refuse the folder.
		.. Directory.EnumerateDirectories(root)
			.SelectMany(static folder => Directory.EnumerateFiles(folder))
			.Where(static file => file.EndsWith(".pgsql", StringComparison.OrdinalIgnoreCase))
			.Select(static file => $"{Path.GetFileName(Path.GetDirectoryName(file))}/{Path.GetFileName(file)}")
			.Take(ScriptCatalog.MAXIMUM_SCRIPTS + 1),
	];

	/// <inheritdoc />
	public string ReadScript(string path) => File.ReadAllText(Path.Combine(root, path));
}

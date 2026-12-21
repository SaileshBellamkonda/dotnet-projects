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
			.SelectMany(ListSchemaFolder)
			.Where(static path => path.EndsWith(".pgsql", StringComparison.OrdinalIgnoreCase))
			.Take(ScriptCatalog.MAXIMUM_SCRIPTS + 1),
	];

	/// <inheritdoc />
	public string ReadScript(string path) => File.ReadAllText(Path.Combine(root, path));

	// The files of a schema folder and of its folder of full-install scripts. That folder is matched without regard to case,
	// so that the catalog reports a misspelled one.
	private static IEnumerable<string> ListSchemaFolder(string folder)
	{
		string schema = Path.GetFileName(folder);

		return Directory.EnumerateFiles(folder)
			.Select(file => $"{schema}/{Path.GetFileName(file)}")
			.Concat(Directory.EnumerateDirectories(folder)
				.Where(static child => string.Equals(Path.GetFileName(child), DatabaseScript.FULL_FOLDER, StringComparison.OrdinalIgnoreCase))
				.SelectMany(child => Directory.EnumerateFiles(child).Select(file => $"{schema}/{Path.GetFileName(child)}/{Path.GetFileName(file)}")));
	}
}

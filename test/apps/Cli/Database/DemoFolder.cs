// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// A folder with the one schema <c>demo</c>. The first script creates the schema with its version history; each given script
/// follows it and records its own number.
/// </summary>
internal sealed class DemoFolder : IDisposable
{
	private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("goldbull-db-tests-");

	/// <summary>
	/// Initializes a new instance of the <see cref="DemoFolder"/> class and writes its files.
	/// </summary>
	/// <param name="scripts">The texts of the second and later scripts.</param>
	internal DemoFolder(params string[] scripts)
	{
		Directory.CreateDirectory(System.IO.Path.Combine(Path, "demo"));
		File.WriteAllText(
			System.IO.Path.Combine(Path, "schemas.json"),
			"{" + string.Join(',', Enumerable.Range(1, scripts.Length + 1).Select(static number => $"\"{DatabaseScript.IdOf("demo", number)}\":{{}}")) + "}");
		Write(1, """
			CREATE SCHEMA demo;
			CREATE TABLE demo.history (version INTEGER NOT NULL);
			CREATE FUNCTION demo.get_version() RETURNS INTEGER LANGUAGE sql STABLE
				AS 'SELECT COALESCE(max(version), 0) FROM demo.history';
			INSERT INTO demo.history VALUES (1);
			""");
		for (int index = 0; index < scripts.Length; index++)
		{
			Write(index + 2, scripts[index] + string.Create(CultureInfo.InvariantCulture, $"\nINSERT INTO demo.history VALUES ({index + 2});"));
		}
	}

	internal string Path => _folder.FullName;

	internal IScriptSource Source => new DirectoryScriptSource(Path);

	/// <inheritdoc />
	public void Dispose() => _folder.Delete(recursive: true);

	private void Write(int number, string script) =>
		File.WriteAllText(System.IO.Path.Combine(Path, "demo", string.Create(CultureInfo.InvariantCulture, $"{number:D5}-step.pgsql")), script);
}

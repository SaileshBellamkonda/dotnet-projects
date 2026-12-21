// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Tests of the order of the scripts and of the checks on the schema file and the script names, both for the built-in
/// scripts and for a folder.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptCatalogTests : IDisposable
{
	private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("goldbull-db-tests-");

	/// <inheritdoc />
	public void Dispose() => _folder.Delete(recursive: true);

	/// <summary>
	/// The expected order comes from the dependency guards of the scripts: every schema needs core and nothing else, and
	/// schemas that do not depend on each other run in ordinal name order.
	/// </summary>
	[Fact]
	public void Order_BuiltInScripts_RunsCoreFirstAndEachSchemaInOneBlock()
	{
		IReadOnlyList<DatabaseScript> scripts = ScriptCatalog.Load(new EmbeddedScriptSource()).Order([]);

		Assert.Equal(["core", "logging", "nettiller", "opsrotaplus", "workflow"], Blocks(scripts));
		foreach (IGrouping<string, DatabaseScript> schema in scripts.GroupBy(static script => script.Schema))
		{
			Assert.Equal(Enumerable.Range(1, schema.Count()), schema.Select(static script => script.Number));
		}
	}

	/// <summary>
	/// The built-in source and the repository folder, read as a folder source, hold the same scripts with the same text.
	/// </summary>
	[Fact]
	public void BuiltInScripts_MatchTheRepositoryFolder()
	{
		EmbeddedScriptSource embedded = new();
		DirectoryScriptSource folder = new(RepositoryScriptFolder());

		Assert.Equal(folder.ReadSchemaFile(), embedded.ReadSchemaFile());
		Assert.Equal(folder.ListScripts().Order(StringComparer.Ordinal), embedded.ListScripts().Order(StringComparer.Ordinal));
		Assert.NotEmpty(embedded.ListScripts());
		foreach (string path in embedded.ListScripts())
		{
			Assert.Equal(folder.ReadScript(path), embedded.ReadScript(path));
		}
	}

	[Theory]
	[InlineData("logging", "core,logging")]
	[InlineData("core", "core")]
	[InlineData("workflow,nettiller", "core,nettiller,workflow")]
	public void Order_Selection_PullsInTheDependencies(string selection, string expected)
	{
		ArgumentNullException.ThrowIfNull(selection);
		ArgumentNullException.ThrowIfNull(expected);

		ScriptCatalog catalog = ScriptCatalog.Load(new EmbeddedScriptSource());

		IReadOnlyList<DatabaseScript> scripts = catalog.Order(selection.Split(','));

		Assert.Equal(expected.Split(','), Blocks(scripts));
	}

	[Fact]
	public void Order_Folder_PutsTransitiveDependenciesFirstAndSortsByNumber()
	{
		// The names are chosen so that ordinal name order is the wrong order.
		WriteSchemas("""{ "a": ["m"], "m": ["z"], "z": [], "b": [] }""");
		WriteScripts("a/00001-a.pgsql", "m/00001-m.pgsql", "b/00001-b.pgsql");
		WriteScripts("z/00002-second.pgsql", "z/00001-first.pgsql");

		IReadOnlyList<DatabaseScript> scripts = Load().Order(["a"]);

		Assert.Equal(["z/00001-first.pgsql", "z/00002-second.pgsql", "m/00001-m.pgsql", "a/00001-a.pgsql"], scripts.Select(static script => script.Path));
		Assert.Equal([1, 2, 1, 1], scripts.Select(static script => script.Number));
	}

	[Fact]
	public void Order_UnknownSchema_Fails()
	{
		ScriptCatalog catalog = ScriptCatalog.Load(new EmbeddedScriptSource());

		ArgumentException exception = Assert.Throws<ArgumentException>(() => catalog.Order(["core", "nope"]));

		Assert.Contains("'nope'", exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("""{ "a": ["b"], "b": ["a"] }""", "a -> b -> a")]
	[InlineData("""{ "a": ["a"], "b": [] }""", "a -> a")]
	[InlineData("""{ "a": ["nope"], "b": [] }""", "'nope'")]
	[InlineData("""{ "a": [], "a": [], "b": [] }""", "'a' twice")]
	[InlineData("""{ "a": [], "b": [], "B;drop": [] }""", "'B;drop'")]
	[InlineData("""{ "a": "b", "b": [] }""", "array")]
	[InlineData("""{ "a": [1], "b": [] }""", "array")]
	[InlineData("""["a", "b"]""", "object")]
	[InlineData("""{ "a": [], """, "JSON")]
	public void Load_BadSchemaFile_Fails(string schemaFile, string expected)
	{
		WriteSchemas(schemaFile);
		WriteScripts("a/00001-a.pgsql", "b/00001-b.pgsql");

		InvalidDataException exception = Assert.Throws<InvalidDataException>(Load);

		Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Load_NoSchemaFile_Fails()
	{
		WriteScripts("a/00001-a.pgsql");

		InvalidDataException exception = Assert.Throws<InvalidDataException>(Load);

		Assert.Contains("schemas.json", exception.Message, StringComparison.Ordinal);
	}

	// The numbering rule is that of docs/dev/sql.md: nnnnn-slug.pgsql, numbered from 1 without a gap, one script per number.
	[Theory]
	[InlineData("a/00001-a.pgsql,a/00003-c.pgsql", "00002")]
	[InlineData("a/00002-b.pgsql", "00001")]
	[InlineData("a/00001-a.pgsql,a/00001-b.pgsql", "00001")]
	[InlineData("a/00001-a.pgsql,a/2-b.pgsql", "a/2-b.pgsql")]
	[InlineData("a/00001-a.pgsql,a/00002-b.PGSQL", "a/00002-b.PGSQL")]
	[InlineData("a/00001-a.pgsql,a/00000-z.pgsql", "a/00000-z.pgsql")]
	[InlineData("a/00001-a.pgsql,other/00001-a.pgsql", "'other'")]
	public void Load_BadScripts_Fails(string paths, string expected)
	{
		ArgumentNullException.ThrowIfNull(paths);

		WriteSchemas("""{ "a": [] }""");
		WriteScripts(paths.Split(','));

		InvalidDataException exception = Assert.Throws<InvalidDataException>(Load);

		Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Load_ListedSchemaWithoutScripts_Fails()
	{
		WriteSchemas("""{ "a": [], "b": [] }""");
		WriteScripts("a/00001-a.pgsql");

		InvalidDataException exception = Assert.Throws<InvalidDataException>(Load);

		Assert.Contains("'b'", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Load_MissingFolder_Fails()
	{
		DirectoryScriptSource source = new(Path.Combine(_folder.FullName, "missing"));

		Assert.Throws<DirectoryNotFoundException>(() => ScriptCatalog.Load(source));
	}

	private static List<string> Blocks(IReadOnlyList<DatabaseScript> scripts) =>
		[.. scripts.Where((script, index) => index == 0 || scripts[index - 1].Schema != script.Schema).Select(static script => script.Schema)];

	private static string RepositoryScriptFolder()
	{
		for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
		{
			string candidate = Path.Combine(folder.FullName, "database", "postgresql");
			if (Directory.Exists(candidate))
			{
				return candidate;
			}
		}

		throw new DirectoryNotFoundException("No database/postgresql folder above the test assembly.");
	}

	private ScriptCatalog Load() => ScriptCatalog.Load(new DirectoryScriptSource(_folder.FullName));

	private void WriteSchemas(string text) => File.WriteAllText(Path.Combine(_folder.FullName, "schemas.json"), text);

	private void WriteScripts(params string[] paths)
	{
		foreach (string path in paths)
		{
			string file = Path.Combine(_folder.FullName, path);
			Directory.CreateDirectory(Path.GetDirectoryName(file)!);
			File.WriteAllText(file, "SELECT 1;");
		}
	}
}

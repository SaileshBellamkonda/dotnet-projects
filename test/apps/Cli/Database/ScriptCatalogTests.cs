// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Tests of the script sources and of the checks on the schema file and the script names.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptCatalogTests
{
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

	/// <summary>
	/// The expected requirements of a script are its guards: a script states the lowest version of another schema that it
	/// needs as <c>schema.get_version() &lt; n</c> and raises <c>SV002</c> (docs/dev/sql.md, "Adding a Script").
	/// </summary>
	[Fact]
	public void BuiltInDeclarations_MatchTheVersionGuardsOfTheScripts() => AssertDeclarationsMatchGuards(new EmbeddedScriptSource());

	// The repository has no full-install script, so a folder with one shows that the comparison reads its declaration.
	[Theory]
	[InlineData(2, true)]
	[InlineData(1, false)]
	public void VersionGuardComparison_CoversFullScripts(int guard, bool matches)
	{
		using BreakFolder folder = new(full: true, fullGuard: guard);

		Exception? exception = Record.Exception(() => AssertDeclarationsMatchGuards(new ScriptSubset(folder.Source, "extra/full/00002-step.pgsql")));

		Assert.Equal(matches, exception is null);
	}

	private static void AssertDeclarationsMatchGuards(IScriptSource source)
	{
		using JsonDocument schemaFile = JsonDocument.Parse(source.ReadSchemaFile()!);
		Assert.NotEmpty(source.ListScripts());
		foreach (string path in source.ListScripts())
		{
			string schema = path[..path.IndexOf('/', StringComparison.Ordinal)];
			JsonElement entry = schemaFile.RootElement.GetProperty(path[..(path.LastIndexOf('/') + 6)]);
			IEnumerable<string> declared = entry.TryGetProperty("requires", out JsonElement requires)
				? requires.EnumerateArray().Select(static item => item.GetString()!).Where(id => !id.StartsWith(schema + "/", StringComparison.Ordinal))
				: [];
			IEnumerable<string> guarded = Regex.Matches(source.ReadScript(path), @"\b([a-z0-9_]+)\.get_version\(\)\s*<\s*([0-9]+)", RegexOptions.None, TimeSpan.FromSeconds(2))
				.Where(match => match.Groups[1].Value != schema)
				.Select(static match => DatabaseScript.IdOf(match.Groups[1].Value, int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture)))
				.Distinct();

			Assert.Equal(guarded.Order(StringComparer.Ordinal), declared.Order(StringComparer.Ordinal));
		}
	}

	[Theory]
	[InlineData("""{ "a/00001": {}, "a/00001": {}, "b/00001": {} }""", "'a/00001' twice")]
	[InlineData("""{ "a/00001": { "requires": [], "requires": [] }, "b/00001": {} }""", "'requires' twice")]
	[InlineData("""{ "a/00001": {}, "b/00001": {}, "B;drop/00001": {} }""", "'B;drop/00001'")]
	[InlineData("""{ "a/1": {}, "b/00001": {} }""", "'a/1'")]
	[InlineData("""{ "a": [], "b": [] }""", "'a'")]
	[InlineData("""{ "a/00001": [], "b/00001": {} }""", "object")]
	[InlineData("""{ "a/00001": { "require": [] }, "b/00001": {} }""", "'require'")]
	[InlineData("""{ "a/00001": { "requires": "b/00001" }, "b/00001": {} }""", "array")]
	[InlineData("""{ "a/00001": { "breaks": [1] }, "b/00001": {} }""", "array")]
	[InlineData("""{ "a/00001": { "requires": ["b/00002"] }, "b/00001": {} }""", "b/00002")]
	[InlineData("""{ "a/00001": {} }""", "b/00001")]
	[InlineData("""{ "a/00001": {}, "b/00001": {}, "c/00001": {} }""", "c/00001")]
	[InlineData("""["a/00001"]""", "object")]
	[InlineData("""{ "a/00001": {}, """, "JSON")]
	public void Load_BadSchemaFile_Fails(string schemaFile, string expected)
	{
		AssertInvalid(new ScriptList(schemaFile, "a/00001-a.pgsql", "b/00001-b.pgsql"), expected);
	}

	// A repair runs after the script that breaks its schema, so it has to require it, and one repair for each broken schema
	// is all there can be: a second one would have to run both before the break, as a script below the first, and after it.
	[Theory]
	[InlineData("core/1,core/2 ! logging/2,logging/1,logging/2", "logging/00002 does not require core/00002")]
	[InlineData("core/1 ! core/2,core/2 < core/1", "its own schema")]
	[InlineData("core/1 ! logging/1 ! logging/2,logging/1 < core/1,logging/2 < core/1", "two repair scripts")]
	[InlineData("core/1 < logging/1,logging/1 < core/1", "cycle")]
	[InlineData("core/1 < core/2,core/2", "cycle")]
	[InlineData("core/1,core/2 ! logging/2,logging/1 < core/2,logging/2 < core/2", "cycle")]
	public void Load_ContradictoryDeclarations_Fails(string scripts, string expected)
	{
		ArgumentNullException.ThrowIfNull(scripts);

		AssertInvalid(ScriptList.Of(scripts.Split(',')), expected);
	}

	[Fact]
	public void Load_NoScript_Fails() => AssertInvalid(new ScriptList("{}"), "no script");

	// The limits are checked before the file is parsed or anything is planned.
	[Fact]
	public void Load_SchemaFileAboveTheSizeLimit_Fails() =>
		AssertInvalid(new ScriptList(new string(' ', ScriptCatalog.MAXIMUM_SCHEMA_FILE_LENGTH + 1), "a/00001-a.pgsql"), "larger than");

	[Fact]
	public void ReadSchemaFile_FileAboveTheSizeLimit_Fails()
	{
		DirectoryInfo folder = Directory.CreateTempSubdirectory("goldbull-db-tests-");
		try
		{
			using (FileStream file = File.Create(Path.Combine(folder.FullName, "schemas.json")))
			{
				file.SetLength(ScriptCatalog.MAXIMUM_SCHEMA_FILE_LENGTH + 1L);
			}

			Assert.Throws<InvalidDataException>(() => new DirectoryScriptSource(folder.FullName).ReadSchemaFile());
		}
		finally
		{
			folder.Delete(recursive: true);
		}
	}

	[Fact]
	public void Load_MoreScriptsThanTheLimit_Fails()
	{
		string[] scripts = [.. Enumerable.Range(1, ScriptCatalog.MAXIMUM_SCRIPTS + 1).Select(static number => DatabaseScript.IdOf("a", number))];
		string schemaFile = "{" + string.Join(',', scripts.Select(static id => $"\"{id}\":{{}}")) + "}";

		AssertInvalid(new ScriptList(schemaFile, [.. scripts.Select(static id => id + "-a.pgsql")]), "1000 scripts");
	}

	// The longest chains the limit allows: one schema, and one schema for each script, which is as deep as a walk can get.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Load_ChainAtTheLimit_Plans(bool schemaForEachScript)
	{
		string[] scripts =
		[
			.. Enumerable.Range(1, ScriptCatalog.MAXIMUM_SCRIPTS).Select(number => (schemaForEachScript, number) switch
			{
				(false, _) => string.Create(CultureInfo.InvariantCulture, $"a/{number}"),
				(true, 1) => "s1/1",
				_ => string.Create(CultureInfo.InvariantCulture, $"s{number}/1 < s{number - 1}/1"),
			}),
		];

		ScriptCatalog catalog = ScriptCatalog.Load(ScriptList.Of(scripts));

		string last = schemaForEachScript ? "s1000" : "a";
		Assert.Equal(ScriptCatalog.MAXIMUM_SCRIPTS, catalog.Plan(new Dictionary<string, int>(), [last]).Groups.Count);
		Assert.Equal(schemaForEachScript ? 1000 : 1, catalog.RequiredSchemas([last]).Count);
	}

	[Fact]
	public void Load_NoSchemaFile_Fails() => AssertInvalid(new ScriptList(null, "a/00001-a.pgsql"), "schemas.json");

	// The numbering rule is that of docs/dev/sql.md: nnnnn-slug.pgsql, numbered from 1 without a gap, one script per number.
	[Theory]
	[InlineData("a/00001-a.pgsql,a/00003-c.pgsql", "00002")]
	[InlineData("a/00002-b.pgsql", "00001")]
	[InlineData("a/00001-a.pgsql,a/00001-b.pgsql", "00001")]
	[InlineData("a/00001-a.pgsql,a/2-b.pgsql", "a/2-b.pgsql")]
	[InlineData("a/00001-a.pgsql,a/00002-b.PGSQL", "a/00002-b.PGSQL")]
	[InlineData("a/00001-a.pgsql,a/00000-z.pgsql", "a/00000-z.pgsql")]
	public void Load_BadScripts_Fails(string paths, string expected)
	{
		ArgumentNullException.ThrowIfNull(paths);

		AssertInvalid(new ScriptList("""{ "a/00001": {}, "a/00002": {}, "a/00003": {} }""", paths.Split(',')), expected);
	}

	[Fact]
	public void Load_MissingFolder_Fails()
	{
		DirectoryScriptSource source = new(Path.Combine(AppContext.BaseDirectory, "no-such-folder"));

		Assert.Throws<DirectoryNotFoundException>(() => ScriptCatalog.Load(source));
	}

	private static void AssertInvalid(IScriptSource source, string expected)
	{
		InvalidDataException exception = Assert.Throws<InvalidDataException>(() => ScriptCatalog.Load(source));

		Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
	}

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
}

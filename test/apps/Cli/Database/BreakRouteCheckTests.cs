// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// The check of every declared break, over the built-in scripts and over demo folders that show what it reports.
/// </summary>
/// <param name="server">The shared PostgreSQL server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BreakRouteCheckTests(DatabaseServerFixture server) : IClassFixture<DatabaseServerFixture>
{
	[Fact]
	public async Task BuiltInScripts_EveryDeclaredBreakHasARouteToTheSameCatalogAsync()
	{
		EmbeddedScriptSource source = new();
		using JsonDocument schemaFile = JsonDocument.Parse(source.ReadSchemaFile()!);
		int declared = schemaFile.RootElement.EnumerateObject()
			.Sum(static entry => entry.Value.TryGetProperty("breaks", out JsonElement breaks) ? breaks.GetArrayLength() : 0);

		BreakRoutes routes = await CheckAsync(source);

		Assert.Equal(declared, routes.Checked + routes.Skipped);
		Assert.Empty(routes.Findings);
	}

	// Without a full script the schema is added by replay, with one it is added by that script.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DemoFolder_GoodRoute_PassesAsync(bool full)
	{
		using BreakFolder folder = new(full: full);

		BreakRoutes routes = await CheckAsync(folder.Source);

		Assert.Equal(1, routes.Checked);
		Assert.Empty(routes.Findings);
	}

	[Fact]
	public async Task DemoFolder_BreakWithoutARoute_IsReportedAsync()
	{
		// The first script of the broken schema only runs as long as the breaking script has not.
		using BreakFolder folder = new(firstTail: " SELECT 1 / (CASE WHEN to_regclass('base.second') IS NULL THEN 1 ELSE 0 END);");

		BreakRoutes routes = await CheckAsync(folder.Source);

		Assert.Equal(1, routes.Checked);
		string finding = Assert.Single(routes.Findings);
		Assert.Contains("base/00002 breaks extra", finding, StringComparison.Ordinal);
		Assert.Contains("no route", finding, StringComparison.Ordinal);
		Assert.Contains("22012", finding, StringComparison.Ordinal);
	}

	[Fact]
	public async Task DemoFolder_FullScriptThatDiffers_IsReportedAsync()
	{
		using BreakFolder folder = new(full: true, fullTail: " CREATE TABLE extra.forgotten (id INTEGER);");

		BreakRoutes routes = await CheckAsync(folder.Source);

		Assert.Equal(1, routes.Checked);
		string finding = Assert.Single(routes.Findings);
		Assert.Contains("differs", finding, StringComparison.Ordinal);
		Assert.Contains("extra.forgotten", finding, StringComparison.Ordinal);
	}

	// A schema that the breaking script itself needs is installed before the break, so there is nothing to add late.
	[Fact]
	public async Task DemoFolder_BrokenSchemaThatTheBreakNeeds_IsSkippedAsync()
	{
		using BreakFolder folder = new();
		OverriddenSchemaFile source = new(
			folder.Source,
			"""
			{
				"base/00001": {},
				"base/00002": { "requires": ["extra/00001"], "breaks": ["extra/00002"] },
				"extra/00001": { "requires": ["base/00001"] },
				"extra/00002": { "requires": ["base/00002"] },
				"other/00001": { "requires": ["base/00002"] }
			}
			""");

		BreakRoutes routes = await CheckAsync(source);

		Assert.Equal(0, routes.Checked);
		Assert.Equal(1, routes.Skipped);
		Assert.Empty(routes.Findings);
	}

	[Theory]
	[InlineData(" DELETE FROM extra.history;", "version | extra | 0")]
	[InlineData(" DELETE FROM extra.history WHERE version = 2;", "version | extra | 1")]
	public async Task DemoFolder_FullScriptThatRecordsAWrongVersion_IsReportedAsync(string fullTail, string expected)
	{
		using BreakFolder folder = new(full: true, fullTail: fullTail);

		BreakRoutes routes = await CheckAsync(folder.Source);

		Assert.Contains(expected, Assert.Single(routes.Findings), StringComparison.Ordinal);
	}

	// Each statement changes one kind of object, which the comparison has to see.
	[Theory]
	[InlineData("CREATE SCHEMA more")]
	[InlineData("ALTER TABLE s.t ALTER COLUMN n SET DEFAULT 2")]
	[InlineData("ALTER TABLE s.t ALTER COLUMN n SET NOT NULL")]
	[InlineData("ALTER TABLE s.t ALTER COLUMN m TYPE BIGINT")]
	[InlineData("ALTER TABLE s.t ADD CONSTRAINT chk_t CHECK (n > 0)")]
	[InlineData("CREATE INDEX idx_t ON s.t (n)")]
	[InlineData("ALTER SEQUENCE s.q INCREMENT BY 5")]
	[InlineData("ALTER TYPE s.e ADD VALUE 'c'")]
	[InlineData("CREATE OR REPLACE VIEW s.v AS SELECT n FROM s.t WHERE n > 1")]
	[InlineData("CREATE OR REPLACE FUNCTION s.f() RETURNS INTEGER LANGUAGE sql AS 'SELECT 2'")]
	[InlineData("ALTER TABLE s.t DISABLE TRIGGER tr_t")]
	[InlineData("GRANT SELECT ON s.t TO PUBLIC")]
	[InlineData("REVOKE ALL ON FUNCTION s.f() FROM PUBLIC")]
	[InlineData("ALTER TABLE s.t OWNER TO pg_monitor")]
	public async Task CatalogSnapshot_SeesAChangeAsync(string change)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		await Sql.RunAsync(
			database,
			"""
			CREATE SCHEMA s;
			CREATE TABLE s.t (n INTEGER, m INTEGER);
			CREATE SEQUENCE s.q;
			CREATE TYPE s.e AS ENUM ('a', 'b');
			CREATE VIEW s.v AS SELECT n FROM s.t;
			CREATE FUNCTION s.f() RETURNS INTEGER LANGUAGE sql AS 'SELECT 1';
			CREATE FUNCTION s.g() RETURNS trigger LANGUAGE plpgsql AS 'BEGIN RETURN NEW; END';
			CREATE TRIGGER tr_t BEFORE INSERT ON s.t FOR EACH ROW EXECUTE FUNCTION s.g();
			""",
			cancellationToken);
		IReadOnlyList<string> before = await CatalogSnapshot.ReadAsync(database, cancellationToken);

		await Sql.RunAsync(database, change, cancellationToken);
		IReadOnlyList<string> after = await CatalogSnapshot.ReadAsync(database, cancellationToken);

		Assert.NotEqual(before, after);
	}

	// Each statement changes one thing that only the named kind of line shows.
	[Theory]
	[InlineData("COMMENT ON TABLE s.t IS 'x'", "comment |")]
	[InlineData("CREATE STATISTICS s.st ON n, m FROM s.t", "statistics |")]
	[InlineData("CREATE RULE rl AS ON INSERT TO s.t DO ALSO NOTHING", "rule |")]
	[InlineData("ALTER TABLE s.child INHERIT s.t", "inherits |")]
	[InlineData("ALTER INDEX s.idx_p ATTACH PARTITION s.idx_p1", "valid=true")]
	[InlineData("ALTER SEQUENCE s.q OWNED BY s.t.n", "owned by |")]
	[InlineData("CREATE COLLATION s.coll (locale = 'C')", "collation |")]
	[InlineData("ALTER TABLE s.t REPLICA IDENTITY FULL", "replica=f")]
	[InlineData("ALTER TABLE s.child ALTER COLUMN x SET STORAGE EXTERNAL", "storage=e")]
	[InlineData("ALTER TABLE s.child ALTER COLUMN x SET STATISTICS 50", "target=50")]
	[InlineData("ALTER TABLE s.child ALTER COLUMN x SET (n_distinct = 5)", "n_distinct=5")]
	public async Task CatalogSnapshot_SeesTheKindAsync(string change, string expected)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		await Sql.RunAsync(
			database,
			"""
			CREATE SCHEMA s;
			CREATE TABLE s.t (n INTEGER, m INTEGER);
			CREATE TABLE s.child (n INTEGER, m INTEGER, x TEXT);
			CREATE SEQUENCE s.q;
			CREATE TABLE s.p (n INTEGER) PARTITION BY RANGE (n);
			CREATE TABLE s.p1 PARTITION OF s.p FOR VALUES FROM (0) TO (10);
			CREATE INDEX idx_p ON ONLY s.p (n);
			CREATE INDEX idx_p1 ON s.p1 (n);
			""",
			cancellationToken);
		IReadOnlyList<string> before = await CatalogSnapshot.ReadAsync(database, cancellationToken);

		await Sql.RunAsync(database, change, cancellationToken);
		IReadOnlyList<string> after = await CatalogSnapshot.ReadAsync(database, cancellationToken);

		Assert.Contains(after.Except(before), line => line.Contains(expected, StringComparison.Ordinal));
	}

	private Task<BreakRoutes> CheckAsync(IScriptSource source) =>
		BreakRouteCheck.RunAsync(source, server.CreateDatabaseAsync, TestContext.Current.CancellationToken);

	private sealed class OverriddenSchemaFile(IScriptSource scripts, string schemaFile) : IScriptSource
	{
		public string? ReadSchemaFile() => schemaFile;

		public IReadOnlyList<string> ListScripts() => scripts.ListScripts();

		public string ReadScript(string path) => scripts.ReadScript(path);
	}
}

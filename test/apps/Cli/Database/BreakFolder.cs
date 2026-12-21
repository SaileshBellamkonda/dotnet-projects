// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// A folder of small scripts with a break: <c>base/00002</c> breaks <c>extra</c>, which <c>extra/00002</c> repairs, and
/// <c>other/00001</c> needs <c>base/00002</c>. The scripts are not re-runnable, so running one twice fails the run.
/// </summary>
internal sealed class BreakFolder : IDisposable
{
	private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("goldbull-db-tests-");

	/// <summary>
	/// Initializes a new instance of the <see cref="BreakFolder"/> class and writes its files.
	/// </summary>
	/// <param name="repairTail">A statement added to the end of the repair script, or an empty string.</param>
	/// <param name="full">Whether <c>extra</c> also has a full-install script of version 2.</param>
	/// <param name="fullGuard">The version of <c>base</c> that the full script checks for.</param>
	/// <param name="firstTail">A statement added to the end of the first script of <c>extra</c>, or an empty string.</param>
	/// <param name="fullTail">A statement added to the end of the full script, or an empty string.</param>
	internal BreakFolder(string repairTail = "", bool full = false, int fullGuard = 2, string firstTail = "", string fullTail = "")
	{
		File.WriteAllText(
			System.IO.Path.Combine(Path, "schemas.json"),
			$$"""
			{
				"base/00001": {},
				"base/00002": { "breaks": ["extra/00002"] },
				"extra/00001": { "requires": ["base/00001"] },
				"extra/00002": { "requires": ["base/00002"] },{{(full ? " \"extra/full/00002\": { \"requires\": [\"base/00002\"] }," : string.Empty)}}
				"other/00001": { "requires": ["base/00002"] }
			}
			""");
		if (full)
		{
			Write(
				System.IO.Path.Combine("extra", "full"),
				2,
				string.Create(CultureInfo.InvariantCulture, $"-- IF base.get_version() < {fullGuard}\n") + First("extra") + "INSERT INTO extra.history VALUES (2);" + fullTail);
		}

		Write("base", 1, First("base"));
		Write("base", 2, "CREATE TABLE base.second (id INTEGER); INSERT INTO base.history VALUES (2);");
		Write("extra", 1, First("extra") + firstTail);
		Write("extra", 2, "INSERT INTO extra.history VALUES (2);" + repairTail);
		Write("other", 1, First("other"));
	}

	internal string Path => _folder.FullName;

	internal IScriptSource Source => new DirectoryScriptSource(Path);

	/// <inheritdoc />
	public void Dispose() => _folder.Delete(recursive: true);

	// Creates the schema with its version history, which is what the runner reads.
	private static string First(string schema) => $"""
		CREATE SCHEMA {schema};
		CREATE TABLE {schema}.history (version INTEGER NOT NULL);
		CREATE FUNCTION {schema}.get_version() RETURNS INTEGER LANGUAGE sql STABLE
			AS 'SELECT COALESCE(max(version), 0) FROM {schema}.history';
		INSERT INTO {schema}.history VALUES (1);
		""";

	private void Write(string schema, int number, string script)
	{
		Directory.CreateDirectory(System.IO.Path.Combine(Path, schema));
		File.WriteAllText(System.IO.Path.Combine(Path, schema, string.Create(CultureInfo.InvariantCulture, $"{number:D5}-step.pgsql")), script);
	}
}

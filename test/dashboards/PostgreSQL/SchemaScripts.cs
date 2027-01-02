// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.PostgreSQL;

/// <summary>Finds and runs the numbered schema scripts of this repository. Each PostgreSQL store test project holds a copy.</summary>
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Fixed text and this repository's scripts; nothing is user input.")]
internal static class SchemaScripts
{
	/// <summary>Reads the scripts of one schema, lowest number first.</summary>
	public static IReadOnlyList<string> Read(string schema)
	{
		string folder = Path.Combine(RepositoryRoot(), "database", "postgresql", schema);
		string[] scripts =
		[
			.. Directory.GetFiles(folder, "*.pgsql")
				.OrderBy(static path => int.Parse(Path.GetFileName(path).Split('-')[0], CultureInfo.InvariantCulture))
				.Select(File.ReadAllText),
		];

		return scripts.Length > 0 ? scripts : throw new InvalidOperationException($"No schema script in '{folder}'.");
	}

	/// <summary>Runs the scripts of each schema given, each script as one command and so in one transaction.</summary>
	public static async Task RunAsync(NpgsqlDataSource dataSource, params string[] schemas)
	{
		foreach (string script in schemas.SelectMany(Read))
		{
			await ExecuteAsync(dataSource, script).ConfigureAwait(false);
		}
	}

	public static async Task ExecuteAsync(NpgsqlDataSource dataSource, string sql)
	{
		NpgsqlCommand command = dataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}

	public static string RepositoryRoot()
	{
		for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, "dotnet-projects.slnx")))
			{
				return directory.FullName;
			}
		}

		throw new InvalidOperationException($"Could not locate 'dotnet-projects.slnx' in any ancestor of '{AppContext.BaseDirectory}'.");
	}
}

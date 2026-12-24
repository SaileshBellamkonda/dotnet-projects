// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive.PostgreSQL;

/// <summary>Finds and runs the numbered schema scripts of this repository. Each PostgreSQL store test project holds a copy.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Used by public test classes.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is this repo's own scripts and fixed literals; nothing is user input.")]
public static class SchemaScripts
{
	/// <summary>Lists the scripts of one schema, lowest number first.</summary>
	/// <param name="schema">The schema's folder name under <c>database/postgresql</c>.</param>
	/// <returns>The number and path of each script.</returns>
	public static IReadOnlyList<(int Number, string Path)> List(string schema)
	{
		string folder = Path.Combine(RepositoryRoot(), "database", "postgresql", schema);
		(int Number, string Path)[] scripts =
		[
			.. Directory.GetFiles(folder, "*.pgsql")
				.Select(static path => (Number: int.Parse(Path.GetFileName(path).Split('-')[0], CultureInfo.InvariantCulture), Path: path))
				.OrderBy(static script => script.Number),
		];

		return scripts.Length > 0 ? scripts : throw new InvalidOperationException($"No schema script in '{folder}'.");
	}

	/// <summary>Runs one script as one command, which PostgreSQL runs in one transaction.</summary>
	/// <param name="dataSource">The database.</param>
	/// <param name="script">The script's text.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the script has run.</returns>
	public static async Task RunAsync(NpgsqlDataSource dataSource, string script, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(dataSource);

		NpgsqlCommand command = dataSource.CreateCommand(script);
		await using (command.ConfigureAwait(false))
		{
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Installs the <c>core</c> and then the <c>nettiller</c> schema in an empty database.</summary>
	/// <param name="dataSource">The database.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the scripts have run.</returns>
	public static async Task InstallAsync(NpgsqlDataSource dataSource, CancellationToken cancellationToken = default)
	{
		foreach (string schema in (string[])["core", "nettiller"])
		{
			foreach ((int _, string path) in List(schema))
			{
				await RunAsync(dataSource, await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
			}
		}
	}

	private static string RepositoryRoot()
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


// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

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

	/// <summary>Runs the <c>core</c> scripts and the <c>logging</c> scripts up to a version.</summary>
	/// <param name="dataSource">An empty database.</param>
	/// <param name="loggingVersion">The number of the last <c>logging</c> script to run.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the scripts have run.</returns>
	public static async Task InstallLoggingAsync(NpgsqlDataSource dataSource, int loggingVersion = int.MaxValue, CancellationToken cancellationToken = default)
	{
		foreach ((int number, string path) in List("core").Concat(List("logging").Where(script => script.Number <= loggingVersion)))
		{
			await RunAsync(dataSource, await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Reads the throwaway script template, the shape a script after the baseline follows.</summary>
	/// <returns>The template text, tokens unreplaced.</returns>
	public static string ReadNextScriptTemplate()
		=> File.ReadAllText(Path.Combine(RepositoryRoot(), "test", "workflow", "Store", "PostgreSQL", "SchemaVersions", "next-script.pgsql"));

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

	/// <summary>Runs the files of a schema folder numbered at or above the schema's recorded version: all of them on a schema that records none.</summary>
	/// <param name="dataSource">The database.</param>
	/// <param name="schema">The schema's folder name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the scripts have run.</returns>
	public static async Task ReapplyAsync(NpgsqlDataSource dataSource, string schema, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(dataSource);

		int version = 0;
		NpgsqlCommand exists = dataSource.CreateCommand($"SELECT to_regprocedure('{schema}.get_version()') IS NOT NULL");
		await using (exists.ConfigureAwait(false))
		{
			if (await exists.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true)
			{
				NpgsqlCommand read = dataSource.CreateCommand($"SELECT {schema}.get_version()");
				await using (read.ConfigureAwait(false))
				{
					version = (int)(await read.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
				}
			}
		}

		foreach ((int number, string path) in List(schema))
		{
			if (number >= version)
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


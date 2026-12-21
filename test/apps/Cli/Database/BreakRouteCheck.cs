// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// The result of <see cref="BreakRouteCheck.RunAsync"/>.
/// </summary>
/// <param name="Checked">The number of declared breaks whose late route ran.</param>
/// <param name="Findings">One line for each thing that is wrong.</param>
/// <param name="Skipped">The number of declared breaks that cannot happen without the broken schema.</param>
internal sealed record BreakRoutes(int Checked, IReadOnlyList<string> Findings, int Skipped = 0);

/// <summary>
/// Checks for every declared break that the broken schema can still be added to a database that is past the break, and that it
/// then has the same objects as on the ordered route.
/// </summary>
internal static class BreakRouteCheck
{
	// The number of lines of each side that a finding quotes.
	private const int QUOTED_LINES = 3;

	/// <summary>
	/// Runs the check.
	/// </summary>
	/// <param name="source">The scripts and their declarations.</param>
	/// <param name="createDatabaseAsync">Creates an empty database and returns its connection string.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the number of breaks checked and the findings.</returns>
	/// <remarks>
	/// The ordered route runs every script on an empty database. The late route first runs the breaking script with only what
	/// it needs, and then everything with replay, which uses a full-install script when one is usable.
	/// </remarks>
	internal static async Task<BreakRoutes> RunAsync(
		IScriptSource source,
		Func<CancellationToken, Task<string>> createDatabaseAsync,
		CancellationToken cancellationToken)
	{
		Dictionary<string, (string[] Requires, string[] Breaks)> entries = Read(source);
		List<(string Breaker, string Repair)> breaks =
		[
			.. entries.OrderBy(static entry => entry.Key, StringComparer.Ordinal)
				.SelectMany(static entry => entry.Value.Breaks.Select(repair => (entry.Key, repair))),
		];
		if (breaks.Count == 0)
		{
			return new BreakRoutes(0, []);
		}

		string[] schemas = [.. entries.Keys.Select(SchemaOf).Distinct().Order(StringComparer.Ordinal)];
		string ordered = await createDatabaseAsync(cancellationToken).ConfigureAwait(false);
		if (await ApplyAsync(source, ordered, replay: false, cancellationToken).ConfigureAwait(false) is { } orderedFailure)
		{
			return new BreakRoutes(0, [$"the ordered route fails: {orderedFailure}"]);
		}

		IReadOnlyList<string> expected = await DescribeAsync(ordered, schemas, cancellationToken).ConfigureAwait(false);

		int checkedBreaks = 0;
		int skipped = 0;
		List<string> findings = [];
		foreach ((string breaker, string repair) in breaks)
		{
			string broken = SchemaOf(repair);
			HashSet<string> before = Before(entries, breaker, broken);
			if (before.Any(id => SchemaOf(id) == broken))
			{
				skipped++;
				continue;
			}

			checkedBreaks++;
			string name = $"{breaker} breaks {broken}";
			string late = await createDatabaseAsync(cancellationToken).ConfigureAwait(false);
			if (await ApplyAsync(new Part(source, entries, before), late, replay: false, cancellationToken).ConfigureAwait(false) is { } setUp)
			{
				findings.Add($"{name}: the database cannot be brought past the break: {setUp}");
			}
			else if (await ApplyAsync(source, late, replay: true, cancellationToken).ConfigureAwait(false) is { } failure)
			{
				findings.Add($"{name}: there is no route that adds the schema late: {failure}");
			}
			else
			{
				IReadOnlyList<string> actual = await DescribeAsync(late, schemas, cancellationToken).ConfigureAwait(false);
				if (!expected.SequenceEqual(actual, StringComparer.Ordinal))
				{
					findings.Add($"{name}: the catalog differs; only on the ordered route: [{Quote(expected.Except(actual))}]; "
						+ $"only on the late route: [{Quote(actual.Except(expected))}]");
				}
			}
		}

		return new BreakRoutes(checkedBreaks, findings, skipped);
	}

	// The catalog, and the version that each schema reports, which is data that the next deployment reads.
	private static async Task<IReadOnlyList<string>> DescribeAsync(string database, string[] schemas, CancellationToken cancellationToken)
	{
		List<string> lines = [.. await CatalogSnapshot.ReadAsync(database, cancellationToken).ConfigureAwait(false)];
		foreach (string schema in schemas)
		{
			object? exists = await Sql.RunAsync(database, $"SELECT to_regprocedure('{schema}.get_version()') IS NOT NULL", cancellationToken)
				.ConfigureAwait(false);
			object? version = exists is true
				? await Sql.RunAsync(database, $"SELECT {schema}.get_version()", cancellationToken).ConfigureAwait(false)
				: 0;
			lines.Add(string.Create(CultureInfo.InvariantCulture, $"version | {schema} | {version}"));
		}

		return lines;
	}

	private static string Quote(IEnumerable<string> lines) => string.Join("; ", lines.Take(QUOTED_LINES));

	// Returns why the scripts did not all run, or null when they did.
	private static async Task<string?> ApplyAsync(IScriptSource source, string database, bool replay, CancellationToken cancellationToken)
	{
		try
		{
			DeploymentRunner runner = new(source, database) { Replay = replay };
			DeploymentResult result = await runner.ApplyAsync([], cancellationToken).ConfigureAwait(false);

			return result.Failure is { } failure
				? $"{failure.Script.Path}: {failure.SqlState}: {failure.Message}"
				: result.Refusal;
		}
		catch (InvalidDataException exception)
		{
			return exception.Message;
		}
	}

	private static Dictionary<string, (string[] Requires, string[] Breaks)> Read(IScriptSource source)
	{
		using JsonDocument schemaFile = JsonDocument.Parse(source.ReadSchemaFile()!);

		return schemaFile.RootElement.EnumerateObject().ToDictionary(
			static entry => entry.Name,
			static entry => (List(entry.Value, "requires"), List(entry.Value, "breaks")),
			StringComparer.Ordinal);
	}

	private static string[] List(JsonElement entry, string name) =>
		entry.TryGetProperty(name, out JsonElement list) ? [.. list.EnumerateArray().Select(static item => item.GetString()!)] : [];

	private static string SchemaOf(string id) => id[..id.IndexOf('/', StringComparison.Ordinal)];

	// The scripts of a database that is just past a break: the breaking script, what it needs, and the repairs of the
	// schemas that are installed with them.
	private static HashSet<string> Before(Dictionary<string, (string[] Requires, string[] Breaks)> entries, string breaker, string broken)
	{
		HashSet<string> taken = new(StringComparer.Ordinal);
		Stack<string> open = new([breaker]);
		while (open.Count > 0)
		{
			while (open.TryPop(out string? id))
			{
				if (!taken.Add(id))
				{
					continue;
				}

				foreach (string needed in entries[id].Requires)
				{
					open.Push(needed);
				}

				int number = int.Parse(id.AsSpan(id.LastIndexOf('/') + 1), CultureInfo.InvariantCulture);
				if (number > 1)
				{
					open.Push(DatabaseScript.IdOf(SchemaOf(id), number - 1));
				}
			}

			foreach (string repair in taken.SelectMany(id => entries[id].Breaks).ToArray())
			{
				if (!taken.Contains(repair) && SchemaOf(repair) != broken && taken.Any(id => SchemaOf(id) == SchemaOf(repair)))
				{
					open.Push(repair);
				}
			}
		}

		return taken;
	}

	// The numbered scripts of a source up to a state, with only the declarations that concern them.
	private sealed class Part(IScriptSource source, Dictionary<string, (string[] Requires, string[] Breaks)> entries, HashSet<string> taken)
		: IScriptSource
	{
		public string? ReadSchemaFile() => JsonSerializer.Serialize(taken.ToDictionary(
			static id => id,
			id => new Dictionary<string, IEnumerable<string>>
			{
				["requires"] = entries[id].Requires,
				["breaks"] = entries[id].Breaks.Where(taken.Contains),
			}));

		public IReadOnlyList<string> ListScripts() =>
			[.. source.ListScripts().Where(path => taken.Contains(path[..(path.LastIndexOf('/') + 6)]))];

		public string ReadScript(string path) => source.ReadScript(path);
	}
}

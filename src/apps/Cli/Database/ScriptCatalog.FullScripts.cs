// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

// The checks of the full-install scripts.
internal sealed partial class ScriptCatalog
{
	private static void CheckFullEntry(DatabaseScript script, string[] requires, string[] breaks, Dictionary<string, DatabaseScript> files)
	{
		if (breaks.Length > 0)
		{
			throw new InvalidDataException($"{SCHEMA_FILE}: '{script.Id}' has '{BREAKS}'; a full-install script declares only '{REQUIRES}'.");
		}

		string? own = requires.FirstOrDefault(other => files[other].Schema == script.Schema);
		if (own is not null)
		{
			throw new InvalidDataException($"{SCHEMA_FILE}: '{script.Id}' requires '{own}' of its own schema, which the full-install script creates itself.");
		}
	}

	// A full-install script holds the schema as its repairs leave it, so what they follow has to run before it, and so has
	// everything that the scripts that it replaces take from other schemas.
	private static void CheckFullScripts(SortedDictionary<string, ScriptDeclaration> scripts)
	{
		foreach ((string id, ScriptDeclaration full) in scripts.Where(static item => item.Value.Script.Full))
		{
			string schema = full.Script.Schema;
			HashSet<string> required = new(StringComparer.Ordinal);
			Stack<string> open = new(full.Requires);
			while (open.TryPop(out string? next))
			{
				if (required.Add(next))
				{
					foreach (string needed in scripts[next].Requires)
					{
						open.Push(needed);
					}
				}
			}

			foreach ((string breaker, ScriptDeclaration declaration) in scripts)
			{
				bool covered = declaration.Repairs
					.Select(repair => scripts[repair].Script)
					.Any(repair => repair.Schema == schema && repair.Number <= full.Script.Number);
				if (covered && !required.Contains(breaker))
				{
					throw new InvalidDataException($"{SCHEMA_FILE}: the full-install script {id} does not require {breaker}, which breaks its schema.");
				}
			}

			foreach (ScriptDeclaration replaced in Replaced(scripts, full.Script))
			{
				string? missing = replaced.Requires.FirstOrDefault(other => scripts[other].Script.Schema != schema && !required.Contains(other));
				if (missing is not null)
				{
					throw new InvalidDataException(
						$"{SCHEMA_FILE}: the full-install script {id} does not require {missing}, which {replaced.Script.Id} requires.");
				}
			}

			CheckRunsFirst(scripts, full);
		}
	}

	private static IEnumerable<ScriptDeclaration> Replaced(SortedDictionary<string, ScriptDeclaration> scripts, DatabaseScript full) =>
		scripts.Values.Where(other => !other.Script.Full && other.Script.Schema == full.Schema && other.Script.Number <= full.Number);

	// Follows everything that can have to run before a full-install script, with full-install scripts standing in for the
	// scripts that they replace. Reaching the own schema of the script would be a cycle in some deployment. The walk takes
	// every replacement that exists, which can refuse more than the installed versions of one database could reach.
	private static void CheckRunsFirst(SortedDictionary<string, ScriptDeclaration> scripts, ScriptDeclaration full)
	{
		string schema = full.Script.Schema;
		ILookup<string, ScriptDeclaration> fulls = scripts.Values
			.Where(static other => other.Script.Full)
			.ToLookup(static other => other.Script.Schema, StringComparer.Ordinal);

		// The scripts of a broken schema below its first repair run before what breaks it. The own schema is left out,
		// because it is not broken while the full-install script creates it.
		IEnumerable<string> Before(IEnumerable<string> repairs) => repairs
			.Select(repair => scripts[repair].Script)
			.Where(repair => repair.Schema != schema)
			.GroupBy(static repair => repair.Schema, static repair => repair.Number, StringComparer.Ordinal)
			.SelectMany(static broken => Enumerable.Range(1, broken.Min() - 1).Select(number => DatabaseScript.IdOf(broken.Key, number)));

		IEnumerable<string> Waits(ScriptDeclaration declaration) => declaration.Requires.Concat(Before(declaration.Script.Full
			? Replaced(scripts, declaration.Script).SelectMany(static other => other.Repairs)
			: declaration.Repairs));

		HashSet<string> visited = new(StringComparer.Ordinal);
		Stack<string> open = new(Waits(full));
		while (open.TryPop(out string? next))
		{
			if (!visited.Add(next))
			{
				continue;
			}

			ScriptDeclaration declaration = scripts[next];
			if (declaration.Script.Schema == schema)
			{
				throw new InvalidDataException(
					$"{SCHEMA_FILE}: the full-install script {full.Script.Id} cannot run first: it waits for {next} of its own schema, which it creates itself.");
			}

			string? late = declaration.Repairs.FirstOrDefault(
				repair => scripts[repair].Script.Schema == schema && scripts[repair].Script.Number > full.Script.Number);
			if (late is not null)
			{
				throw new InvalidDataException(
					$"{SCHEMA_FILE}: the full-install script {full.Script.Id} cannot run first: it waits for {next}, which breaks its schema above "
					+ $"its version and so runs after it; {late} repairs it.");
			}

			IEnumerable<string> replacements = fulls[declaration.Script.Schema]
				.Where(other => other.Script.Number >= declaration.Script.Number)
				.SelectMany(Waits);
			foreach (string waiting in Waits(declaration).Concat(replacements))
			{
				open.Push(waiting);
			}
		}
	}
}

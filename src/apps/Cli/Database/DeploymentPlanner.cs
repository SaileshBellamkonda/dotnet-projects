// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Orders single scripts for a set of installed versions.
/// </summary>
/// <remarks>
/// <para>
/// The plan holds the pending scripts of the selected schemas and whatever they require. A script that breaks a schema adds
/// the repair script of that schema, with what the repair requires, when the schema is installed or in the plan. So does a
/// script that the database already has, when its schema is exactly one script short of the repair.
/// </para>
/// <para>
/// A script is ready when its requirements have run. Every script of a broken schema below the repair is also a requirement of
/// the breaking script. A ready script waits when another ready script belongs to a schema that depends on its schema; the
/// first one that does not wait runs, in ordinal order of the names, and the first ready one when all of them wait.
/// </para>
/// <para>
/// A schema that is not installed cannot be added once the database has a script that breaks it. With an empty selection the
/// plan leaves such a schema out and says so; it is refused when it is selected or when a planned script requires it.
/// </para>
/// </remarks>
internal static class DeploymentPlanner
{
	/// <summary>
	/// Plans a deployment. The result depends on the arguments only.
	/// </summary>
	/// <param name="catalog">The scripts and their declarations.</param>
	/// <param name="installed">The installed version of each schema; a schema that is absent is at 0.</param>
	/// <param name="schemas">The selected schemas; empty selects every schema.</param>
	/// <returns>
	/// The ordered groups with their notices and forced repairs, or a refusal when a planned script had to run before a
	/// breaking script that the database already has.
	/// </returns>
	/// <exception cref="ArgumentException">A selected schema has no script.</exception>
	/// <exception cref="InvalidDataException">The requirements of the pending scripts form a cycle.</exception>
	internal static DeploymentPlan Plan(ScriptCatalog catalog, IReadOnlyDictionary<string, int> installed, IReadOnlyCollection<string> schemas)
	{
		// Throws for an unknown schema.
		catalog.RequiredSchemas(schemas);

		Selection selection = new(catalog, installed);
		SortedDictionary<string, string> closed = schemas.Count == 0 ? selection.ClosedSchemas() : [];
		foreach (ScriptDeclaration declaration in catalog.Scripts.Values)
		{
			string schema = declaration.Script.Schema;
			if (schemas.Count == 0 ? !closed.ContainsKey(schema) : schemas.Contains(schema))
			{
				selection.Take(declaration.Script.Id);
			}
		}

		HashSet<string> selected = selection.Taken();
		selection.TakeRepairs();

		if (selection.Refusal() is { } refusal)
		{
			return new DeploymentPlan([], refusal);
		}

		return new DeploymentPlan(selection.Order())
		{
			// A closed schema that the plan holds was refused above.
			Notices =
			[
				.. catalog.Schemas
					.Where(schema => installed.GetValueOrDefault(schema) > catalog.LastNumber(schema))
					.Select(schema => NewerSchemaNotice(schema, installed[schema], catalog.LastNumber(schema))),
				.. closed.Select(static item =>
					$"the schema '{item.Key}' is left out: the database already has {item.Value}, which breaks it, so the schema cannot be added."),
			],
			Forced = schemas.Count == 0 ? FrozenSet<string>.Empty : selection.ForcedRepairs(selected, schemas),
		};
	}

	/// <summary>
	/// Says that a database has scripts of a schema that this tool does not know.
	/// </summary>
	/// <param name="schema">The schema.</param>
	/// <param name="installed">The installed version of the schema.</param>
	/// <param name="last">The number of the last script of the schema.</param>
	/// <returns>The notice.</returns>
	internal static string NewerSchemaNotice(string schema, int installed, int last) => string.Create(
		CultureInfo.InvariantCulture,
		$"the schema '{schema}' is at version {installed}, above the last script {last} that this tool has; a newer version of the tool has deployed it.");

	// The pending scripts that the plan holds.
	private sealed class Selection(ScriptCatalog catalog, IReadOnlyDictionary<string, int> installed)
	{
		private readonly SortedSet<string> _taken = new(StringComparer.Ordinal);

		private readonly HashSet<string> _run = new(StringComparer.Ordinal);

		// Adds a pending script and everything pending that it requires.
		internal void Take(string id)
		{
			if (IsPending(id) && _taken.Add(id))
			{
				foreach (string needed in catalog.Scripts[id].Requires)
				{
					Take(needed);
				}
			}
		}

		internal HashSet<string> Taken() => new(_taken, StringComparer.Ordinal);

		// The schemas that are not installed and have a script that had to run before an applied breaking script, each with
		// the first such breaking script.
		internal SortedDictionary<string, string> ClosedSchemas()
		{
			SortedDictionary<string, string> closed = new(StringComparer.Ordinal);
			foreach ((ScriptDeclaration breaker, ScriptDeclaration repair) in AppliedBreaks())
			{
				if (Version(repair.Script.Schema) == 0 && repair.Script.Number > 1)
				{
					closed.TryAdd(repair.Script.Schema, breaker.Script.Id);
				}
			}

			return closed;
		}

		// The repairs that are planned only because of a break, in a schema that was not selected.
		internal FrozenSet<string> ForcedRepairs(HashSet<string> selected, IReadOnlyCollection<string> schemas)
		{
			HashSet<string> repairs = new(catalog.Scripts.Values.SelectMany(static declaration => declaration.Repairs), StringComparer.Ordinal);

			return _taken
				.Where(id => !selected.Contains(id) && repairs.Contains(id) && !schemas.Contains(catalog.Scripts[id].Script.Schema))
				.ToFrozenSet(StringComparer.Ordinal);
		}

		internal void TakeRepairs()
		{
			// A breaking script that ran without its repair leaves the schema broken, so the repair is still owed.
			foreach (ScriptDeclaration repair in AppliedBreaks().Select(static item => item.Repair))
			{
				if (Version(repair.Script.Schema) > 0 && repair.Script.Number == Version(repair.Script.Schema) + 1)
				{
					Take(repair.Script.Id);
				}
			}

			// A repair can require another breaking script, so this repeats until nothing is added.
			int count;
			do
			{
				count = _taken.Count;
				foreach (ScriptDeclaration repair in _taken.ToArray().SelectMany(id => Repairs(id)).ToArray())
				{
					string schema = repair.Script.Schema;
					if (Version(schema) > 0 || _taken.Any(id => catalog.Scripts[id].Script.Schema == schema))
					{
						Take(repair.Script.Id);
					}
				}
			}
			while (_taken.Count > count);
		}

		// A planned script below the repair of an applied breaking script would have had to run before that script.
		internal string? Refusal()
		{
			foreach ((ScriptDeclaration breaker, ScriptDeclaration repair) in AppliedBreaks())
			{
				string schema = repair.Script.Schema;
				string? late = _taken.FirstOrDefault(
					id => catalog.Scripts[id].Script.Schema == schema && catalog.Scripts[id].Script.Number < repair.Script.Number);
				if (late is not null)
				{
					return $"{late} had to run before {breaker.Script.Id}, which the database already has: {breaker.Script.Id} breaks the schema "
						+ $"'{schema}', which {repair.Script.Id} repairs. The schema '{schema}' cannot be added to or brought up on this database.";
				}
			}

			return null;
		}

		internal List<IReadOnlyList<DatabaseScript>> Order()
		{
			List<IReadOnlyList<DatabaseScript>> groups = [];
			SortedSet<string> remaining = new(_taken, StringComparer.Ordinal);
			while (remaining.Count > 0)
			{
				string first = Next(remaining);
				List<DatabaseScript> group = [Run(first, remaining)];

				// The repairs of a breaking script, and what they still require, run in the same group.
				HashSet<string> owed = new(Repairs(first).Select(static repair => repair.Script.Id).Where(remaining.Contains), StringComparer.Ordinal);
				while (owed.Count > 0)
				{
					SortedSet<string> needed = new(StringComparer.Ordinal);
					foreach (string id in owed)
					{
						Collect(id, needed);
					}

					string next = Next(needed);
					group.Add(Run(next, remaining));
					owed.Remove(next);
					owed.UnionWith(Repairs(next).Select(static repair => repair.Script.Id).Where(remaining.Contains));
				}

				groups.Add(group);
			}

			return groups;
		}

		private DatabaseScript Run(string id, SortedSet<string> remaining)
		{
			remaining.Remove(id);
			_run.Add(id);

			return catalog.Scripts[id].Script;
		}

		// Adds a script that has not run and everything that it still waits for.
		private void Collect(string id, SortedSet<string> needed)
		{
			if (needed.Add(id))
			{
				foreach (string waiting in Waiting(id))
				{
					Collect(waiting, needed);
				}
			}
		}

		private string Next(SortedSet<string> candidates)
		{
			List<ScriptDeclaration> ready = [.. candidates.Where(id => !Waiting(id).Any()).Select(id => catalog.Scripts[id])];
			if (ready.Count == 0)
			{
				throw new InvalidDataException($"The requirements of these scripts form a cycle: {string.Join(", ", candidates)}.");
			}

			ScriptDeclaration chosen = ready.Find(
				candidate => !ready.Exists(other => other.Script.Schema != candidate.Script.Schema && catalog.DependsOn(other.Script.Schema, candidate.Script.Schema)))
				?? ready[0];

			return chosen.Script.Id;
		}

		// The planned scripts that must run before this one and have not. A requirement that is not planned is installed.
		private IEnumerable<string> Waiting(string id)
		{
			// The scripts of a broken schema below its repair run before the breaking script.
			IEnumerable<string> before = Repairs(id)
				.Where(repair => _taken.Contains(repair.Script.Id))
				.SelectMany(static repair => Enumerable.Range(1, repair.Script.Number - 1).Select(number => DatabaseScript.IdOf(repair.Script.Schema, number)));

			return catalog.Scripts[id].Requires.Concat(before).Where(needed => _taken.Contains(needed) && !_run.Contains(needed));
		}

		private IEnumerable<ScriptDeclaration> Repairs(string id) => catalog.Scripts[id].Repairs.Select(repair => catalog.Scripts[repair]);

		private IEnumerable<(ScriptDeclaration Breaker, ScriptDeclaration Repair)> AppliedBreaks() =>
			from breaker in catalog.Scripts.Values
			where !IsPending(breaker.Script.Id)
			from repair in Repairs(breaker.Script.Id)
			select (breaker, repair);

		private bool IsPending(string id) => catalog.Scripts[id].Script.Number > Version(catalog.Scripts[id].Script.Schema);

		private int Version(string schema) => installed.GetValueOrDefault(schema);
	}
}

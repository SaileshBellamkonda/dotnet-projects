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
/// A schema that is not installed cannot be added once the database has a script that breaks it, unless a full-install script
/// covers the break. With an empty selection the plan leaves such a schema out and says so; it is refused when it is selected
/// or when a planned script requires it.
/// </para>
/// <para>
/// A replay lifts that for the schemas the plan reaches. The pending scripts of each up to the repair of the last applied
/// break form one group with whatever they still need, and these groups come first.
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
	/// <param name="replay">Whether the old scripts of a schema that can no longer be added in order may run.</param>
	/// <returns>
	/// The ordered groups with their notices and forced repairs, or a refusal when a planned script had to run before a
	/// breaking script that the database already has.
	/// </returns>
	/// <exception cref="ArgumentException">A selected schema has no script.</exception>
	/// <exception cref="InvalidDataException">The requirements of the pending scripts form a cycle.</exception>
	internal static DeploymentPlan Plan(ScriptCatalog catalog, IReadOnlyDictionary<string, int> installed, IReadOnlyCollection<string> schemas, bool replay = false)
	{
		// Throws for an unknown schema.
		catalog.RequiredSchemas(schemas);

		Selection selection = new(catalog, installed);
		SortedDictionary<string, string> closed = schemas.Count == 0 && !replay ? selection.ClosedSchemas() : [];
		foreach (ScriptDeclaration declaration in selection.Scripts)
		{
			string schema = declaration.Script.Schema;
			if (schemas.Count == 0 ? !closed.ContainsKey(schema) : schemas.Contains(schema))
			{
				selection.Take(declaration.Script.Id);
			}
		}

		HashSet<string> selected = selection.Taken();
		selection.TakeRepairs();
		if (replay)
		{
			selection.TakeReplays();
		}

		// A replay takes every script that would be too late into its group.
		if (!replay && selection.Refusal() is { } refusal)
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
					$"the schema '{item.Key}' is left out: the database already has {item.Value}, which breaks it, so the schema cannot be added. "
						+ "--replay tries to run its old scripts now."),
			],
			Forced = schemas.Count == 0 ? FrozenSet<string>.Empty : selection.ForcedRepairs(selected, schemas),
			Replayed = selection.Replayed(),
			Installed = installed,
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
	private sealed class Selection
	{
		private readonly SortedSet<string> _taken = new(StringComparer.Ordinal);

		private readonly HashSet<string> _run = new(StringComparer.Ordinal);

		// The schemas that are replayed, each with the number of the repair that the replay goes up to.
		private readonly SortedDictionary<string, int> _replay = new(StringComparer.Ordinal);

		private readonly ScriptCatalog _catalog;

		private readonly IReadOnlyDictionary<string, int> _installed;

		// The full-install script that creates each schema which the ordinary scripts can no longer add.
		private readonly Dictionary<string, DatabaseScript> _full;

		// The declarations as they apply to this database.
		private readonly SortedDictionary<string, ScriptDeclaration> _scripts = new(StringComparer.Ordinal);

		internal Selection(ScriptCatalog catalog, IReadOnlyDictionary<string, int> installed)
		{
			_catalog = catalog;
			_installed = installed;
			_full = FullScripts();

			foreach ((string id, ScriptDeclaration declaration) in catalog.Scripts)
			{
				DatabaseScript script = declaration.Script;
				if (script.Full ? _full.GetValueOrDefault(script.Schema) != script : Replaced(id) != id)
				{
					continue;
				}

				// A full script breaks what the scripts that it stands for break. A schema that a full script creates is not
				// installed, so it has nothing to repair.
				IEnumerable<string> repairs = script.Full
					? catalog.Scripts.Values
						.Where(other => !other.Script.Full && other.Script.Schema == script.Schema && other.Script.Number <= script.Number)
						.SelectMany(static other => other.Repairs)
					: declaration.Repairs;
				_scripts.Add(id, new ScriptDeclaration(
					script,
					[.. declaration.Requires.Select(Replaced).Distinct()],
					[.. repairs.Where(repair => Replaced(repair) == repair)]));
			}
		}

		internal IEnumerable<ScriptDeclaration> Scripts => _scripts.Values;

		// Adds a pending script and everything pending that it requires.
		internal void Take(string id)
		{
			if (IsPending(id) && _taken.Add(id))
			{
				foreach (string needed in _scripts[id].Requires)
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
			HashSet<string> repairs = new(_scripts.Values.SelectMany(static declaration => declaration.Repairs), StringComparer.Ordinal);

			return _taken
				.Where(id => !selected.Contains(id) && repairs.Contains(id) && !schemas.Contains(_scripts[id].Script.Schema))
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
					if (Version(schema) > 0 || _taken.Any(id => _scripts[id].Script.Schema == schema))
					{
						Take(repair.Script.Id);
					}
				}
			}
			while (_taken.Count > count);
		}

		// A schema whose repair of an applied break is further away than its next script cannot be brought up in order. Each
		// such schema that the plan reaches is taken up to that repair, which can reach further schemas and repairs.
		internal void TakeReplays()
		{
			List<(string Schema, int Number)> behind =
			[
				.. AppliedBreaks()
					.Select(static item => item.Repair.Script)
					.Where(repair => repair.Number > Version(repair.Schema) + 1)
					.GroupBy(static repair => repair.Schema, StringComparer.Ordinal)
					.Select(static schema => (schema.Key, schema.Max(static repair => repair.Number))),
			];

			int count;
			do
			{
				count = _taken.Count;
				foreach ((string schema, int number) in behind)
				{
					if (_taken.Any(id => _scripts[id].Script.Schema == schema))
					{
						_replay[schema] = number;
						Take(DatabaseScript.IdOf(schema, number));
					}
				}

				TakeRepairs();
			}
			while (_taken.Count > count);
		}

		internal FrozenSet<string> Replayed() => _replay.Keys.SelectMany(ReplayOf).ToFrozenSet(StringComparer.Ordinal);

		// A planned script below the repair of an applied breaking script would have had to run before that script.
		internal string? Refusal()
		{
			foreach ((ScriptDeclaration breaker, ScriptDeclaration repair) in AppliedBreaks())
			{
				string schema = repair.Script.Schema;
				string? late = _taken.FirstOrDefault(
					id => _scripts[id].Script.Schema == schema && _scripts[id].Script.Number < repair.Script.Number);
				if (late is not null)
				{
					return $"{late} had to run before {breaker.Script.Id}, which the database already has: {breaker.Script.Id} breaks the schema "
						+ $"'{schema}', which {repair.Script.Id} repairs. The schema '{schema}' cannot be added to or brought up on this database "
						+ "in order. "
						+ (Version(schema) == 0
							? "A full-install script covers that, and --replay tries to run its old scripts now."
							: "--replay tries to run its old scripts now.");
				}
			}

			return null;
		}

		internal List<IReadOnlyList<DatabaseScript>> Order()
		{
			List<IReadOnlyList<DatabaseScript>> groups = [];
			SortedSet<string> remaining = new(_taken, StringComparer.Ordinal);

			// The replays run first, so that one which the server rejects leaves the database as it was.
			foreach (string schema in _replay.Keys)
			{
				HashSet<string> replayed = new(ReplayOf(schema).Where(remaining.Contains), StringComparer.Ordinal);
				if (replayed.Count > 0)
				{
					List<DatabaseScript> replay = [];
					Complete(replay, replayed, remaining);
					groups.Add(replay);
				}
			}

			while (remaining.Count > 0)
			{
				string first = Next(remaining);
				List<DatabaseScript> group = [Run(first, remaining)];

				// The repairs of a breaking script run in the same group.
				Complete(group, new(Repairs(first).Select(static repair => repair.Script.Id).Where(remaining.Contains), StringComparer.Ordinal), remaining);
				groups.Add(group);
			}

			return groups;
		}

		// Adds the owed scripts and what they still wait for to a group. A script that joins brings the repairs of what it
		// breaks, and the rest of the replay of its schema.
		private void Complete(List<DatabaseScript> group, HashSet<string> owed, SortedSet<string> remaining)
		{
			while (owed.Count > 0)
			{
				SortedSet<string> needed = new(StringComparer.Ordinal);
				foreach (string id in owed)
				{
					Collect(id, needed);
				}

				string next = Next(needed);
				DatabaseScript script = Run(next, remaining);
				group.Add(script);
				owed.Remove(next);
				owed.UnionWith(Repairs(next).Select(static repair => repair.Script.Id).Where(remaining.Contains));
				if (_replay.ContainsKey(script.Schema))
				{
					owed.UnionWith(ReplayOf(script.Schema).Where(remaining.Contains));
				}
			}
		}

		private IEnumerable<string> ReplayOf(string schema) =>
			_taken.Where(id => _scripts[id].Script.Schema == schema && _scripts[id].Script.Number <= _replay[schema]);

		private DatabaseScript Run(string id, SortedSet<string> remaining)
		{
			remaining.Remove(id);
			_run.Add(id);

			return _scripts[id].Script;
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
			List<ScriptDeclaration> ready = [.. candidates.Where(id => !Waiting(id).Any()).Select(id => _scripts[id])];
			if (ready.Count == 0)
			{
				throw new InvalidDataException($"The requirements of these scripts form a cycle: {string.Join(", ", candidates)}.");
			}

			ScriptDeclaration chosen = ready.Find(
				candidate => !ready.Exists(other => other.Script.Schema != candidate.Script.Schema && _catalog.DependsOn(other.Script.Schema, candidate.Script.Schema)))
				?? ready[0];

			return chosen.Script.Id;
		}

		// The planned scripts that must run before this one and have not. A requirement that is not planned is installed.
		private IEnumerable<string> Waiting(string id)
		{
			// The scripts of a broken schema below its first repair run before the breaking script. A full script can have
			// several repairs of one schema, and what lies between them runs after it.
			IEnumerable<string> before = Repairs(id)
				.Where(repair => _taken.Contains(repair.Script.Id))
				.GroupBy(static repair => repair.Script.Schema, static repair => repair.Script.Number, StringComparer.Ordinal)
				.SelectMany(schema => Enumerable.Range(1, schema.Min() - 1).Select(number => Replaced(DatabaseScript.IdOf(schema.Key, number))));

			return _scripts[id].Requires.Concat(before).Where(needed => _taken.Contains(needed) && !_run.Contains(needed));
		}

		private IEnumerable<ScriptDeclaration> Repairs(string id) => _scripts[id].Repairs.Select(repair => _scripts[repair]);

		private IEnumerable<(ScriptDeclaration Breaker, ScriptDeclaration Repair)> AppliedBreaks() =>
			from breaker in _scripts.Values
			where !IsPending(breaker.Script.Id)
			from repair in Repairs(breaker.Script.Id)
			select (breaker, repair);

		private bool IsPending(string id) => _catalog.Scripts[id].Script.Number > Version(_catalog.Scripts[id].Script.Schema);

		private int Version(string schema) => _installed.GetValueOrDefault(schema);

		// The script that stands for a script: the full script of its schema when that one covers it.
		private string Replaced(string id)
		{
			DatabaseScript script = _catalog.Scripts[id].Script;

			return !script.Full && _full.TryGetValue(script.Schema, out DatabaseScript? full) && script.Number <= full.Number ? full.Id : id;
		}

		// A schema that is not installed, and that an applied script has broken after its first version, is created by the
		// highest of its full scripts that covers every such break.
		private Dictionary<string, DatabaseScript> FullScripts()
		{
			Dictionary<string, int> broken = new(StringComparer.Ordinal);
			foreach (ScriptDeclaration breaker in _catalog.Scripts.Values.Where(declaration => !IsPending(declaration.Script.Id)))
			{
				foreach (DatabaseScript repair in breaker.Repairs.Select(id => _catalog.Scripts[id].Script))
				{
					if (Version(repair.Schema) == 0)
					{
						broken[repair.Schema] = Math.Max(repair.Number, broken.GetValueOrDefault(repair.Schema));
					}
				}
			}

			return _catalog.Scripts.Values
				.Select(static declaration => declaration.Script)
				.Where(script => script.Full && broken.TryGetValue(script.Schema, out int repair) && repair > 1 && script.Number >= repair)
				.GroupBy(static script => script.Schema, StringComparer.Ordinal)
				.ToDictionary(static schema => schema.Key, static schema => schema.MaxBy(static script => script.Number)!, StringComparer.Ordinal);
		}
	}
}

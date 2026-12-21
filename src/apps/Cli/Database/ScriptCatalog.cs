// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// The scripts and what the schema file declares about them.
/// </summary>
/// <remarks>
/// <para>
/// The schema file is an object with one entry for each script, named <c>schema/nnnnn</c>. An entry may have <c>requires</c>,
/// the scripts that must have run before it, and <c>breaks</c>, the repair scripts of the schemas that it breaks. A script
/// requires the previous one of its schema without saying so. A repair script belongs to another schema than the script
/// that breaks it, and requires that script.
/// </para>
/// <para>
/// A full-install script is named <c>schema/full/nnnnn</c>. It creates its schema at version <c>nnnnn</c>, from 2 to the last
/// number of the schema, and has only <c>requires</c>, which names numbered scripts of other schemas. It must require, directly
/// or through other scripts, every script that breaks its schema and is repaired at or below that version.
/// </para>
/// <para>
/// A schema depends on another one when one of its scripts requires a script of it.
/// </para>
/// </remarks>
internal sealed partial class ScriptCatalog
{
	/// <summary>
	/// The name of the file that declares the scripts.
	/// </summary>
	internal const string SCHEMA_FILE = "schemas.json";

	/// <summary>
	/// The number of scripts that a source may hold.
	/// </summary>
	internal const int MAXIMUM_SCRIPTS = 1000;

	/// <summary>
	/// The length of the longest schema file that is read, which leaves a kilobyte for each script.
	/// </summary>
	internal const int MAXIMUM_SCHEMA_FILE_LENGTH = 1024 * 1024;

	private const string REQUIRES = "requires";
	private const string BREAKS = "breaks";

	// Every schema with the schemas it depends on. Both are sorted, which makes every order independent of the source.
	private readonly SortedDictionary<string, SortedSet<string>> _dependencies = new(StringComparer.Ordinal);

	private readonly Dictionary<string, int> _lastNumbers = new(StringComparer.Ordinal);

	private ScriptCatalog(SortedDictionary<string, ScriptDeclaration> scripts)
	{
		Scripts = scripts;
		foreach (ScriptDeclaration declaration in scripts.Values)
		{
			string schema = declaration.Script.Schema;
			if (!_dependencies.TryGetValue(schema, out SortedSet<string>? needed))
			{
				needed = new SortedSet<string>(StringComparer.Ordinal);
				_dependencies.Add(schema, needed);
			}

			needed.UnionWith(declaration.Requires.Select(id => scripts[id].Script.Schema).Where(other => other != schema));
			_lastNumbers[schema] = Math.Max(declaration.Script.Number, _lastNumbers.GetValueOrDefault(schema));
		}
	}

	/// <summary>
	/// Gets the names of the schemas, in ordinal order.
	/// </summary>
	internal IReadOnlyCollection<string> Schemas => _dependencies.Keys;

	/// <summary>
	/// Gets the declaration of every script by its name, in ordinal order of the names.
	/// </summary>
	internal IReadOnlyDictionary<string, ScriptDeclaration> Scripts { get; }

	/// <summary>
	/// Reads and checks the schema file and the script names of a source.
	/// </summary>
	/// <param name="source">The source to read.</param>
	/// <returns>The catalog of the source.</returns>
	/// <exception cref="InvalidDataException">
	/// The schema file is missing or malformed; a script is not listed or an entry has no script; a script name is not of the
	/// form <c>nnnnn-slug.pgsql</c>; the numbers of a schema do not run from 1 without a gap or repeat; a repair script does
	/// not require the script that breaks its schema, or two repair one schema for the same script; a full-install script
	/// breaks a schema, is numbered outside its range, repeats a number, requires its own schema or lacks a breaking script; a
	/// declaration names a full-install script; or the requirements form a cycle.
	/// </exception>
	internal static ScriptCatalog Load(IScriptSource source)
	{
		IReadOnlyList<string> paths = source.ListScripts();
		if (paths.Count > MAXIMUM_SCRIPTS)
		{
			throw TooManyScripts();
		}

		SortedDictionary<string, (string[] Requires, string[] Breaks)> entries = ReadEntries(source);
		Dictionary<string, DatabaseScript> files = ReadScriptNames(paths);

		string? unlisted = files.Keys.Order(StringComparer.Ordinal).FirstOrDefault(id => !entries.ContainsKey(id));
		if (unlisted is not null)
		{
			throw new InvalidDataException($"The script '{files[unlisted].Path}' is not listed in {SCHEMA_FILE} as '{unlisted}'.");
		}

		SortedDictionary<string, ScriptDeclaration> scripts = new(StringComparer.Ordinal);
		foreach ((string id, (string[] requires, string[] breaks)) in entries)
		{
			if (!files.TryGetValue(id, out DatabaseScript? script))
			{
				throw new InvalidDataException($"{SCHEMA_FILE} lists '{id}', which has no script.");
			}

			string? unknown = requires.Concat(breaks).FirstOrDefault(other => !entries.ContainsKey(other));
			if (unknown is not null)
			{
				throw new InvalidDataException($"{SCHEMA_FILE}: '{id}' names '{unknown}', which is not listed.");
			}

			string? full = requires.Concat(breaks).FirstOrDefault(other => files[other].Full);
			if (full is not null)
			{
				throw new InvalidDataException($"{SCHEMA_FILE}: '{id}' names '{full}', a full-install script; name the numbered script of that version.");
			}

			if (script.Full)
			{
				CheckFullEntry(script, requires, breaks, files);
			}

			IEnumerable<string> needed = !script.Full && script.Number > 1
				? requires.Append(DatabaseScript.IdOf(script.Schema, script.Number - 1))
				: requires;
			scripts.Add(id, new ScriptDeclaration(script, [.. needed.Distinct().Order(StringComparer.Ordinal)], breaks));
		}

		CheckRepairs(scripts);
		CheckFullCoverage(scripts);
		ScriptCatalog catalog = new(scripts);

		// A fresh database takes every script and every requirement, so a cycle that any deployment could meet fails here.
		catalog.Plan(new Dictionary<string, int>(), []);

		return catalog;
	}

	/// <summary>
	/// Gets the number of the last script of a schema.
	/// </summary>
	/// <param name="schema">A schema of <see cref="Schemas"/>.</param>
	/// <returns>The number.</returns>
	internal int LastNumber(string schema) => _lastNumbers[schema];

	/// <summary>
	/// Says whether a script of one schema requires a script of another one.
	/// </summary>
	/// <param name="schema">A schema of <see cref="Schemas"/>.</param>
	/// <param name="other">The schema that may be depended on.</param>
	/// <returns><see langword="true"/> when <paramref name="schema"/> depends on <paramref name="other"/>.</returns>
	internal bool DependsOn(string schema, string other) => _dependencies[schema].Contains(other);

	/// <summary>
	/// Lists a selection of schemas and the schemas they depend on.
	/// </summary>
	/// <param name="schemas">The selected schemas; empty selects every schema.</param>
	/// <returns>The names, dependencies first and otherwise in ordinal order.</returns>
	/// <exception cref="ArgumentException">A selected schema has no script.</exception>
	internal IReadOnlyList<string> RequiredSchemas(IReadOnlyCollection<string> schemas)
	{
		foreach (string schema in schemas)
		{
			if (!_dependencies.ContainsKey(schema))
			{
				throw new ArgumentException($"There is no schema '{schema}'. The schemas are: {string.Join(", ", Schemas)}.", nameof(schemas));
			}
		}

		// Two schemas may depend on each other through different scripts, so a schema is visited once.
		HashSet<string> visited = new(StringComparer.Ordinal);
		List<string> order = [];
		IEnumerable<string> selected = schemas.Count == 0 ? _dependencies.Keys : schemas.Order(StringComparer.Ordinal);
		foreach (string schema in selected)
		{
			Visit(schema, visited, order);
		}

		return order;
	}

	/// <summary>
	/// Plans a deployment; see <see cref="DeploymentPlanner.Plan"/>.
	/// </summary>
	/// <param name="installed">The installed version of each schema; a schema that is absent is at 0.</param>
	/// <param name="schemas">The selected schemas; empty selects every schema.</param>
	/// <param name="replay">Whether the old scripts of a schema that can no longer be added in order may run.</param>
	/// <returns>The plan.</returns>
	/// <exception cref="ArgumentException">A selected schema has no script.</exception>
	internal DeploymentPlan Plan(IReadOnlyDictionary<string, int> installed, IReadOnlyCollection<string> schemas, bool replay = false) =>
		DeploymentPlanner.Plan(this, installed, schemas, replay);

	private static SortedDictionary<string, (string[] Requires, string[] Breaks)> ReadEntries(IScriptSource source)
	{
		string text = source.ReadSchemaFile() ?? throw new InvalidDataException($"There is no {SCHEMA_FILE} beside the schema folders.");
		SortedDictionary<string, (string[] Requires, string[] Breaks)> entries = new(StringComparer.Ordinal);

		if (text.Length > MAXIMUM_SCHEMA_FILE_LENGTH)
		{
			throw SchemaFileTooLarge();
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(text);
			if (document.RootElement.ValueKind != JsonValueKind.Object)
			{
				throw new InvalidDataException($"{SCHEMA_FILE} must be an object with one entry for each script.");
			}

			foreach (JsonProperty entry in document.RootElement.EnumerateObject())
			{
				// The schema part goes into SQL as an identifier, so only plain lower case names are accepted.
				if (!ScriptIdPattern().IsMatch(entry.Name))
				{
					throw new InvalidDataException(
						$"{SCHEMA_FILE} has the entry '{entry.Name}': name a script schema/nnnnn or schema/full/nnnnn, the schema in lower case letters, digits and '_'.");
				}

				if (entries.Count == MAXIMUM_SCRIPTS)
				{
					throw TooManyScripts();
				}

				if (!entries.TryAdd(entry.Name, ReadEntry(entry)))
				{
					throw new InvalidDataException($"{SCHEMA_FILE} lists '{entry.Name}' twice.");
				}
			}
		}
		catch (JsonException exception)
		{
			throw new InvalidDataException($"{SCHEMA_FILE} is not valid JSON: {exception.Message}", exception);
		}

		return entries.Count > 0 ? entries : throw new InvalidDataException($"{SCHEMA_FILE} lists no script.");
	}

	/// <summary>
	/// Forms the error of a schema file above <see cref="MAXIMUM_SCHEMA_FILE_LENGTH"/>.
	/// </summary>
	/// <returns>The exception.</returns>
	internal static InvalidDataException SchemaFileTooLarge() =>
		new(string.Create(CultureInfo.InvariantCulture, $"{SCHEMA_FILE} is larger than {MAXIMUM_SCHEMA_FILE_LENGTH} bytes."));

	private static InvalidDataException TooManyScripts() =>
		new(string.Create(CultureInfo.InvariantCulture, $"There are more than {MAXIMUM_SCRIPTS} scripts."));

	private static (string[] Requires, string[] Breaks) ReadEntry(JsonProperty entry)
	{
		if (entry.Value.ValueKind != JsonValueKind.Object)
		{
			throw new InvalidDataException($"{SCHEMA_FILE} must give '{entry.Name}' an object.");
		}

		Dictionary<string, string[]> lists = new(StringComparer.Ordinal);
		foreach (JsonProperty list in entry.Value.EnumerateObject())
		{
			// A misspelled property would otherwise drop a requirement without a word.
			if (list.Name is not (REQUIRES or BREAKS))
			{
				throw new InvalidDataException($"{SCHEMA_FILE}: '{entry.Name}' has '{list.Name}'; only '{REQUIRES}' and '{BREAKS}' are known.");
			}

			if (list.Value.ValueKind != JsonValueKind.Array || list.Value.EnumerateArray().Any(static item => item.ValueKind != JsonValueKind.String))
			{
				throw new InvalidDataException($"{SCHEMA_FILE} must give '{list.Name}' of '{entry.Name}' an array of script names.");
			}

			if (!lists.TryAdd(list.Name, [.. list.Value.EnumerateArray().Select(static item => item.GetString()!).Distinct().Order(StringComparer.Ordinal)]))
			{
				throw new InvalidDataException($"{SCHEMA_FILE}: '{entry.Name}' has '{list.Name}' twice.");
			}
		}

		return (lists.GetValueOrDefault(REQUIRES, []), lists.GetValueOrDefault(BREAKS, []));
	}

	private static Dictionary<string, DatabaseScript> ReadScriptNames(IReadOnlyList<string> paths)
	{
		Dictionary<string, DatabaseScript> scripts = new(StringComparer.Ordinal);
		foreach (string path in paths.Order(StringComparer.Ordinal))
		{
			string[] parts = path.Split('/');
			bool full = parts.Length == 3 && parts[1] == DatabaseScript.FULL_FOLDER;
			Match match = ScriptNamePattern().Match(parts.Length == 2 || full ? parts[^1] : string.Empty);
			int number = match.Success ? int.Parse(match.Groups["number"].ValueSpan, CultureInfo.InvariantCulture) : 0;
			if (number == 0)
			{
				throw new InvalidDataException($"The script '{path}' is not named nnnnn-slug.pgsql with a number from 00001.");
			}

			DatabaseScript script = new(parts[0], number, path) { Full = full };
			if (!scripts.TryAdd(script.Id, script))
			{
				throw new InvalidDataException($"Schema '{script.Schema}' has two {(full ? "full-install " : string.Empty)}scripts with the number {number:D5}.");
			}
		}

		Dictionary<string, int> lastNumbers = new(StringComparer.Ordinal);
		foreach (IGrouping<string, DatabaseScript> schema in scripts.Values.Where(static script => !script.Full).GroupBy(static script => script.Schema, StringComparer.Ordinal))
		{
			HashSet<int> numbers = [.. schema.Select(static script => script.Number)];
			int missing = Enumerable.Range(1, numbers.Max()).FirstOrDefault(number => !numbers.Contains(number));
			if (missing != 0)
			{
				throw new InvalidDataException($"Schema '{schema.Key}' has no script {missing:D5}, but a later one exists.");
			}

			lastNumbers.Add(schema.Key, numbers.Max());
		}

		foreach (DatabaseScript script in scripts.Values.Where(static script => script.Full))
		{
			if (!lastNumbers.TryGetValue(script.Schema, out int last))
			{
				throw new InvalidDataException($"The full-install script '{script.Path}' is of the schema '{script.Schema}', which has no numbered script.");
			}

			if (script.Number < 2 || script.Number > last)
			{
				throw new InvalidDataException(string.Create(
					CultureInfo.InvariantCulture,
					$"The full-install script '{script.Path}' must have a number from 2 to {last}, the last numbered script of its schema."));
			}
		}

		return scripts;
	}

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

	// A full-install script holds the schema as its repairs leave it, so what they follow has to run before it.
	private static void CheckFullCoverage(SortedDictionary<string, ScriptDeclaration> scripts)
	{
		foreach ((string id, ScriptDeclaration full) in scripts.Where(static item => item.Value.Script.Full))
		{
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
					.Any(repair => repair.Schema == full.Script.Schema && repair.Number <= full.Script.Number);
				if (covered && !required.Contains(breaker))
				{
					throw new InvalidDataException($"{SCHEMA_FILE}: the full-install script {id} does not require {breaker}, which breaks its schema.");
				}
			}
		}
	}

	private static void CheckRepairs(SortedDictionary<string, ScriptDeclaration> scripts)
	{
		foreach ((string id, ScriptDeclaration declaration) in scripts)
		{
			HashSet<string> broken = new(StringComparer.Ordinal);
			foreach (string repairId in declaration.Repairs)
			{
				ScriptDeclaration repair = scripts[repairId];
				if (repair.Script.Schema == declaration.Script.Schema)
				{
					throw new InvalidDataException($"{SCHEMA_FILE}: '{id}' breaks '{repairId}' of its own schema; 'breaks' names scripts of other schemas.");
				}

				if (!repair.Requires.Contains(id, StringComparer.Ordinal))
				{
					throw new InvalidDataException($"{SCHEMA_FILE}: the repair script {repairId} does not require {id}, which breaks its schema.");
				}

				if (!broken.Add(repair.Script.Schema))
				{
					throw new InvalidDataException($"{SCHEMA_FILE}: '{id}' has two repair scripts of the schema '{repair.Script.Schema}'.");
				}
			}
		}
	}

	[GeneratedRegex("^[a-z][a-z0-9_]*(/full)?/[0-9]{5}\\z", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ScriptIdPattern();

	[GeneratedRegex("^(?<number>[0-9]{5})-[a-z0-9][a-z0-9_-]*\\.pgsql\\z", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ScriptNamePattern();

	private void Visit(string schema, HashSet<string> visited, List<string> order)
	{
		if (!visited.Add(schema))
		{
			return;
		}

		foreach (string needed in _dependencies[schema])
		{
			Visit(needed, visited, order);
		}

		order.Add(schema);
	}
}

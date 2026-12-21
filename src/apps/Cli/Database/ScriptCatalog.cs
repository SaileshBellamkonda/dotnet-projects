// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// The schemas, their dependencies and their scripts, checked and ready to be ordered.
/// </summary>
/// <remarks>
/// The order is topological: a schema runs after every schema it depends on, and each schema runs all its scripts in number
/// order before the next one starts. Schemas that the dependencies do not order run in ordinal name order.
/// </remarks>
internal sealed partial class ScriptCatalog
{
	/// <summary>
	/// The name of the file that lists the schemas and their dependencies.
	/// </summary>
	internal const string SCHEMA_FILE = "schemas.json";

	// Each schema name with the names it depends on. Both are sorted, which makes the order independent of the source.
	private readonly SortedDictionary<string, string[]> _dependencies;

	private readonly ILookup<string, DatabaseScript> _scripts;

	private ScriptCatalog(SortedDictionary<string, string[]> dependencies, IEnumerable<DatabaseScript> scripts)
	{
		_dependencies = dependencies;
		_scripts = scripts.OrderBy(static script => script.Number).ToLookup(static script => script.Schema, StringComparer.Ordinal);
	}

	/// <summary>
	/// Gets the names of the schemas, in ordinal order.
	/// </summary>
	internal IReadOnlyCollection<string> Schemas => _dependencies.Keys;

	/// <summary>
	/// Reads and checks the schema file and the script names of a source.
	/// </summary>
	/// <param name="source">The source to read.</param>
	/// <returns>The catalog of the source.</returns>
	/// <exception cref="InvalidDataException">
	/// The schema file is missing or malformed, the dependencies name an unlisted schema or form a cycle, a script folder is
	/// not listed, a listed schema has no script, a script name is not of the form <c>nnnnn-slug.pgsql</c>, or the numbers of
	/// a schema do not run from 1 without a gap or repeat.
	/// </exception>
	internal static ScriptCatalog Load(IScriptSource source)
	{
		IReadOnlyList<string> paths = source.ListScripts();
		SortedDictionary<string, string[]> dependencies = ReadDependencies(source);
		ScriptCatalog catalog = new(dependencies, paths.Order(StringComparer.Ordinal).Select(path => Parse(path, dependencies)));

		foreach (string schema in dependencies.Keys)
		{
			CheckNumbers(schema, catalog._scripts[schema]);
		}

		// Walks every schema, so a cycle fails here even when no selection reaches it.
		catalog.Order([]);

		return catalog;
	}

	/// <summary>
	/// Lists the scripts of a selection of schemas and of the schemas they depend on, in the order they run.
	/// </summary>
	/// <param name="schemas">The selected schemas; empty selects every schema.</param>
	/// <returns>The scripts, dependencies first and each schema in number order.</returns>
	/// <exception cref="ArgumentException">A selected schema is not listed in the schema file.</exception>
	internal IReadOnlyList<DatabaseScript> Order(IReadOnlyCollection<string> schemas)
	{
		foreach (string schema in schemas)
		{
			if (!_dependencies.ContainsKey(schema))
			{
				throw new ArgumentException($"There is no schema '{schema}'. The schemas are: {string.Join(", ", _dependencies.Keys)}.", nameof(schemas));
			}
		}

		IEnumerable<string> selected = schemas.Count == 0 ? _dependencies.Keys : schemas.Order(StringComparer.Ordinal);
		List<string> order = [];
		foreach (string schema in selected)
		{
			Visit(schema, [], order);
		}

		return [.. order.SelectMany(schema => _scripts[schema])];
	}

	private static SortedDictionary<string, string[]> ReadDependencies(IScriptSource source)
	{
		string text = source.ReadSchemaFile() ?? throw new InvalidDataException($"There is no {SCHEMA_FILE} beside the schema folders.");
		SortedDictionary<string, string[]> dependencies = new(StringComparer.Ordinal);

		try
		{
			using JsonDocument document = JsonDocument.Parse(text);
			if (document.RootElement.ValueKind != JsonValueKind.Object)
			{
				throw new InvalidDataException($"{SCHEMA_FILE} must be an object that maps each schema to the array of the schemas it depends on.");
			}

			foreach (JsonProperty schema in document.RootElement.EnumerateObject())
			{
				// The name goes into SQL as an identifier, so only plain lower case names are accepted.
				if (!SchemaNamePattern().IsMatch(schema.Name))
				{
					throw new InvalidDataException($"{SCHEMA_FILE} has the schema name '{schema.Name}': use lower case letters, digits and '_', starting with a letter.");
				}

				if (schema.Value.ValueKind != JsonValueKind.Array || schema.Value.EnumerateArray().Any(static item => item.ValueKind != JsonValueKind.String))
				{
					throw new InvalidDataException($"{SCHEMA_FILE} must give schema '{schema.Name}' an array of schema names.");
				}

				string[] needed = [.. schema.Value.EnumerateArray().Select(static item => item.GetString()!).Order(StringComparer.Ordinal)];
				if (!dependencies.TryAdd(schema.Name, needed))
				{
					throw new InvalidDataException($"{SCHEMA_FILE} lists schema '{schema.Name}' twice.");
				}
			}
		}
		catch (JsonException exception)
		{
			throw new InvalidDataException($"{SCHEMA_FILE} is not valid JSON: {exception.Message}", exception);
		}

		foreach ((string schema, string[] needed) in dependencies)
		{
			string? unknown = Array.Find(needed, name => !dependencies.ContainsKey(name));
			if (unknown is not null)
			{
				throw new InvalidDataException($"{SCHEMA_FILE}: schema '{schema}' depends on '{unknown}', which is not listed.");
			}
		}

		return dependencies;
	}

	private static DatabaseScript Parse(string path, SortedDictionary<string, string[]> dependencies)
	{
		string schema = path[..path.IndexOf('/', StringComparison.Ordinal)];
		if (!dependencies.ContainsKey(schema))
		{
			throw new InvalidDataException($"The folder '{schema}' holds scripts but {SCHEMA_FILE} does not list it.");
		}

		Match match = ScriptNamePattern().Match(path[(schema.Length + 1)..]);
		int number = match.Success ? int.Parse(match.Groups["number"].ValueSpan, CultureInfo.InvariantCulture) : 0;

		return number > 0
			? new DatabaseScript(schema, number, path)
			: throw new InvalidDataException($"The script '{path}' is not named nnnnn-slug.pgsql with a number from 00001.");
	}

	private static void CheckNumbers(string schema, IEnumerable<DatabaseScript> scripts)
	{
		int expected = 1;
		foreach (DatabaseScript script in scripts)
		{
			if (script.Number < expected)
			{
				throw new InvalidDataException($"Schema '{schema}' has two scripts with the number {script.Number:D5}.");
			}

			if (script.Number > expected)
			{
				throw new InvalidDataException($"Schema '{schema}' has no script {expected:D5}, but a later one exists.");
			}

			expected++;
		}

		if (expected == 1)
		{
			throw new InvalidDataException($"{SCHEMA_FILE} lists schema '{schema}', which has no script.");
		}
	}

	[GeneratedRegex("^[a-z][a-z0-9_]*\\z", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex SchemaNamePattern();

	[GeneratedRegex("^(?<number>[0-9]{5})-[a-z0-9][a-z0-9_-]*\\.pgsql\\z", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex ScriptNamePattern();

	// Depth first: a schema is added after its dependencies. The path holds the schemas being visited, to report a cycle.
	private void Visit(string schema, List<string> path, List<string> order)
	{
		if (order.Contains(schema, StringComparer.Ordinal))
		{
			return;
		}

		if (path.Contains(schema, StringComparer.Ordinal))
		{
			string cycle = string.Join(" -> ", path.SkipWhile(name => !string.Equals(name, schema, StringComparison.Ordinal)).Append(schema));

			throw new InvalidDataException($"The schema dependencies form a cycle: {cycle}.");
		}

		path.Add(schema);
		foreach (string needed in _dependencies[schema])
		{
			Visit(needed, path, order);
		}

		path.RemoveAt(path.Count - 1);
		order.Add(schema);
	}
}

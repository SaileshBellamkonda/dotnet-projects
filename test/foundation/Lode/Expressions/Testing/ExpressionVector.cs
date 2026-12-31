// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

namespace GoldBull.Lode.Expressions.Testing;

/// <summary>
/// One vector of the conformance corpus at the level of expressions.
/// </summary>
/// <param name="Name">The name that the files share.</param>
/// <param name="Description">The content of the <c>case.json</c> file.</param>
internal sealed record ExpressionVector(string Name, JsonElement Description)
{
	private static readonly string _folder = Path.Combine(AppContext.BaseDirectory, "corpus");

	/// <summary>Gets the input.</summary>
	/// <value>The exact bytes of the input file.</value>
	public byte[] Input => File.ReadAllBytes(Path.Combine(_folder, Name + ".input.lode"));

	/// <summary>Gets the expected data.</summary>
	/// <value><see langword="null"/> for a vector that fails.</value>
	public string? Expected
	{
		get
		{
			string path = Path.Combine(_folder, Name + ".expected.lode");
			return File.Exists(path) ? File.ReadAllText(path) : null;
		}
	}

	/// <summary>Loads the names of the vectors of the level.</summary>
	/// <returns>The names, in order.</returns>
	public static IReadOnlyList<string> Names()
		=> [.. Directory.GetFiles(_folder, "*.case.json")
			.Select(path => Path.GetFileName(path)[..^".case.json".Length])
			.Order(StringComparer.Ordinal)
			.Where(name => Load(name).Description.GetProperty("level").GetString() == "expressions")];

	/// <summary>Loads a vector.</summary>
	/// <param name="name">The name of the vector.</param>
	/// <returns>The vector.</returns>
	public static ExpressionVector Load(string name)
	{
		using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(_folder, name + ".case.json")));
		return new ExpressionVector(name, document.RootElement.Clone());
	}

	/// <summary>Gets the diagnostics that the vector lists.</summary>
	/// <returns>Code, line, column and source of each, in order.</returns>
	public IReadOnlyList<(string Code, int Line, int Column, string? Source)> Diagnostics()
		=> Description.TryGetProperty("diagnostics", out JsonElement list)
			? [.. list.EnumerateArray().Select(d => (
				d.GetProperty("code").GetString() ?? string.Empty,
				d.GetProperty("line").GetInt32(),
				d.GetProperty("column").GetInt32(),
				d.TryGetProperty("source", out JsonElement source) ? source.GetString() : null))]
			: [];

	/// <summary>Creates the options of the vector, with its resolver and functions.</summary>
	/// <returns>The options.</returns>
	/// <exception cref="InvalidOperationException">Thrown when an option is one that the tests do not know.</exception>
	public LodeEvaluationOptions Options()
		=> new()
		{
			Limits = Limits(),
			ImportResolver = Resolver(),
			HostFunctions = Functions(),
		};

	private LodeLimits Limits()
	{
		Dictionary<string, JsonElement> options = Description.TryGetProperty("options", out JsonElement set)
			? set.EnumerateObject().ToDictionary(option => option.Name, option => option.Value, StringComparer.Ordinal)
			: [];
		LodeLimits defaults = new();
		HashSet<string> used = new(StringComparer.Ordinal);
		long Number(string name, long value)
			=> used.Add(name) && options.TryGetValue(name, out JsonElement given) ? given.GetInt64() : value;
		TimeSpan Time(string name, TimeSpan value)
			=> used.Add(name) && options.TryGetValue(name, out JsonElement given)
				? TimeSpan.Parse(given.GetString() ?? string.Empty, CultureInfo.InvariantCulture)
				: value;

		LodeLimits limits = new()
		{
			MaxTotalBytes = Number("MaxTotalBytes", defaults.MaxTotalBytes),
			MaxEvaluationDepth = (int)Number("MaxEvaluationDepth", defaults.MaxEvaluationDepth),
			MaxExpressionOperators = (int)Number("MaxExpressionOperators", defaults.MaxExpressionOperators),
			MaxExpressionSteps = Number("MaxExpressionSteps", defaults.MaxExpressionSteps),
			MaxComputedBytes = Number("MaxComputedBytes", defaults.MaxComputedBytes),
			MaxPatternBytes = (int)Number("MaxPatternBytes", defaults.MaxPatternBytes),
			MaxPatternSize = (int)Number("MaxPatternSize", defaults.MaxPatternSize),
			MaxPatterns = (int)Number("MaxPatterns", defaults.MaxPatterns),
			MaxImports = (int)Number("MaxImports", defaults.MaxImports),
			MaxImportDepth = (int)Number("MaxImportDepth", defaults.MaxImportDepth),
			ResolveTimeout = Time("ResolveTimeout", defaults.ResolveTimeout),
			HostTimeout = Time("HostTimeout", defaults.HostTimeout),
		};
		string[] unknown = [.. options.Keys.Where(name => !used.Contains(name))];
		return unknown.Length == 0 ? limits : throw new InvalidOperationException("Unknown option in " + Name + ".");
	}

	private FakeImportResolver? Resolver()
	{
		if (!Description.TryGetProperty("imports", out JsonElement imports))
		{
			return null;
		}

		// A reference without a file is one whose resolver never answers.
		bool waits = imports.EnumerateObject().Any(entry => entry.Value.ValueKind == JsonValueKind.Null);
		FakeImportResolver resolver = new() { Waits = waits };
		foreach (JsonProperty entry in imports.EnumerateObject())
		{
			string? file = entry.Value.GetString();
			resolver.Documents.Add(entry.Name, file is null ? null : File.ReadAllText(Path.Combine(_folder, file), Encoding.UTF8));
		}

		return resolver;
	}

	private LodeHostFunctions? Functions()
	{
		if (!Description.TryGetProperty("hostFunctions", out JsonElement functions))
		{
			return null;
		}

		LodeHostFunctions registry = new();
		foreach (JsonProperty function in functions.EnumerateObject())
		{
			registry.Register(function.Name, Behaviour(function.Value.Clone()));
		}

		return registry;
	}

	private static LodeHostFunction Behaviour(JsonElement behaviour)
		=> async (arguments, cancellationToken) =>
		{
			if (behaviour.TryGetProperty("waits", out _))
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
			}

			if (behaviour.TryGetProperty("fails", out _))
			{
				throw new InvalidOperationException("The function fails.");
			}

			JsonElement returns = behaviour.TryGetProperty("returns", out JsonElement value)
				? value
				: behaviour.GetProperty("byArgument").GetProperty(((LodeString)arguments[0]).Value);

			// A document is a map or a value of its own, so the value is read as the only entry of one.
			return ((LodeMap)Evaluation.Data("v: " + returns.GetString())).Entries[0].Value;
		};
}

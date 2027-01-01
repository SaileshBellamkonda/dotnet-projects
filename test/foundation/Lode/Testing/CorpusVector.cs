// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Lode.Testing;

/// <summary>
/// One vector of the conformance corpus, read from its files beside the test assembly.
/// </summary>
/// <param name="Name">The name that the files share.</param>
/// <param name="Description">The content of the <c>case.json</c> file.</param>
internal sealed record CorpusVector(string Name, JsonElement Description)
{
	// Members of a description that need a part of the library that the reader alone does not have.
	private static readonly string[] _setup =
		["schema", "type", "validate", "schemas", "imports", "hostFunctions"];

	/// <summary>Gets the folder of the corpus.</summary>
	/// <value>The copy beside the test assembly.</value>
	public static string Folder { get; } = Path.Combine(AppContext.BaseDirectory, "corpus");

	/// <summary>Gets why the reader cannot run the vector.</summary>
	/// <value>The level, the profile or the setup member it needs, or <see langword="null"/> for a vector that runs.</value>
	public string? SkipReason
	{
		get
		{
			string level = Description.GetProperty("level").GetString() ?? string.Empty;
			if (level != "core")
			{
				return "level " + level;
			}

			if (Description.TryGetProperty("profile", out JsonElement profile) && profile.GetString() == "full")
			{
				return "full profile";
			}

			string? member = _setup.FirstOrDefault(name => Description.TryGetProperty(name, out _));
			return member is null ? null : "needs " + member;
		}
	}

	/// <summary>Gets a value indicating whether the input is bound to a program type with registered tags.</summary>
	/// <value><see langword="true"/> for a description with a <c>registry</c>.</value>
	public bool Binds => Description.TryGetProperty("registry", out _);

	/// <summary>Gets a value indicating whether the input is JSON that is converted to Lode.</summary>
	/// <value><see langword="true"/> for an input file of JSON.</value>
	public bool FromJson => File.Exists(Path.Combine(Folder, Name + ".input.json"));

	/// <summary>Gets a value indicating whether the Lode input is converted to JSON.</summary>
	/// <value><see langword="true"/> for an expected file of JSON or a description that says so.</value>
	public bool ToJson => File.Exists(ExpectedJsonPath) || Description.TryGetProperty("convert", out _);

	/// <summary>Gets the file of the expected JSON.</summary>
	/// <value>The path, which need not exist.</value>
	public string ExpectedJsonPath => Path.Combine(Folder, Name + ".expected.json");

	/// <summary>Gets the input.</summary>
	/// <value>The exact bytes of the input file.</value>
	public byte[] Input => File.ReadAllBytes(Path.Combine(Folder, Name + (FromJson ? ".input.json" : ".input.lode")));

	/// <summary>Gets the file of the expected data.</summary>
	/// <value>The path, which need not exist.</value>
	public string ExpectedPath => Path.Combine(Folder, Name + ".expected.lode");

	/// <summary>Loads a vector.</summary>
	/// <param name="name">The name of the vector.</param>
	/// <returns>The vector.</returns>
	public static CorpusVector Load(string name)
	{
		using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Folder, name + ".case.json")));
		return new CorpusVector(name, document.RootElement.Clone());
	}

	/// <summary>Loads every vector, by name.</summary>
	/// <returns>The vectors.</returns>
	public static IReadOnlyList<CorpusVector> All()
		=> [.. Directory.GetFiles(Folder, "*.case.json")
			.Select(path => Path.GetFileName(path)[..^".case.json".Length])
			.Order(StringComparer.Ordinal)
			.Select(Load)];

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

	/// <summary>Creates the reader options of the vector.</summary>
	/// <returns>The options.</returns>
	/// <exception cref="InvalidOperationException">Thrown when an option is one that the tests do not know.</exception>
	public LodeReaderOptions Options()
	{
		bool lenient = false;
		bool rejectUnknownTags = false;
		LodeLimits defaults = new();
		Dictionary<string, int> values = new(StringComparer.Ordinal)
		{
			["MaxDocumentBytes"] = defaults.MaxDocumentBytes,
			["MaxDepth"] = defaults.MaxDepth,
			["MaxNodes"] = defaults.MaxNodes,
			["MaxStringBytes"] = defaults.MaxStringBytes,
			["MaxKeyBytes"] = defaults.MaxKeyBytes,
			["MaxNumberChars"] = defaults.MaxNumberChars,
			["MaxDiagnostics"] = defaults.MaxDiagnostics,
		};
		if (Description.TryGetProperty("options", out JsonElement options))
		{
			foreach (JsonProperty option in options.EnumerateObject())
			{
				if (option.Name == "lenient")
				{
					lenient = option.Value.GetBoolean();
				}
				else if (option.Name == "rejectUnknownTags")
				{
					rejectUnknownTags = option.Value.GetBoolean();
				}
				else if (values.ContainsKey(option.Name))
				{
					values[option.Name] = option.Value.GetInt32();
				}
				else
				{
					throw new InvalidOperationException("Unknown option " + option.Name + " in " + Name + ".");
				}
			}
		}

		LodeLimits limits = new()
		{
			MaxDocumentBytes = values["MaxDocumentBytes"],
			MaxDepth = values["MaxDepth"],
			MaxNodes = values["MaxNodes"],
			MaxStringBytes = values["MaxStringBytes"],
			MaxKeyBytes = values["MaxKeyBytes"],
			MaxNumberChars = values["MaxNumberChars"],
			MaxDiagnostics = values["MaxDiagnostics"],
		};

		// A request body names no schema of its own.
		return new LodeReaderOptions
		{
			Lenient = lenient,
			RejectUnknownTags = rejectUnknownTags,
			Limits = limits,
			IgnoresSchema = Description.TryGetProperty("requestBody", out JsonElement body) && body.GetBoolean(),
		};
	}
}

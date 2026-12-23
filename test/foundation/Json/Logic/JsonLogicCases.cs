// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Json.Logic;

/// <summary>
/// Reads the case files under <c>Logic/Cases</c> and checks one case against the engine.
/// </summary>
/// <remarks>
/// <para>
/// A case holds a <c>description</c> that is unique across the files, a <c>rule</c>, its <c>data</c>, and either the
/// <c>result</c> the rule gives or the <c>error</c> stage, <c>parse</c> or <c>evaluate</c>, that refuses it. A case with
/// <c>"engine": "extensions"</c> runs on an engine that enables the extension operators, any other on the default engine.
/// </para>
/// </remarks>
internal static class JsonLogicCases
{
	private static readonly JsonLogicEngine _extensionEngine = new(options: new() { EnableExtensions = true });

	/// <summary>
	/// Lists the cases of the given files as theory rows.
	/// </summary>
	/// <param name="files">The case file names without their extension.</param>
	/// <returns>One row of file name and description for each case.</returns>
	public static TheoryData<string, string> Rows(params string[] files)
	{
		TheoryData<string, string> rows = [];
		foreach (string file in files)
		{
			using JsonDocument document = Load(file);
			foreach (JsonElement item in document.RootElement.EnumerateArray())
			{
				rows.Add(file, item.GetProperty("description").GetString()!);
			}
		}

		return rows;
	}

	/// <summary>
	/// Runs one case and asserts its result or its error.
	/// </summary>
	/// <param name="file">The case file name without its extension.</param>
	/// <param name="description">The description of the case.</param>
	/// <param name="extensions">
	/// The engine for a case that asks for the extensions, or <see langword="null"/> for one without custom operators.
	/// </param>
	public static void Verify(string file, string description, IJsonLogicEngine? extensions = null)
	{
		using JsonDocument document = Load(file);
		JsonElement item = document.RootElement.EnumerateArray().Single(candidate => candidate.GetProperty("description").ValueEquals(description));

		// Rule, data and result are parsed from their own text, so each is a root node with the number text of the file.
		JsonNode? rule = Node(item.GetProperty("rule"));
		JsonNode? data = Node(item.GetProperty("data"));
		IJsonLogicEngine engine = JsonLogicEngine.Default;
		if (item.TryGetProperty("engine", out JsonElement kind))
		{
			Assert.Equal("extensions", kind.GetString());
			engine = extensions ?? _extensionEngine;
		}

		if (!item.TryGetProperty("error", out JsonElement stage))
		{
			JsonNode? expected = Node(item.GetProperty("result"));
			JsonNode? actual = engine.Parse(rule).Evaluate(data);

			Assert.True(JsonNode.DeepEquals(expected, actual), $"Expected {Text(expected)} but the rule gave {Text(actual)}.");
		}
		else if (stage.ValueEquals("parse"))
		{
			Assert.Throws<JsonLogicException>(() => engine.Parse(rule));
		}
		else
		{
			Assert.Equal("evaluate", stage.GetString());
			JsonLogicRule parsed = engine.Parse(rule);
			Assert.Throws<JsonLogicException>(() => parsed.Evaluate(data));
		}
	}

	private static JsonDocument Load(string file)
		=> JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Logic", "Cases", file + ".json")));

	private static JsonNode? Node(JsonElement element)
		=> JsonNode.Parse(element.GetRawText());

	private static string Text(JsonNode? node)
		=> node?.ToJsonString() ?? "null";
}

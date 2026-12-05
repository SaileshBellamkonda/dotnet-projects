// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Runs every case file under <c>JmesPath/Cases</c> against the engine, one theory row for each case.
/// </summary>
/// <remarks>
/// <para>
/// A case holds a <c>description</c> that is unique within its file, the <c>document</c> as JSON text, the <c>expression</c> and either
/// the <c>result</c> text that <see cref="JmesPathExpression.EvaluateJson"/> returns or the <c>error</c> that refuses it: a
/// <see cref="JmesPathErrorType"/> name, or <c>JsonException</c> for a document that is refused.
/// </para>
/// <para>
/// An error case may name the <c>phase</c> that refuses it, <c>parse</c> or <c>evaluate</c>. Any case may set engine <c>options</c>. A
/// result marked <c>escapeInsensitive</c> holds characters that the writer may escape.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CaseTests
{
	/// <summary>
	/// Gets every case of every case file, as file name and description.
	/// </summary>
	public static TheoryData<string, string> Cases
	{
		get
		{
			TheoryData<string, string> rows = [];
			foreach (string path in Directory.EnumerateFiles(Folder, "*.json").Order(StringComparer.Ordinal))
			{
				string file = Path.GetFileNameWithoutExtension(path);
				using JsonDocument cases = Load(file);
				foreach (JsonElement row in cases.RootElement.EnumerateArray())
				{
					rows.Add(file, row.GetProperty("description").GetString()!);
				}
			}

			return rows;
		}
	}

	private static string Folder => Path.Combine(AppContext.BaseDirectory, "JmesPath", "Cases");

	[Theory]
	[MemberData(nameof(Cases))]
	public void Case_BehavesAsTheCaseFileSays(string file, string description)
	{
		using JsonDocument cases = Load(file);
		JsonElement row = cases.RootElement.EnumerateArray().Single(candidate => candidate.GetProperty("description").ValueEquals(description));
		JmesPathEngine engine = Engine(row);
		string expression = Text(row, "expression");
		string document = Text(row, "document");

		if (row.TryGetProperty("error", out _))
		{
			AssertRefused(engine, expression, document, row);
			return;
		}

		string actual = engine.Parse(expression).EvaluateJson(document);
		if (row.TryGetProperty("escapeInsensitive", out JsonElement escapeInsensitive) && escapeInsensitive.GetBoolean())
		{
			actual = Unescape(actual);
		}

		Assert.Equal(Text(row, "result"), actual);
	}

	private static void AssertRefused(JmesPathEngine engine, string expression, string document, JsonElement row)
	{
		string error = Text(row, "error");
		if (error == nameof(JsonException))
		{
			JmesPathExpression accepted = engine.Parse(expression);
			Assert.ThrowsAny<JsonException>(() => accepted.EvaluateJson(document));
			return;
		}

		JmesPathException refused;
		string? phase = row.TryGetProperty("phase", out JsonElement value) ? value.GetString() : null;
		switch (phase)
		{
			case "parse":
				refused = Assert.Throws<JmesPathException>(() => engine.Parse(expression));
				break;
			case "evaluate":
				JmesPathExpression parsed = engine.Parse(expression);
				refused = Assert.Throws<JmesPathException>(() => parsed.EvaluateJson(document));
				break;
			default:
				Assert.Null(phase);
				refused = Assert.Throws<JmesPathException>(() => engine.Parse(expression).EvaluateJson(document));
				break;
		}

		Assert.Equal(Enum.Parse<JmesPathErrorType>(error), refused.ErrorType);
	}

	private static JmesPathEngine Engine(JsonElement row)
	{
		if (!row.TryGetProperty("options", out JsonElement options))
		{
			return JmesPathEngine.Default;
		}

		JmesPathOptions defaults = new();
		return new(options: new()
		{
			MaxExpressionLength = Limit(options, nameof(JmesPathOptions.MaxExpressionLength), defaults.MaxExpressionLength),
			MaxDepth = Limit(options, nameof(JmesPathOptions.MaxDepth), defaults.MaxDepth),
			MaxDocumentDepth = Limit(options, nameof(JmesPathOptions.MaxDocumentDepth), defaults.MaxDocumentDepth),
			MaxWork = Limit(options, nameof(JmesPathOptions.MaxWork), defaults.MaxWork),
		});
	}

	private static int Limit(JsonElement options, string name, int fallback)
		=> options.TryGetProperty(name, out JsonElement value) ? value.GetInt32() : fallback;

	private static JsonDocument Load(string file)
		=> JsonDocument.Parse(File.ReadAllText(Path.Combine(Folder, file + ".json")));

	private static string Text(JsonElement row, string name)
		=> row.GetProperty(name).GetString()!;

	/// <summary>
	/// Turns the <c>\uXXXX</c> escapes of characters that are no control characters back into the characters.
	/// </summary>
	private static string Unescape(string json)
	{
		StringBuilder text = new(json.Length);
		int index = 0;
		while (index < json.Length)
		{
			if (json[index] != '\\')
			{
				text.Append(json[index]);
				index++;
			}
			else if (json[index + 1] == 'u'
				&& ushort.TryParse(json.AsSpan(index + 2, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort code)
				&& code >= ' ')
			{
				text.Append((char)code);
				index += 6;
			}
			else
			{
				text.Append(json, index, 2);
				index += 2;
			}
		}

		return text.ToString();
	}
}

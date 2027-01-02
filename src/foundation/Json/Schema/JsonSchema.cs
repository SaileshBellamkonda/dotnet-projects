// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Json.Schema;

/// <summary>A schema of a subset of JSON Schema, checked once and then used to validate values.</summary>
/// <remarks>
/// <para>
/// The keywords are <c>type</c> (a name or a list of names), <c>properties</c>, <c>required</c>, <c>enum</c>, <c>items</c>,
/// <c>additionalProperties</c>, <c>minLength</c>, <c>maxLength</c>, <c>minimum</c>, <c>maximum</c>, <c>title</c>, <c>description</c> and
/// <c>writeOnly</c>. A schema with any other keyword is refused, so that nothing in it is left unchecked. A schema and a value are
/// nested at most 32 and 64 levels deep.
/// </para>
/// <para>Neither a refusal of a schema nor one of a value repeats a value.</para>
/// </remarks>
public sealed partial class JsonSchema
{
	private const int MAX_SCHEMA_DEPTH = 32;

	private readonly Node _root;

	private JsonSchema(Node root) => _root = root;

	[Flags]
	private enum Kinds
	{
		None = 0,
		Object = 1,
		Array = 2,
		String = 4,
		Number = 8,
		Integer = 16,
		Boolean = 32,
		Null = 64,
	}

	/// <summary>Reads a schema.</summary>
	/// <param name="schema">The schema. Nothing of it is referenced after the call.</param>
	/// <param name="result">Receives the schema when it is accepted.</param>
	/// <param name="violation">Receives why it is refused: the path of the keyword, such as <c>properties.name.format</c>, and the rule.</param>
	/// <returns><see langword="true"/> when the schema is accepted.</returns>
	public static bool TryParse(JsonElement schema, [NotNullWhen(true)] out JsonSchema? result, [NotNullWhen(false)] out JsonSchemaViolation? violation)
	{
		Walk walk = new();
		try
		{
			Node root = Read(schema, walk, 1);
			result = walk.Violation is null ? new JsonSchema(root) : null;
		}
		catch (InvalidOperationException)
		{
			// Half a surrogate pair in a name or a text of the schema.
			walk.Fail("it holds text that is not valid.");
			result = null;
		}

		violation = walk.Violation;
		return result is not null;
	}

	private static Node Read(JsonElement schema, Walk walk, int depth)
	{
		Node node = new();
		if (depth > MAX_SCHEMA_DEPTH)
		{
			walk.Fail("the schema is nested deeper than 32.");
			return node;
		}

		if (schema.ValueKind != JsonValueKind.Object)
		{
			walk.Fail("a schema is an object.");
			return node;
		}

		foreach (JsonProperty keyword in schema.EnumerateObject())
		{
			int mark = walk.Enter(keyword.Name);
			ReadKeyword(node, keyword.Name, keyword.Value, walk, depth);
			walk.Leave(mark);
			if (walk.Violation is not null)
			{
				break;
			}
		}

		return node;
	}

	private static void ReadKeyword(Node node, string keyword, JsonElement value, Walk walk, int depth)
	{
		switch (keyword)
		{
			case "type":
				node.Types = ReadTypes(value, walk);
				break;

			case "properties" when value.ValueKind == JsonValueKind.Object:
				foreach (JsonProperty property in value.EnumerateObject())
				{
					int mark = walk.Enter(property.Name);
					node.Properties[property.Name] = Read(property.Value, walk, depth + 1);
					walk.Leave(mark);
					if (walk.Violation is not null)
					{
						return;
					}
				}

				break;

			case "items":
				node.Items = Read(value, walk, depth + 1);
				break;

			case "additionalProperties" when value.ValueKind is JsonValueKind.True or JsonValueKind.False:
				node.Closed = value.ValueKind == JsonValueKind.False;
				break;

			case "additionalProperties" when value.ValueKind == JsonValueKind.Object:
				node.Additional = Read(value, walk, depth + 1);
				break;

			case "required" when value.ValueKind == JsonValueKind.Array && value.EnumerateArray().All(item => item.ValueKind == JsonValueKind.String):
				// Every item was checked to be a string.
				node.Required = [.. value.EnumerateArray().Select(item => item.GetString()!)];
				break;

			case "enum" when value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > 0:
				node.Listed = [.. value.EnumerateArray().Select(item => item.Clone())];
				if (node.Listed.All(item => item.ValueKind == JsonValueKind.String))
				{
					// Every item was checked to be a string.
					node.ListedTexts = new HashSet<string>(node.Listed.Select(item => item.GetString()!), StringComparer.Ordinal);
				}

				break;

			case "minLength" or "maxLength" when value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long length) && length >= 0:
				if (keyword == "minLength")
				{
					node.MinLength = length;
				}
				else
				{
					node.MaxLength = length;
				}

				break;

			case "minimum" when value.ValueKind == JsonValueKind.Number:
				node.Minimum = value.Clone();
				break;

			case "maximum" when value.ValueKind == JsonValueKind.Number:
				node.Maximum = value.Clone();
				break;

			case "title" or "description" when value.ValueKind == JsonValueKind.String:
			case "writeOnly" when value.ValueKind is JsonValueKind.True or JsonValueKind.False:
				break;

			case "properties" or "additionalProperties" or "required" or "enum" or "minLength" or "maxLength" or "minimum" or "maximum"
				or "title" or "description" or "writeOnly":
				walk.Fail("the value of the keyword does not fit it.");
				break;

			default:
				walk.Fail("the keyword is not supported.");
				break;
		}
	}

	private static Kinds ReadTypes(JsonElement value, Walk walk)
	{
		Kinds types = Kinds.None;
		foreach (JsonElement name in value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().ToArray() : [value])
		{
			Kinds kind = name.ValueKind != JsonValueKind.String
				? Kinds.None
				: name.GetString() switch
				{
					"object" => Kinds.Object,
					"array" => Kinds.Array,
					"string" => Kinds.String,
					"number" => Kinds.Number,
					"integer" => Kinds.Integer,
					"boolean" => Kinds.Boolean,
					"null" => Kinds.Null,
					_ => Kinds.None,
				};
			if (kind == Kinds.None)
			{
				types = Kinds.None;
				break;
			}

			types |= kind;
		}

		if (types == Kinds.None)
		{
			walk.Fail("a type is object, array, string, number, integer, boolean or null, or a list of them.");
		}

		return types;
	}

	private sealed class Node
	{
		public Kinds Types { get; set; }

		public Dictionary<string, Node> Properties { get; } = new(StringComparer.Ordinal);

		public string[] Required { get; set; } = [];

		public JsonElement[]? Listed { get; set; }

		public HashSet<string>? ListedTexts { get; set; }

		public Node? Items { get; set; }

		public Node? Additional { get; set; }

		public bool Closed { get; set; }

		public long? MinLength { get; set; }

		public long? MaxLength { get; set; }

		public JsonElement? Minimum { get; set; }

		public JsonElement? Maximum { get; set; }
	}

	// Where a walk over a schema or a value stands, and the first thing it found.
	private sealed class Walk
	{
		private const int MAX_PATH = 200;
		private const int MAX_SEGMENT = 64;

		private readonly StringBuilder _path = new();

		public JsonSchemaViolation? Violation { get; private set; }

		public int Comparisons { get; set; }

		public int Enter(string name)
		{
			int mark = _path.Length;
			if (mark > 0)
			{
				_ = _path.Append('.');
			}

			_ = _path.Append(name.AsSpan(0, Math.Min(name.Length, MAX_SEGMENT)));
			return mark;
		}

		public int Enter(int index)
		{
			int mark = _path.Length;
			_ = _path.Append(CultureInfo.InvariantCulture, $"[{index}]");
			return mark;
		}

		public void Leave(int mark) => _path.Length = mark;

		public void Fail(string rule)
			=> Violation ??= new JsonSchemaViolation(_path.ToString(0, Math.Min(_path.Length, MAX_PATH)), rule);
	}
}

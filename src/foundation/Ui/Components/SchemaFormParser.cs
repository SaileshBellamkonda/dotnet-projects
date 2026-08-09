// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Components;

/// <summary>
/// Turns a JSON Schema into the fields of a form, or declines it.
/// </summary>
/// <remarks>
/// <para>
/// The supported subset is an allow list: a schema with anything outside it is declined as a whole, because a form that
/// ignored a keyword would offer documents the schema refuses, or hide a part of them.
/// </para>
/// <para>
/// Supported: a root of type <c>object</c> with <c>properties</c>, <c>required</c> and a boolean
/// <c>additionalProperties</c>; properties of type <c>string</c> (<c>minLength</c>, <c>maxLength</c>,
/// <c>pattern</c>), <c>integer</c> and <c>number</c> (<c>minimum</c>, <c>maximum</c>), <c>boolean</c>, a nested
/// <c>object</c> up to three levels deep, and an <c>enum</c> of simple values. A type may be joined with
/// <c>null</c>, and a number with <c>string</c>, which is how a number that may be read from text is described. The
/// annotations <c>title</c>, <c>description</c>, <c>default</c>, <c>format</c>, <c>examples</c>, <c>deprecated</c>,
/// <c>$schema</c>, <c>$id</c> and <c>$comment</c> are accepted.
/// </para>
/// <para>
/// A <c>pattern</c> constrains text only, so a schema that puts one on a field that is a number and nothing else is
/// declined. On a number that may also be text the keyword is accepted, and the form does not enforce it, because it reads
/// the value as a number.
/// </para>
/// <para>
/// A pattern is read in the ECMAScript mode of .NET (<see cref="RegexOptions.ECMAScript"/>), which does not know all of
/// JavaScript: a pattern with a long or script property name, such as <c>\p{Letter}</c> or <c>\p{Script=Greek}</c>, or
/// with a code point escape such as <c>\u{1F600}</c>, is refused, and with it the whole schema.
/// </para>
/// </remarks>
internal static class SchemaFormParser
{
	private const int MAXIMUM_DEPTH = 3;

	private static readonly TimeSpan _patternTimeout = TimeSpan.FromSeconds(1);

	private static readonly FrozenSet<string> _anywhere =
		FrozenSet.Create(StringComparer.Ordinal, "type", "title", "description", "default", "examples", "deprecated", "$schema", "$id", "$comment");

	/// <summary>
	/// Reads a schema.
	/// </summary>
	/// <param name="schema">The schema as JSON text.</param>
	/// <returns>The root group, or <see langword="null"/> when there is no schema or it is not in the supported subset.</returns>
	public static SchemaFormField? Parse(string? schema)
	{
		if (!JsonText.TryParse(schema, out JsonElement root, out _))
		{
			return null;
		}

		SchemaFormField? field = ParseSchema(root, name: string.Empty, path: string.Empty, depth: 0, required: true);

		return field is { Kind: SchemaFieldKind.Group } ? field : null;
	}

	private static SchemaFormField? ParseSchema(JsonElement schema, string name, string path, int depth, bool required)
	{
		if (schema.ValueKind != JsonValueKind.Object || !TryReadTypes(schema, out HashSet<string> types, out bool nullable))
		{
			return null;
		}

		if (schema.TryGetProperty("enum", out JsonElement values))
		{
			return ParseChoice(schema, values, types, name, path, required, nullable);
		}

		if (KindOf(types) is not { } kind || schema.EnumerateObject().Any(keyword => !IsSupported(kind, keyword.Name)))
		{
			return null;
		}

		// A number that may be read from text keeps its pattern, which describes that text.
		if (kind is SchemaFieldKind.WholeNumber or SchemaFieldKind.DecimalNumber
			&& !types.Contains("string")
			&& schema.TryGetProperty("pattern", out _))
		{
			return null;
		}

		if (kind == SchemaFieldKind.Group)
		{
			return ParseGroup(schema, name, path, depth, required, nullable);
		}

		if (!TryReadLength(schema, "minLength", out int? minLength)
			|| !TryReadLength(schema, "maxLength", out int? maxLength)
			|| !TryReadBound(schema, "minimum", out decimal? minimum)
			|| !TryReadBound(schema, "maximum", out decimal? maximum))
		{
			return null;
		}

		Regex? pattern = null;

		// On a number that may be text the pattern describes the textual form, which the form does not write.
		if (kind == SchemaFieldKind.Text && schema.TryGetProperty("pattern", out JsonElement expression) && !TryReadPattern(expression, out pattern))
		{
			return null;
		}

		return new SchemaFormField
		{
			Name = name,
			Path = path,
			Kind = kind,
			Title = Annotation(schema, "title") ?? name,
			Description = Annotation(schema, "description"),
			Format = Annotation(schema, "format"),
			Required = required,
			Nullable = nullable,
			MinLength = minLength,
			MaxLength = maxLength,
			Pattern = pattern,
			Minimum = minimum,
			Maximum = maximum,
			Default = schema.TryGetProperty("default", out JsonElement suggested) ? suggested : null,
		};
	}

	private static SchemaFormField? ParseGroup(JsonElement schema, string name, string path, int depth, bool required, bool nullable)
	{
		if (depth > MAXIMUM_DEPTH
			|| !schema.TryGetProperty("properties", out JsonElement properties)
			|| properties.ValueKind != JsonValueKind.Object
			|| (schema.TryGetProperty("additionalProperties", out JsonElement others) && others.ValueKind is not (JsonValueKind.True or JsonValueKind.False)))
		{
			return null;
		}

		HashSet<string> requiredNames = new(StringComparer.Ordinal);

		if (schema.TryGetProperty("required", out JsonElement names))
		{
			if (names.ValueKind != JsonValueKind.Array || names.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
			{
				return null;
			}

			requiredNames.UnionWith(names.EnumerateArray().Select(item => item.GetString()!));
		}

		List<SchemaFormField> children = [];

		foreach (JsonProperty property in properties.EnumerateObject())
		{
			string childPath = path.Length == 0 ? property.Name : $"{path}.{property.Name}";

			if (ParseSchema(property.Value, property.Name, childPath, depth + 1, requiredNames.Contains(property.Name)) is not { } child)
			{
				return null;
			}

			children.Add(child);
		}

		// A required name without a schema is one the form could never fill in.
		if (!requiredNames.IsSubsetOf(children.Select(child => child.Name)))
		{
			return null;
		}

		return new SchemaFormField
		{
			Name = name,
			Path = path,
			Kind = SchemaFieldKind.Group,
			Title = Annotation(schema, "title") ?? name,
			Description = Annotation(schema, "description"),
			Required = required,
			Nullable = nullable,
			Children = children,
		};
	}

	private static SchemaFormField? ParseChoice(JsonElement schema, JsonElement values, HashSet<string> types, string name, string path, bool required, bool nullable)
	{
		if (values.ValueKind != JsonValueKind.Array
			|| schema.EnumerateObject().Any(keyword => keyword.Name != "enum" && !_anywhere.Contains(keyword.Name)))
		{
			return null;
		}

		List<JsonElement> choices = [];

		foreach (JsonElement value in values.EnumerateArray())
		{
			switch (value.ValueKind)
			{
				case JsonValueKind.Null:
					nullable = true;
					break;
				case JsonValueKind.String when types.Count == 0 || types.Contains("string"):
				case JsonValueKind.Number when types.Count == 0 || types.Contains("integer") || types.Contains("number"):
				case JsonValueKind.True or JsonValueKind.False when types.Count == 0 || types.Contains("boolean"):
					choices.Add(value);
					break;
				default:
					return null;
			}
		}

		return choices.Count == 0
			? null
			: new SchemaFormField
			{
				Name = name,
				Path = path,
				Kind = SchemaFieldKind.Choice,
				Title = Annotation(schema, "title") ?? name,
				Description = Annotation(schema, "description"),
				Required = required,
				Nullable = nullable,
				Choices = choices,
				Default = schema.TryGetProperty("default", out JsonElement suggested) ? suggested : null,
			};
	}

	private static bool TryReadTypes(JsonElement schema, out HashSet<string> types, out bool nullable)
	{
		types = new HashSet<string>(StringComparer.Ordinal);
		nullable = false;

		if (!schema.TryGetProperty("type", out JsonElement declared))
		{
			return true;
		}

		if (declared.ValueKind == JsonValueKind.String)
		{
			types.Add(declared.GetString()!);
			return true;
		}

		if (declared.ValueKind != JsonValueKind.Array || declared.EnumerateArray().Any(item => item.ValueKind != JsonValueKind.String))
		{
			return false;
		}

		types.UnionWith(declared.EnumerateArray().Select(item => item.GetString()!));
		nullable = types.Remove("null");
		return true;
	}

	private static SchemaFieldKind? KindOf(HashSet<string> types)
	{
		if (types.Count == 2 && types.Contains("string"))
		{
			if (types.Contains("integer"))
			{
				return SchemaFieldKind.WholeNumber;
			}

			return types.Contains("number") ? SchemaFieldKind.DecimalNumber : null;
		}

		if (types.Count != 1)
		{
			return null;
		}

		return types.First() switch
		{
			"string" => SchemaFieldKind.Text,
			"integer" => SchemaFieldKind.WholeNumber,
			"number" => SchemaFieldKind.DecimalNumber,
			"boolean" => SchemaFieldKind.Flag,
			"object" => SchemaFieldKind.Group,
			_ => null,
		};
	}

	private static bool IsSupported(SchemaFieldKind kind, string keyword) => _anywhere.Contains(keyword) || kind switch
	{
		SchemaFieldKind.Text => keyword is "format" or "minLength" or "maxLength" or "pattern",
		SchemaFieldKind.WholeNumber or SchemaFieldKind.DecimalNumber => keyword is "format" or "minimum" or "maximum" or "pattern",
		SchemaFieldKind.Group => keyword is "properties" or "required" or "additionalProperties",
		_ => false,
	};

	private static string? Annotation(JsonElement schema, string keyword)
		=> schema.TryGetProperty(keyword, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

	private static bool TryReadLength(JsonElement schema, string keyword, out int? length)
	{
		length = null;

		if (!schema.TryGetProperty(keyword, out JsonElement value))
		{
			return true;
		}

		if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int number) || number < 0)
		{
			return false;
		}

		length = number;
		return true;
	}

	private static bool TryReadBound(JsonElement schema, string keyword, out decimal? bound)
	{
		bound = null;

		if (!schema.TryGetProperty(keyword, out JsonElement value))
		{
			return true;
		}

		if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out decimal number))
		{
			return false;
		}

		bound = number;
		return true;
	}

	private static bool TryReadPattern(JsonElement expression, out Regex? pattern)
	{
		pattern = null;

		if (expression.ValueKind != JsonValueKind.String)
		{
			return false;
		}

		try
		{
			// JSON Schema patterns are written in the ECMAScript dialect.
			pattern = new Regex(expression.GetString()!, RegexOptions.ECMAScript, _patternTimeout);
			return true;
		}
		catch (ArgumentException)
		{
			return false;
		}
	}
}

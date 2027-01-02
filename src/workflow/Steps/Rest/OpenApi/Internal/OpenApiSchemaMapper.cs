// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Rest.Internal;

using Microsoft.OpenApi;

namespace GoldBull.Workflow.Steps.Rest.OpenApi.Internal;

/// <summary>The place of a schema: how many schemas and how many JSON values stand around it, itself counted.</summary>
/// <remarks><c>Composition</c> counts the <c>allOf</c>, <c>anyOf</c> and <c>oneOf</c> followed at this place.</remarks>
internal readonly record struct OpenApiDepth(int Schema, int Json, int Composition = 0)
{
	public OpenApiDepth Child(int levels) => new(Schema + 1, Json + levels);
}

/// <summary>Writes a schema of a document with the keywords the step checks, references inlined.</summary>
/// <remarks>
/// Every written node counts against one budget for the whole import, so references that double at each level stop early.
/// Every use of a text counts against the budget of the report, so a long text that is referenced often stops early too.
/// </remarks>
internal sealed class OpenApiSchemaMapper(OpenApiReport report)
{
	private const int MAX_NODES = 100_000;

	// The depth the loader accepts, the schema itself counted.
	private const int MAX_DEPTH = 32;

	// The JSON depth of a schema: a worker registers 48, and the step input puts two levels around the arguments.
	private const int MAX_JSON_DEPTH = 44;

	// Composition adds no depth to what is written, but each level is a level of the stack.
	private const int MAX_COMPOSITION = 32;

	private readonly HashSet<object> _inlining = new(ReferenceEqualityComparer.Instance);
	private int _nodes;

	/// <summary>Writes one schema.</summary>
	/// <param name="schema">The schema of the document.</param>
	/// <param name="depth">Where it stands in the schema of the definition.</param>
	/// <param name="input">Whether it describes arguments, which have no read only properties.</param>
	/// <returns>The schema; empty, so unchecked, where it cannot be expressed.</returns>
	public JsonObject Map(IOpenApiSchema? schema, OpenApiDepth depth, bool input)
	{
		Spend(1);
		if (schema is null)
		{
			return [];
		}

		if (schema is not OpenApiSchemaReference reference)
		{
			return Composed(schema, depth, input);
		}

		if (reference.Target is null || reference.RecursiveTarget is not { } target)
		{
			report.Warn("a schema whose reference cannot be followed is not checked.");
			return [];
		}

		if (!_inlining.Add(target))
		{
			report.Warn("a schema that holds itself, a reference cycle, is not checked where it comes again.");
			return [];
		}

		try
		{
			return Composed(schema, depth, input);
		}
		finally
		{
			_ = _inlining.Remove(target);
		}
	}

	private void Spend(int nodes)
	{
		_nodes += nodes;
		if (_nodes > MAX_NODES)
		{
			throw new OpenApiRefusedException("inlining the references of the schemas passes 100000 nodes.");
		}
	}

	private JsonObject Composed(IOpenApiSchema schema, OpenApiDepth depth, bool input)
	{
		if (schema.Not is not null)
		{
			return Unchecked(schema, "not");
		}

		if (depth.Composition >= MAX_COMPOSITION && (Branches(schema) is not null || schema.AllOf is { Count: > 0 }))
		{
			report.Warn("a schema composed of too many nested 'allOf', 'anyOf' or 'oneOf' is not checked below that depth.");
			JsonObject empty = [];
			Describe(empty, schema);
			return empty;
		}

		OpenApiDepth composed = depth with { Composition = depth.Composition + 1 };
		if (Branches(schema) is { } branches)
		{
			// The usual way of 3.1 to say "or null". The count comes first: a long list is not read at every use.
			List<IOpenApiSchema> values = branches.List.Count == 2 ? [.. branches.List.Where(branch => branch.Type != JsonSchemaType.Null)] : [];
			if (values.Count != 1)
			{
				return Unchecked(schema, branches.Keyword);
			}

			JsonObject value = Map(values[0], composed, input);
			AddNull(value);
			Describe(value, schema);
			return value;
		}

		return schema.AllOf is { Count: > 0 } members ? Merged(schema, members, composed, input) : Plain(schema, depth, input);
	}

	private static (IList<IOpenApiSchema> List, string Keyword)? Branches(IOpenApiSchema schema)
	{
		if (schema.OneOf is { Count: > 0 } one)
		{
			return (one, "oneOf");
		}

		return schema.AnyOf is { Count: > 0 } any ? (any, "anyOf") : null;
	}

	private string Charged(string text)
	{
		report.Charge(text);
		return text;
	}

	private JsonObject Unchecked(IOpenApiSchema schema, string keyword)
	{
		report.Warn($"a schema with '{keyword}' is not checked.");
		JsonObject empty = [];
		Describe(empty, schema);
		return empty;
	}

	// allOf of objects is one object with all their properties.
	private JsonObject Merged(IOpenApiSchema schema, IList<IOpenApiSchema> members, OpenApiDepth depth, bool input)
	{
		JsonObject own = Plain(schema, depth, input);
		List<JsonObject> parts = [.. members.Select(member => Map(member, depth, input))];
		if (parts.Count == 1 && own.Count == 0)
		{
			return parts[0];
		}

		if (!parts.Append(own).All(IsObjectLike))
		{
			return Unchecked(schema, "allOf");
		}

		JsonObject properties = [];
		SortedSet<string> required = new(StringComparer.Ordinal);
		foreach (JsonObject part in parts.Prepend(own))
		{
			if (part["properties"] is JsonObject declared)
			{
				// The parts are dropped afterwards, so their schemas move: a copy at every nested 'allOf' multiplies them.
				KeyValuePair<string, JsonNode?>[] moved = [.. declared];
				declared.Clear();
				foreach ((string name, JsonNode? property) in moved)
				{
					if (!properties.ContainsKey(name))
					{
						properties[name] = property;
					}
				}
			}

			// The required names written here are never null.
			required.UnionWith((part["required"] as JsonArray ?? []).Select(name => name!.GetValue<string>()));
		}

		// The names a member requires may belong to another one, so they come from the members before they are matched.
		required.UnionWith(members.SelectMany(member => member.Required ?? new HashSet<string>()).Select(Charged));
		required.RemoveWhere(name => !properties.ContainsKey(name));

		JsonObject merged = new() { ["type"] = "object" };
		if (properties.Count > 0)
		{
			merged["properties"] = properties;
		}

		if (required.Count > 0)
		{
			merged["required"] = new JsonArray([.. required.Select(name => (JsonNode)name)]);
		}

		// Only the schema's own: a member that closes itself would refuse the properties of the others.
		if (own["additionalProperties"] is { } additional)
		{
			_ = own.Remove("additionalProperties");
			merged["additionalProperties"] = additional;
		}

		Describe(merged, schema);
		return merged;
	}

	private static bool IsObjectLike(JsonObject part)
		=> part["type"] is not { } type ? part["enum"] is null && part["items"] is null : type.GetValueKind() == JsonValueKind.String && type.GetValue<string>() == "object";

	private JsonObject Plain(IOpenApiSchema schema, OpenApiDepth depth, bool input)
	{
		JsonObject written = [];
		if (schema.Type is { } type)
		{
			List<JsonNode> types = [.. Enum.GetValues<JsonSchemaType>()
				.Where(one => one != 0 && one != JsonSchemaType.Null && type.HasFlag(one))
				.Select(one => (JsonNode)TypeName(one))];
			if (type.HasFlag(JsonSchemaType.Null))
			{
				types.Add((JsonNode)"null");
			}

			if (types.Count > 0)
			{
				written["type"] = types.Count == 1 ? types[0] : new JsonArray([.. types]);
			}
		}

		Describe(written, schema);
		Limits(written, schema);
		Values(written, schema);
		if (schema.WriteOnly || string.Equals(schema.Format, "password", StringComparison.Ordinal))
		{
			written["writeOnly"] = true;
		}

		Children(written, schema, depth, input);
		ReportDropped(schema);
		return written;
	}

	private void Children(JsonObject written, IOpenApiSchema schema, OpenApiDepth depth, bool input)
	{
		bool any = schema.Properties is { Count: > 0 } || schema.Items is not null || schema.AdditionalProperties is not null;
		if (any && (depth.Schema >= MAX_DEPTH || depth.Json + 2 > MAX_JSON_DEPTH))
		{
			report.Warn("a schema nested too deep is not checked below that depth.");
			return;
		}

		if (schema.Properties is { Count: > 0 } declared)
		{
			JsonObject properties = [];
			foreach ((string name, IOpenApiSchema property) in declared)
			{
				report.Charge(name);
				if (input && property.ReadOnly)
				{
					// Nothing is written, but the property is read at every use of its schema.
					Spend(1);
					continue;
				}

				properties[name] = Map(property, depth.Child(2), input);
			}

			written["properties"] = properties;
		}

		if (schema.Required is { Count: > 0 } names && written["properties"] is JsonObject kept)
		{
			List<JsonNode> required = [.. names.Select(Charged).Where(kept.ContainsKey).Select(name => (JsonNode)name)];
			if (required.Count > 0)
			{
				written["required"] = new JsonArray([.. required]);
			}
		}

		if (schema.Items is { } items)
		{
			written["items"] = Map(items, depth.Child(1), input);
		}

		if (!schema.AdditionalPropertiesAllowed)
		{
			written["additionalProperties"] = false;
		}
		else if (schema.AdditionalProperties is { } additional)
		{
			written["additionalProperties"] = Map(additional, depth.Child(1), input);
		}
	}

	private static string TypeName(JsonSchemaType type) => type switch
	{
		JsonSchemaType.Object => "object",
		JsonSchemaType.Array => "array",
		JsonSchemaType.String => "string",
		JsonSchemaType.Number => "number",
		JsonSchemaType.Integer => "integer",
		_ => "boolean",
	};

	private static void AddNull(JsonObject schema)
	{
		if (schema["type"] is JsonValue one && one.GetValue<string>() != "null")
		{
			schema["type"] = new JsonArray((JsonNode)one.GetValue<string>(), (JsonNode)"null");
		}
		// The types written here are never null.
		else if (schema["type"] is JsonArray several && !several.Any(type => type!.GetValue<string>() == "null"))
		{
			several.Add((JsonNode)"null");
		}

		if (schema["enum"] is JsonArray values && !values.Contains(null))
		{
			values.Add((JsonNode?)null);
		}
	}

	private void Describe(JsonObject written, IOpenApiSchema schema)
	{
		if (report.Text(schema.Title, 100) is { } title)
		{
			written["title"] = title;
		}

		if (report.Text(schema.Description, 1000) is { } description)
		{
			written["description"] = description;
		}
	}

	private void Limits(JsonObject written, IOpenApiSchema schema)
	{
		if (schema.MinLength is >= 0 and int shortest)
		{
			written["minLength"] = shortest;
		}

		if (schema.MaxLength is >= 0 and int longest)
		{
			written["maxLength"] = longest;
		}

		if (Number(schema.Minimum) is { } minimum)
		{
			written["minimum"] = minimum;
		}

		if (Number(schema.Maximum) is { } maximum)
		{
			written["maximum"] = maximum;
		}
	}

	// A number of a document can be as long as the document itself.
	private decimal? Number(string? text)
	{
		if (text is null)
		{
			return null;
		}

		report.Charge(text);
		return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal number) ? number : null;
	}

	private void Values(JsonObject written, IOpenApiSchema schema)
	{
		IList<JsonNode>? values = schema.Enum is { Count: > 0 } declared ? declared : schema.Const is { } constant ? [JsonValue.Create(constant)] : null;
		if (values is null)
		{
			return;
		}

		Spend(values.Count);
		if (values.Any(value => value is not null && RestSecretRules.HoldsSecret(Charged(value.ToJsonString()))))
		{
			report.Warn("an 'enum' with a value that looks like a secret is dropped.");
			return;
		}

		written["enum"] = new JsonArray([.. values.Select(value => value?.DeepClone())]);
	}

	private void ReportDropped(IOpenApiSchema schema)
	{
		(bool Present, string Keyword)[] dropped =
		[
			(schema.Pattern is not null, "pattern"),
			(schema.Format is not (null or "password"), "format"),
			(schema.MultipleOf is not null, "multipleOf"),
			(schema.ExclusiveMinimum is not null, "exclusiveMinimum"),
			(schema.ExclusiveMaximum is not null, "exclusiveMaximum"),
			(schema.MinItems is not null, "minItems"),
			(schema.MaxItems is not null, "maxItems"),
			(schema.UniqueItems == true, "uniqueItems"),
			(schema.MinProperties is not null, "minProperties"),
			(schema.MaxProperties is not null, "maxProperties"),
			(schema.PatternProperties is { Count: > 0 }, "patternProperties"),
			(schema.UnrecognizedKeywords is { Count: > 0 }, "other keywords"),
		];
		foreach ((bool present, string keyword) in dropped)
		{
			if (present)
			{
				report.Warn($"'{keyword}' of a schema is not checked.");
			}
		}
	}
}

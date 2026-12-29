// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using static GoldBull.Workflow.Steps.Rest.Internal.RestDefinitionRules;

namespace GoldBull.Workflow.Steps.Rest.Internal;

/// <summary>Holds a schema to the supported subset of JSON Schema, so that nothing in it is silently left unchecked.</summary>
internal static class RestSchemaRules
{
	private const int MAX_DEPTH = 32;

	internal static void CheckInput(string operation, JsonElement schema)
	{
		Check(operation, "input", schema);
		if (schema.TryGetProperty("type", out JsonElement type))
		{
			bool isObject = type.ValueKind == JsonValueKind.String
				? type.ValueEquals("object")
				: type.EnumerateArray().Any(item => item.ValueEquals("object"));
			Require(isObject, operation, "input.type", "the arguments are an object.");
		}
	}

	internal static void Check(string operation, string member, JsonElement schema) => Walk(operation, member, schema, 1);

	private static void Walk(string operation, string member, JsonElement schema, int depth)
	{
		Require(depth <= MAX_DEPTH, operation, member, "the schema is nested deeper than 32.");
		Require(schema.ValueKind == JsonValueKind.Object, operation, member, "a schema is an object.");

		foreach (JsonProperty keyword in schema.EnumerateObject())
		{
			string at = $"{member}.{keyword.Name}";
			JsonElement value = keyword.Value;
			switch (keyword.Name)
			{
				case "type":
					Require(value.ValueKind == JsonValueKind.Array ? value.GetArrayLength() > 0 && value.EnumerateArray().All(IsType) : IsType(value),
						operation, at, "a type is object, array, string, number, integer, boolean or null, or a list of them.");
					break;

				case "properties":
					Require(value.ValueKind == JsonValueKind.Object, operation, at, "it is an object of schemas.");
					foreach (JsonProperty property in value.EnumerateObject())
					{
						Walk(operation, $"{at}.{property.Name}", property.Value, depth + 1);
					}

					break;

				case "items":
					Walk(operation, at, value, depth + 1);
					break;

				case "additionalProperties":
					if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
					{
						Walk(operation, at, value, depth + 1);
					}

					break;

				case "required":
					Require(value.ValueKind == JsonValueKind.Array && value.EnumerateArray().All(item => item.ValueKind == JsonValueKind.String),
						operation, at, "it is a list of names.");
					break;

				case "enum":
					Require(value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > 0, operation, at, "it is a list of values.");
					break;

				case "minLength" or "maxLength":
					Require(value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long length) && length >= 0,
						operation, at, "it is a whole number from 0.");
					break;

				case "minimum" or "maximum":
					Require(value.ValueKind == JsonValueKind.Number, operation, at, "it is a number.");
					break;

				case "title" or "description":
					Require(value.ValueKind == JsonValueKind.String, operation, at, "it is a text.");
					break;

				case "writeOnly":
					Require(value.ValueKind is JsonValueKind.True or JsonValueKind.False, operation, at, "it is true or false.");
					break;

				default:
					Require(false, operation, at, "the keyword is not supported.");
					break;
			}
		}
	}

	private static bool IsType(JsonElement type)
		=> type.ValueKind == JsonValueKind.String && type.GetString() is "object" or "array" or "string" or "number" or "integer" or "boolean" or "null";
}

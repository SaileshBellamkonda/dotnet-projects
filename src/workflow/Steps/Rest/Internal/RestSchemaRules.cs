// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Json.Schema;

using static GoldBull.Workflow.Steps.Rest.Internal.RestDefinitionRules;

namespace GoldBull.Workflow.Steps.Rest.Internal;

/// <summary>Holds a schema to the supported subset of JSON Schema, so that nothing in it is silently left unchecked.</summary>
internal static class RestSchemaRules
{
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

	internal static void Check(string operation, string member, JsonElement schema)
	{
		if (!JsonSchema.TryParse(schema, out _, out JsonSchemaViolation? violation))
		{
			Require(false, operation, violation.Path.Length == 0 ? member : $"{member}.{violation.Path}", violation.Rule);
		}
	}
}

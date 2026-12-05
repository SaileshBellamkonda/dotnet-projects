// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.TextOperators;

/// <summary>
/// Applies a rule as a parsed rule and through the static entry point, so one test body checks both.
/// </summary>
internal static class TextRuleTestHelper
{
	/// <summary>
	/// Parses a rule and then evaluates it.
	/// </summary>
	/// <param name="ruleJson">The rule, as JSON.</param>
	/// <param name="dataJson">The data, as JSON, or <see langword="null"/>.</param>
	/// <returns>The result of the rule.</returns>
	internal static JsonNode? ApplyRule(string ruleJson, string? dataJson = null)
	{
		JsonLogicRule rule = JsonLogic.Parse(JsonNode.Parse(ruleJson));
		return rule.Evaluate(Parse(dataJson));
	}

	/// <summary>
	/// Applies a rule through <see cref="JsonLogic.Apply(JsonNode?, JsonNode?)"/> in one step.
	/// </summary>
	/// <param name="ruleJson">The rule, as JSON.</param>
	/// <param name="dataJson">The data, as JSON, or <see langword="null"/>.</param>
	/// <returns>The result of the rule.</returns>
	internal static JsonNode? ApplyStatic(string ruleJson, string? dataJson = null)
		=> JsonLogic.Apply(JsonNode.Parse(ruleJson), Parse(dataJson));

	/// <summary>
	/// Applies a rule through both paths.
	/// </summary>
	/// <param name="ruleJson">The rule, as JSON.</param>
	/// <param name="dataJson">The data, as JSON, or <see langword="null"/>.</param>
	/// <returns>The result of the parsed rule, then the result of the static entry point.</returns>
	internal static JsonNode?[] ApplyBoth(string ruleJson, string? dataJson = null)
		=> [ApplyRule(ruleJson, dataJson), ApplyStatic(ruleJson, dataJson)];

	/// <summary>
	/// Builds a JSON object with one string property, so a text with line breaks and backslashes needs no hand escaping.
	/// </summary>
	/// <param name="name">The property name.</param>
	/// <param name="value">The value.</param>
	/// <returns>The JSON text.</returns>
	internal static string DataWith(string name, string? value)
		=> new JsonObject { [name] = value }.ToJsonString();

	/// <summary>
	/// Escapes a string as a JSON string literal.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns>The JSON string literal, quotes included.</returns>
	internal static string Quote(string value)
		=> JsonValue.Create(value)!.ToJsonString();

	private static JsonNode? Parse(string? json)
		=> json is null ? null : JsonNode.Parse(json);
}

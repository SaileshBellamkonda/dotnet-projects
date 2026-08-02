// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic;

/// <summary>
/// Parses and applies JSON Logic rules with the built-in operators, without dependency injection.
/// </summary>
/// <remarks>
/// <para>
/// Every member uses <see cref="JsonLogicEngine.Default"/>. A custom operator needs a <see cref="JsonLogicEngine"/> of its own,
/// constructed directly or registered with <see cref="JsonLogicServiceCollectionExtensions.AddJsonLogic"/>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// JsonNode? result = JsonLogic.Apply(JsonNode.Parse("{\"+\":[{\"var\":\"a\"},1]}"), JsonNode.Parse("{\"a\":2}"));
/// // 3
/// </code>
/// </example>
public static class JsonLogic
{
	/// <summary>
	/// Parses a rule from its JSON text.
	/// </summary>
	/// <param name="json">The rule as JSON text.</param>
	/// <returns>The parsed rule.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="json"/> is <see langword="null"/>.</exception>
	/// <exception cref="System.Text.Json.JsonException">Thrown when <paramref name="json"/> is not valid JSON.</exception>
	/// <exception cref="JsonLogicException">Thrown when the JSON is not a valid rule.</exception>
	public static JsonLogicRule Parse([StringSyntax(StringSyntaxAttribute.Json)] string json)
		=> JsonLogicEngine.Default.Parse(json);

	/// <summary>
	/// Parses a rule from a JSON node.
	/// </summary>
	/// <param name="rule">The rule; <see langword="null"/> is the rule that returns <see langword="null"/>.</param>
	/// <returns>The parsed rule, which keeps no reference to <paramref name="rule"/>.</returns>
	/// <exception cref="JsonLogicException">Thrown when the node is not a valid rule.</exception>
	public static JsonLogicRule Parse(JsonNode? rule)
		=> JsonLogicEngine.Default.Parse(rule);

	/// <summary>
	/// Parses a rule and evaluates it against data in one step.
	/// </summary>
	/// <param name="rule">The rule.</param>
	/// <param name="data">The data the rule reads, or <see langword="null"/> for none.</param>
	/// <returns>The result, a node without a parent.</returns>
	/// <exception cref="JsonLogicException">Thrown when the rule is not valid or its evaluation fails.</exception>
	public static JsonNode? Apply(JsonNode? rule, JsonNode? data = null)
		=> JsonLogicEngine.Default.Apply(rule, data);
}

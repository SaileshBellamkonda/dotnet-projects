// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic;

/// <summary>
/// Parses and applies JSON Logic rules with a fixed set of operators.
/// </summary>
/// <remarks>
/// <para>
/// This is the contract that dependency injection hands out, so a host can decorate or replace the engine. Implementations
/// are thread-safe.
/// </para>
/// </remarks>
public interface IJsonLogicEngine
{
	/// <summary>
	/// Determines whether a name is an operator or an operator alias of this engine.
	/// </summary>
	/// <param name="name">The name to look for, compared ordinally.</param>
	/// <returns><see langword="true"/> when the engine knows the name.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="name"/> is <see langword="null"/>.</exception>
	bool IsOperator(string name);

	/// <summary>
	/// Parses a rule from its JSON text.
	/// </summary>
	/// <param name="json">The rule as JSON text.</param>
	/// <returns>The parsed rule.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="json"/> is <see langword="null"/>.</exception>
	/// <exception cref="System.Text.Json.JsonException">Thrown when <paramref name="json"/> is not valid JSON.</exception>
	/// <exception cref="JsonLogicException">Thrown when the JSON is not a valid rule.</exception>
	JsonLogicRule Parse([StringSyntax(StringSyntaxAttribute.Json)] string json);

	/// <summary>
	/// Parses a rule from a JSON node.
	/// </summary>
	/// <param name="rule">The rule; <see langword="null"/> is the rule that returns <see langword="null"/>.</param>
	/// <returns>The parsed rule, which keeps no reference to <paramref name="rule"/>.</returns>
	/// <exception cref="JsonLogicException">Thrown when the node is not a valid rule.</exception>
	JsonLogicRule Parse(JsonNode? rule);

	/// <summary>
	/// Parses a rule from a JSON node and reports a rule that is not valid instead of throwing.
	/// </summary>
	/// <param name="rule">The rule; <see langword="null"/> is the rule that returns <see langword="null"/>.</param>
	/// <param name="result">The parsed rule, or <see langword="null"/> when the rule is not valid.</param>
	/// <param name="error">What is wrong with the rule, or <see langword="null"/> when it is valid.</param>
	/// <returns><see langword="true"/> when the rule is valid.</returns>
	[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "The parameter holds the error of the failed parse; no other name says it as plainly.")]
	bool TryParse(JsonNode? rule, [NotNullWhen(true)] out JsonLogicRule? result, [NotNullWhen(false)] out JsonLogicException? error);

	/// <summary>
	/// Parses a rule and evaluates it against data in one step.
	/// </summary>
	/// <param name="rule">The rule.</param>
	/// <param name="data">The data the rule reads, or <see langword="null"/> for none.</param>
	/// <returns>The result, a node without a parent.</returns>
	/// <exception cref="JsonLogicException">Thrown when the rule is not valid or its evaluation fails.</exception>
	JsonNode? Apply(JsonNode? rule, JsonNode? data = null);
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Builds the <see cref="JsonObject"/> that carries a JSON Logic comparison rule in <see cref="TicketDedupInputV1.ComparisonRule"/> and <see cref="TicketDuplicateFindRequestV1.ComparisonRule"/>.
/// </summary>
/// <remarks>
/// <para>
/// A rule is a JSON object, and the workflow engine serializes its inputs with System.Text.Json, so the rule travels as a <see cref="JsonObject"/>. These helpers build one from JSON text
/// or from any System.Text.Json node (the type the rest of the repository, and JSON Logic itself, uses).
/// </para>
/// <para>
/// A rule keeps its literals exactly as written: System.Text.Json does not read dates or numbers into .NET values when it builds a <see cref="JsonObject"/>, so a string literal that looks
/// like a date, such as <c>"2026-01-01T10:00:00+05:30"</c>, and the number <c>1.10</c> reach the step unchanged.
/// </para>
/// </remarks>
public static class TicketComparisonRules
{
	/// <summary>
	/// Builds a comparison rule from JSON text.
	/// </summary>
	/// <param name="json">The rule as JSON text: an object such as <c>{"==": [{"var": "primary.short_description"}, {"var": "candidate.short_description"}]}</c>.</param>
	/// <returns>The rule as a <see cref="JsonObject"/> whose literals are exactly as written, including string literals that look like dates.</returns>
	/// <remarks>
	/// <para>
	/// This only checks that the text is one JSON object (comments are skipped); whether it is a valid JSON Logic rule, and whether it is within <see cref="ServiceNowWorkflowConstants.MAX_RULE_LENGTH"/>,
	/// is checked by <see cref="TicketDedupValidation"/>.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentException"><paramref name="json"/> is <see langword="null"/>, empty or white space.</exception>
	/// <exception cref="JsonException"><paramref name="json"/> is not one JSON object: it is not valid JSON, it holds something after the object, or its root is not an object.</exception>
	public static JsonObject Parse(string json)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(json);

		JsonNode? rule = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
		return rule as JsonObject ?? throw NotAnObject();
	}

	/// <summary>
	/// Builds a comparison rule from a System.Text.Json node.
	/// </summary>
	/// <param name="rule">The rule, as an object node.</param>
	/// <returns>A deep copy of <paramref name="rule"/> as a <see cref="JsonObject"/> that has no parent, so it can be used in an input without sharing a tree with the caller.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="rule"/> is <see langword="null"/>.</exception>
	/// <exception cref="JsonException"><paramref name="rule"/> is not a JSON object.</exception>
	public static JsonObject From(JsonNode rule)
	{
		ArgumentNullException.ThrowIfNull(rule);
		return rule is JsonObject source ? (JsonObject)source.DeepClone() : throw NotAnObject();
	}

	private static JsonException NotAnObject()
		=> new("The comparison rule must be one JSON object.");
}

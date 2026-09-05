// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Newtonsoft.Json;

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Builds the <see cref="JObject"/> that carries a JSON Logic comparison rule in <see cref="TicketDedupInputV1.ComparisonRule"/> and <see cref="TicketDuplicateFindRequestV1.ComparisonRule"/>.
/// </summary>
/// <remarks>
/// <para>
/// A rule is a JSON object, and the Durable Task Framework serializes its inputs with Newtonsoft.Json, so the rule travels as a <see cref="JObject"/>. These helpers build one from JSON text
/// or from a System.Text.Json tree (the type the rest of the repository, and JSON Logic itself, uses) without letting the reader rewrite what looks like a date.
/// </para>
/// <para>
/// <b>Known limitation.</b> The framework's data converter reads dates (<c>DateParseHandling.DateTime</c>), so when an orchestration input is deserialized, a string literal in the rule
/// that looks like a date is normalized to UTC ISO-8601: <c>"2026-01-01T10:00:00+05:30"</c> becomes <c>"2026-01-01T04:30:00Z"</c> and <c>"/Date(1234)/"</c> becomes an ISO string. A number
/// is read as a floating-point value, so <c>1.10</c> becomes <c>1.1</c>. A rule built here keeps its literals only until it crosses that converter; no custom converter can prevent it, because
/// the framework's converter cannot be replaced. The activity request keeps whatever the input path produced, so the rule an activity evaluates is the normalized one. Compare dates as numbers
/// or in their normalized form, or put the literal in a field of the ticket instead of the rule.
/// </para>
/// </remarks>
public static class TicketComparisonRules
{
	/// <summary>
	/// Builds a comparison rule from JSON text.
	/// </summary>
	/// <param name="json">The rule as JSON text: an object such as <c>{"==": [{"var": "primary.short_description"}, {"var": "candidate.short_description"}]}</c>.</param>
	/// <returns>The rule as a <see cref="JObject"/> whose string literals are exactly as written, including those that look like dates.</returns>
	/// <remarks>
	/// <para>
	/// The text is read with <c>DateParseHandling.None</c>, which <see cref="JObject.Parse(string)"/> cannot be told to do. This only checks that the text is one JSON object; whether it is a
	/// valid JSON Logic rule is checked by <see cref="TicketDedupValidation"/>. See the known limitation in the remarks of <see cref="TicketComparisonRules"/>.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentException"><paramref name="json"/> is <see langword="null"/>, empty or white space.</exception>
	/// <exception cref="JsonReaderException"><paramref name="json"/> is not one JSON object.</exception>
	public static JObject Parse(string json)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(json);

		using StringReader text = new(json);
		using JsonTextReader reader = new(text) { DateParseHandling = DateParseHandling.None };
		JObject rule = JObject.Load(reader);

		// Reading on fails by itself when anything but whitespace and comments follows the object.
		while (reader.Read())
		{
		}

		return rule;
	}

	/// <summary>
	/// Builds a comparison rule from a System.Text.Json tree.
	/// </summary>
	/// <param name="rule">The rule, as an object node.</param>
	/// <returns>The rule as a <see cref="JObject"/> whose string literals are exactly as in <paramref name="rule"/>, including those that look like dates.</returns>
	/// <remarks>
	/// See the known limitation in the remarks of <see cref="TicketComparisonRules"/>.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="rule"/> is <see langword="null"/>.</exception>
	/// <exception cref="JsonReaderException"><paramref name="rule"/> is not a JSON object.</exception>
	public static JObject From(JsonNode rule)
	{
		ArgumentNullException.ThrowIfNull(rule);
		return Parse(rule.ToJsonString());
	}
}

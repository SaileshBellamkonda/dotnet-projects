// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;

namespace GoldBull.ServiceNow.Workflow.Planning;

/// <summary>
/// Parses a caller-supplied JsonLogic comparison rule, checks that it can be evaluated safely, and finds the ticket fields it reads.
/// </summary>
/// <remarks>
/// <para>
/// The rule is checked in three steps: it must parse as JSON (with a bounded depth) into an object with exactly one operator; it must parse as a JsonLogic rule on the engine it is given, which
/// rejects an unknown operator and a wrong number of arguments; and a walk of the tree finds every <c>var</c>, so that the step can fetch every field the rule reads. The walk fails
/// closed: whatever it cannot attribute to a named field sets <see cref="TicketRuleAnalysis.RequiresComparisonFields"/>, and the caller has to name the fields.
/// </para>
/// <para>
/// The rule reads <c>{ "primary": {...}, "candidate": {...}, "primaryGroup": "...", "candidateGroup": "..." }</c>. Anything else at the root of a <c>var</c> path is rejected, because it
/// would read null on both sides.
/// </para>
/// <para>
/// A rule is parsed once, into a <see cref="JsonLogicRule"/> of the engine that validated it, and evaluated for every pair with that parsed rule, so a custom operator that the engine knows
/// is evaluated like a built-in one.
/// </para>
/// </remarks>
internal sealed class TicketComparisonRule
{
	private const int MAX_RULE_DEPTH = 32;
	private const int MAX_REPORTED_LENGTH = 64;
	private const int MAX_PARSE_MESSAGE_LENGTH = 200;

	// Compact text, written the way the rule was most likely typed: the default encoder would turn a '+' of a regular expression into six characters.
	private static readonly JsonSerializerOptions _compactOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	private static readonly FrozenSet<string> _textOperators = new[] { "~=", "regex", "excludeLines", "includeLines", "extract", "extractAll", "replace" }.ToFrozenSet(StringComparer.Ordinal);

	// The first argument of each is read in the current context; the rest is read once for every element, with the element as the data.
	private static readonly FrozenSet<string> _elementContextOperators = new[] { "all", "some", "none", "map", "filter", "reduce" }.ToFrozenSet(StringComparer.Ordinal);

	private TicketComparisonRule(JsonNode node, JsonLogicRule parsed, TicketRuleAnalysis analysis)
	{
		Node = node;
		Parsed = parsed;
		Analysis = analysis;
	}

	/// <summary>
	/// Gets the rule as a JSON tree.
	/// </summary>
	/// <value>The rule as it was written. It is never modified.</value>
	public JsonNode Node { get; }

	/// <summary>
	/// Gets the rule parsed by the engine.
	/// </summary>
	/// <value>The rule, ready to be evaluated for every pair.</value>
	public JsonLogicRule Parsed { get; }

	/// <summary>
	/// Gets what the rule reads.
	/// </summary>
	/// <value>The analysis of the rule.</value>
	public TicketRuleAnalysis Analysis { get; }

	/// <summary>
	/// Parses and analyzes the rule of a request or an input.
	/// </summary>
	/// <param name="source">The rule as it travels in <see cref="TicketDedupInputV1.ComparisonRule"/>.</param>
	/// <param name="engine">The engine that parses the rule, and so decides which operators it may use.</param>
	/// <param name="rule">Receives the rule when it is valid.</param>
	/// <param name="error">Receives the problem when it is not.</param>
	/// <returns><see langword="true"/> when the rule can be used.</returns>
	/// <remarks>
	/// The rule is converted to its compact JSON text (<see cref="JsonNode.ToJsonString(JsonSerializerOptions?)"/> with the relaxed escaping, which writes <c>+</c>, <c>&lt;</c>, <c>&gt;</c>, <c>&amp;</c>, <c>'</c> and
	/// non-ASCII characters as they are, so a pattern does not grow when it is measured), which is what the length limit is measured on, and then checked exactly as JSON text is
	/// (see <see cref="TryCreate(string?, IJsonLogicEngine, out TicketComparisonRule?, out string?)"/>).
	/// </remarks>
	public static bool TryCreate(JsonObject? source, IJsonLogicEngine engine, [NotNullWhen(true)] out TicketComparisonRule? rule, [NotNullWhen(false)] out string? error)
	{
		if (source is null)
		{
			rule = null;
			error = "A comparison rule is required.";
			return false;
		}

		return TryCreate(source.ToJsonString(_compactOptions), engine, out rule, out error);
	}

	/// <summary>
	/// Parses and analyzes a rule.
	/// </summary>
	/// <param name="json">The rule as JSON text.</param>
	/// <param name="engine">The engine that parses the rule, and so decides which operators it may use.</param>
	/// <param name="rule">Receives the rule when it is valid.</param>
	/// <param name="error">Receives the problem when it is not.</param>
	/// <returns><see langword="true"/> when the rule can be used.</returns>
	public static bool TryCreate(string? json, IJsonLogicEngine engine, [NotNullWhen(true)] out TicketComparisonRule? rule, [NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(engine);
		rule = null;
		if (string.IsNullOrWhiteSpace(json))
		{
			error = "The comparison rule must not be empty.";
			return false;
		}

		if (json.Length > ServiceNowWorkflowConstants.MAX_RULE_LENGTH)
		{
			error = string.Create(CultureInfo.InvariantCulture, $"The comparison rule must not be longer than {ServiceNowWorkflowConstants.MAX_RULE_LENGTH} characters.");
			return false;
		}

		JsonNode? node;
		try
		{
			node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { MaxDepth = MAX_RULE_DEPTH });
		}
		catch (JsonException exception)
		{
			error = "The comparison rule is not valid JSON: " + Bound(exception.Message, MAX_PARSE_MESSAGE_LENGTH);
			return false;
		}

		if (node is not JsonObject { Count: 1 })
		{
			error = "The comparison rule must be a JSON object with exactly one operator, for example {\"==\": [{\"var\": \"primary.short_description\"}, {\"var\": \"candidate.short_description\"}]}.";
			return false;
		}

		if (!engine.TryParse(node, out JsonLogicRule? parsed, out JsonLogicException? parseError))
		{
			error = "The comparison rule is not a valid JsonLogic rule: " + Bound(parseError.Message, MAX_PARSE_MESSAGE_LENGTH);
			return false;
		}

		Walker walker = new();
		walker.Walk(node, innerContext: false);
		if (walker.Error is not null)
		{
			error = walker.Error;
			return false;
		}

		rule = new TicketComparisonRule(node, parsed, new TicketRuleAnalysis(walker.Fields, walker.Derived, walker.RequiresComparisonFields || parsed.ReadsDataDynamically, walker.UsesTextOperators || parsed.Operators.Any(static name => !JsonLogicEngine.Default.IsOperator(name))));
		error = null;
		return true;
	}

	/// <summary>
	/// Evaluates the rule for one pair.
	/// </summary>
	/// <param name="data">The pair, as <c>{ "primary", "candidate", "primaryGroup", "candidateGroup" }</c>.</param>
	/// <returns><see langword="true"/> when the rule's result is truthy.</returns>
	/// <exception cref="JsonLogicException">The rule cannot be evaluated for this data, for example a regular expression operator got a null input.</exception>
	public bool Evaluate(JsonObject data)
	{
		ArgumentNullException.ThrowIfNull(data);
		return Parsed.IsMatch(data);
	}

	private static string Bound(string text, int limit)
		=> text.Length > limit ? text[..limit] + "..." : text;

	private static string Show(string text) => Bound(text, MAX_REPORTED_LENGTH);

	/// <summary>
	/// Walks a rule tree and collects what it reads.
	/// </summary>
	private sealed class Walker
	{
		private readonly HashSet<string> _fieldSet = new(StringComparer.Ordinal);

		public List<string> Fields { get; } = [];

		public HashSet<string> Derived { get; } = new(StringComparer.Ordinal);

		public bool RequiresComparisonFields { get; private set; }

		public bool UsesTextOperators { get; private set; }

		public string? Error { get; private set; }

		public void Walk(JsonNode? node, bool innerContext)
		{
			if (Error is not null)
			{
				return;
			}

			switch (node)
			{
				case JsonObject operation:
					WalkOperation(operation, innerContext);
					break;
				case JsonArray list:
					foreach (JsonNode? element in list)
					{
						Walk(element, innerContext);
					}

					break;
			}
		}

		private void WalkOperation(JsonObject operation, bool innerContext)
		{
			if (operation.Count != 1)
			{
				Error = "Every object in the comparison rule must have exactly one operator.";
				return;
			}

			(string op, JsonNode? arguments) = operation.Single();
			if (_textOperators.Contains(op))
			{
				UsesTextOperators = true;
			}

			if (op == "var")
			{
				WalkVariable(arguments, innerContext);
			}
			else if (op is "missing" or "missing_some")
			{
				RequiresComparisonFields = true;
				Walk(arguments, innerContext);
			}
			else if (_elementContextOperators.Contains(op) && arguments is JsonArray { Count: >= 2 } list)
			{
				Walk(list[0], innerContext);
				Walk(list[1], innerContext: true);
				for (int index = 2; index < list.Count; index++)
				{
					// The initial value of a reduce is read in the current context.
					Walk(list[index], innerContext);
				}
			}
			else
			{
				Walk(arguments, _elementContextOperators.Contains(op) || innerContext);
			}
		}

		private void WalkVariable(JsonNode? arguments, bool innerContext)
		{
			string? path = null;
			List<JsonNode?> nested = [];
			switch (arguments)
			{
				case JsonValue value when value.TryGetValue(out string? text):
					path = text;
					break;
				case JsonArray { Count: > 0 } list:
					if (list[0] is JsonValue first && first.TryGetValue(out string? firstText))
					{
						path = firstText;
					}
					else
					{
						nested.Add(list[0]);
					}

					// The default value is a rule of its own.
					for (int index = 1; index < list.Count; index++)
					{
						nested.Add(list[index]);
					}

					break;
				case JsonObject or JsonArray:
					nested.Add(arguments);
					break;
			}

			if (path is null || innerContext)
			{
				// A path that is not a literal, a number (an index), or any path inside an element context cannot be attributed to a ticket field.
				RequiresComparisonFields = true;
			}
			else
			{
				Attribute(path);
			}

			foreach (JsonNode? child in nested)
			{
				Walk(child, innerContext);
			}
		}

		private void Attribute(string path)
		{
			if (path.Length == 0)
			{
				RequiresComparisonFields = true;
				return;
			}

			string[] segments = path.Split('.');
			switch (segments[0])
			{
				case ServiceNowWorkflowConstants.RULE_DATA_PRIMARY or ServiceNowWorkflowConstants.RULE_DATA_CANDIDATE:
					AttributeRecord(segments);
					break;
				case ServiceNowWorkflowConstants.RULE_DATA_PRIMARY_GROUP or ServiceNowWorkflowConstants.RULE_DATA_CANDIDATE_GROUP:
					if (segments.Length > 1)
					{
						Error = string.Create(CultureInfo.InvariantCulture, $"The comparison rule reads '{Show(path)}', but '{segments[0]}' is a text and has no members.");
					}

					break;
				default:
					Error = string.Create(CultureInfo.InvariantCulture, $"The comparison rule reads '{Show(path)}', which is not part of the comparison data; start a path with primary, candidate, primaryGroup or candidateGroup.");
					break;
			}
		}

		private void AttributeRecord(string[] segments)
		{
			if (segments.Length == 1)
			{
				// The whole record.
				RequiresComparisonFields = true;
				return;
			}

			if (segments[1] == ServiceNowWorkflowConstants.RULE_DATA_DERIVED)
			{
				if (segments.Length > 2)
				{
					Derived.Add(segments[2]);
				}

				return;
			}

			string field = string.Join('.', segments.Skip(1));
			if (_fieldSet.Add(field))
			{
				Fields.Add(field);
			}
		}
	}
}

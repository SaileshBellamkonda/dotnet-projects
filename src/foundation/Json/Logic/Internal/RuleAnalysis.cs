// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// What a parsed rule uses: its operators, the variables it reads and whether a custom operator reads the data.
/// </summary>
internal sealed class RuleAnalysis
{
	private readonly HashSet<string> _operators = new(StringComparer.Ordinal);
	private readonly List<JsonLogicVariable> _variables = [];

	private RuleAnalysis()
	{
	}

	/// <summary>Gets the canonical operator names the rule uses.</summary>
	/// <value>Each name once.</value>
	public IReadOnlySet<string> Operators => _operators;

	/// <summary>Gets the reads of the rule.</summary>
	/// <value>The reads in document order, an outer read before the reads nested in it.</value>
	public IReadOnlyList<JsonLogicVariable> Variables => _variables;

	/// <summary>Gets a value indicating whether the rule uses a custom operator that reads the data.</summary>
	/// <value><see langword="true"/> when it does.</value>
	public bool ReadsDataDynamically { get; private set; }

	/// <summary>
	/// Walks a rule.
	/// </summary>
	/// <param name="root">The rule.</param>
	/// <returns>The analysis.</returns>
	public static RuleAnalysis Of(LogicNode root)
	{
		RuleAnalysis analysis = new();
		analysis.Walk(root, inElement: false);
		return analysis;
	}

	// The rules of these arguments do not read the data of the rule: an item for the array operators and the key of sort, the
	// failure for the last of several arms of try. A custom operator can have an extension name, so those are asked for both.
	private static bool IsElementRule(LogicOperator definition, int index, int count)
		=> (index == 1 && definition.Name is "map" or "filter" or "all" or "some" or "none" or "reduce")
			|| (definition is { IsExtension: true, Name: "sort" } && index == 2)
			|| (definition is { IsExtension: true, Name: "try" } && index > 0 && index == count - 1);

	// A path is known when the rule writes it as text or a number; a rule that names no path reads the whole data.
	private static string? PathOf(IReadOnlyList<LogicNode> arguments)
	{
		if (arguments.Count == 0)
		{
			return string.Empty;
		}

		if (arguments[0] is not LiteralNode literal)
		{
			return null;
		}

		return literal.Value.Kind switch
		{
			LogicKind.Null or LogicKind.Undefined => string.Empty,
			LogicKind.String => literal.Value.Text,
			LogicKind.Number => LogicCoercion.NumberText(literal.Value.Numeric),
			_ => null,
		};
	}

	// The segments of val and exists make a path only when each is a written text or number that a dot can join.
	private static string? SegmentPathOf(IReadOnlyList<LogicNode> arguments)
	{
		string[] segments = new string[arguments.Count];
		for (int index = 0; index < segments.Length; index++)
		{
			string? segment = arguments[index] is LiteralNode literal
				? literal.Value.Kind switch
				{
					LogicKind.String => literal.Value.Text,
					LogicKind.Number => LogicCoercion.NumberText(literal.Value.Numeric),
					_ => null,
				}
				: null;
			if (string.IsNullOrEmpty(segment) || segment.Contains('.', StringComparison.Ordinal))
			{
				return null;
			}

			segments[index] = segment;
		}

		return string.Join('.', segments);
	}

	private void Walk(LogicNode node, bool inElement)
	{
		switch (node)
		{
			case ArrayNode array:
				foreach (LogicNode item in array.Items)
				{
					Walk(item, inElement);
				}

				break;

			case OperationNode operation:
				_ = _operators.Add(operation.Definition.Name);
				ReadsDataDynamically |= operation.Definition.ReadsData;
				if (operation.Definition.Name == "var")
				{
					_variables.Add(new JsonLogicVariable(PathOf(operation.Arguments), inElement));
				}
				else if (operation.Definition is { IsExtension: true, Name: "val" or "exists" })
				{
					_variables.Add(new JsonLogicVariable(SegmentPathOf(operation.Arguments), inElement));
				}

				for (int index = 0; index < operation.Arguments.Count; index++)
				{
					Walk(operation.Arguments[index], inElement || IsElementRule(operation.Definition, index, operation.Arguments.Count));
				}

				break;
		}
	}
}

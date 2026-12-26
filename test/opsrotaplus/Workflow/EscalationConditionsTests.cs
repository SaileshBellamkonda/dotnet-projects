// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Json.Logic;
using GoldBull.OpsRotaPlus.Workflow.Internal;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Tests how stored conditions of escalation levels and automation rules are evaluated against the alert data.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EscalationConditionsTests
{
	// The column default of both condition columns in the schema and of both create requests.
	[Fact]
	public void Evaluate_StoredDefault_Matches()
		=> Assert.Equal(EscalationConditionResult.Matched, Evaluate("""{"true": []}""", """{"priority": 1}"""));

	// A missing or empty condition restricts nothing.
	[Theory]
	[InlineData("null")]
	[InlineData("{}")]
	public void Evaluate_NoCondition_Matches(string condition)
		=> Assert.Equal(EscalationConditionResult.Matched, Evaluate(condition, """{"priority": 1}"""));

	[Theory]
	[InlineData("""{"priority": 1}""", nameof(EscalationConditionResult.Matched))]
	[InlineData("""{"priority": 2}""", nameof(EscalationConditionResult.NotMatched))]
	public void Evaluate_NormalRule_FollowsTheData(string data, string expected)
		=> Assert.Equal(expected, Evaluate("""{"==": [{"var": "priority"}, 1]}""", data).ToString());

	// The result is reported rather than thrown, because a level and a rule react to it differently.
	[Theory]
	[InlineData("""{"no_such_operator": []}""")]
	[InlineData("""{"==": [1, 1], "!=": [1, 1]}""")]
	[InlineData("""{"true": [false]}""")]
	public void Evaluate_BrokenRule_IsInvalid(string condition)
		=> Assert.Equal(EscalationConditionResult.Invalid, Evaluate(condition, """{"priority": 1}"""));

	// A host that evaluates its own rules with the shared engine must not see the added operator.
	[Fact]
	public void Evaluate_AddedOperator_IsNotInTheSharedEngine()
	{
		Evaluate("""{"true": []}""", "{}");

		Assert.False(JsonLogicEngine.Default.IsOperator("true"));
	}

	// The alert data itself is the root, so a path starts at its properties without a wrapper.
	[Fact]
	public void Evaluate_Variable_ReadsFromTheAlertDataRoot()
		=> Assert.Equal(
			EscalationConditionResult.Matched,
			Evaluate("""{"==": [{"var": "source.name"}, "disk"]}""", """{"source": {"name": "disk"}}"""));

	private static EscalationConditionResult Evaluate(string condition, string data)
		=> EscalationConditions.Evaluate(JsonNode.Parse(condition), JsonNode.Parse(data));
}

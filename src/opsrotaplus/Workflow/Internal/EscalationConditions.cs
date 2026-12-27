// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Json.Logic;

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>
/// Evaluates the JSON Logic conditions of escalation levels and automation rules.
/// </summary>
internal static class EscalationConditions
{
	// An own engine, so that the operator is not added to the engine a host uses.
	private static readonly JsonLogicEngine Engine = new([new TrueOperator()]);

	/// <summary>
	/// Evaluates a condition against the alert data.
	/// </summary>
	/// <param name="condition">The stored condition; <see langword="null"/> and an empty object match any data.</param>
	/// <param name="data">The alert data, which is the root that the condition reads.</param>
	/// <returns>Whether the condition matches, or <see cref="EscalationConditionResult.Invalid"/> when it cannot be evaluated.</returns>
	public static EscalationConditionResult Evaluate(JsonNode? condition, JsonNode? data)
	{
		if (condition is null or JsonObject { Count: 0 })
		{
			return EscalationConditionResult.Matched;
		}

		// The engine reads an object with several keys as a literal, which is truthy and would match any data.
		if (condition is JsonObject { Count: > 1 })
		{
			return EscalationConditionResult.Invalid;
		}

		try
		{
			return Engine.Parse(condition).IsMatch(data)
				? EscalationConditionResult.Matched
				: EscalationConditionResult.NotMatched;
		}
		catch (JsonLogicException)
		{
			return EscalationConditionResult.Invalid;
		}
	}

	// The stored default condition is {"true": []}, which JSON Logic itself does not define.
	private sealed class TrueOperator : IJsonLogicOperator
	{
		public string Name => "true";

		public int MaxArguments => 0;

		public JsonNode? Evaluate(JsonLogicArguments arguments)
			=> JsonValue.Create(true);
	}
}

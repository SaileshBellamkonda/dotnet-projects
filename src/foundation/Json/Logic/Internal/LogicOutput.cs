// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// Builds the nodes an evaluation hands out. A node never shares a part with the data or the rule.
/// </summary>
internal static class LogicOutput
{
	/// <summary>
	/// Copies a value to a new node.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <param name="evaluation">The state of the evaluation, which pays for every node.</param>
	/// <returns>A node without a parent, or <see langword="null"/> for the null value.</returns>
	/// <exception cref="JsonLogicException">Thrown when the copy exceeds a limit.</exception>
	public static JsonNode? ToNode(LogicValue value, LogicEvaluation evaluation)
	{
		evaluation.Charge();
		RuntimeHelpers.EnsureSufficientExecutionStack();
		switch (value.Kind)
		{
			case LogicKind.Boolean:
				return JsonValue.Create(value.Boolean);

			case LogicKind.Number:
				return value.NumberSource is { } source ? source.DeepClone() : value.Numeric is { IsFinite: true } number ? JsonValue.Create(number.Value) : null;

			case LogicKind.String:
				return JsonValue.Create(value.Text);

			case LogicKind.Array:
				JsonArray array = [];
				int count = value.Count;
				for (int index = 0; index < count; index++)
				{
					array.Add(ToNode(value[index], evaluation));
				}

				return array;

			case LogicKind.Object:
				JsonObject members = [];
				foreach ((string name, LogicValue member) in value.Members)
				{
					members.Add(name, ToNode(member, evaluation));
				}

				return members;

			default:
				return null;
		}
	}
}

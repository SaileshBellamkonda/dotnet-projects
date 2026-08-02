// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// Reads the arguments of an operator, most of which are optional.
/// </summary>
internal static class Operands
{
	/// <summary>
	/// Evaluates one argument.
	/// </summary>
	/// <param name="arguments">The argument rules.</param>
	/// <param name="index">The zero-based position.</param>
	/// <param name="evaluation">The state of the evaluation.</param>
	/// <returns>The value, or undefined when the rule has no argument at that position.</returns>
	public static LogicValue At(LogicNode[] arguments, int index, LogicEvaluation evaluation)
		=> index < arguments.Length ? arguments[index].Evaluate(evaluation) : LogicValue.Undefined;
}

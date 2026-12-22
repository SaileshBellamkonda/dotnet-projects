// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The extension operators on numbers: <c>abs</c>, <c>round</c>, <c>ceil</c> and <c>floor</c>.
/// </summary>
/// <remarks>
/// <para>
/// An array or an object is refused. Any other value converts to a number as for the other numeric operators, and NaN and the
/// infinities pass through.
/// </para>
/// </remarks>
internal static class ExtensionMathOperators
{
	// The most digits after the point that decimal holds.
	private const int MAX_DIGITS = 28;

	public static LogicValue Abs(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicNumeric number = Number("abs", arguments[0], evaluation);
		return LogicValue.From(number.Kind switch
		{
			LogicNumericKind.Finite => LogicNumeric.From(Math.Abs(number.Value)),
			LogicNumericKind.NegativeInfinity => LogicNumeric.PositiveInfinity,
			_ => number,
		});
	}

	public static LogicValue Ceil(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicNumeric number = Number("ceil", arguments[0], evaluation);
		return LogicValue.From(number.IsFinite ? LogicNumeric.From(decimal.Ceiling(number.Value)) : number);
	}

	public static LogicValue Floor(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicNumeric number = Number("floor", arguments[0], evaluation);
		return LogicValue.From(number.IsFinite ? LogicNumeric.From(decimal.Floor(number.Value)) : number);
	}

	// A tie goes away from zero, so -2.5 gives -3 where the JavaScript Math.round gives -2.
	public static LogicValue Round(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicNumeric number = Number("round", arguments[0], evaluation);
		int digits = 0;
		if (arguments.Length > 1)
		{
			LogicNumeric asked = Number("round", arguments[1], evaluation);
			digits = asked.IsFinite && decimal.Truncate(asked.Value) is >= 0m and <= MAX_DIGITS and decimal whole
				? (int)whole
				: throw new JsonLogicException("The operator \"round\" takes from 0 to 28 digits.");
		}

		return LogicValue.From(number.IsFinite ? LogicNumeric.From(Math.Round(number.Value, digits, MidpointRounding.AwayFromZero)) : number);
	}

	// An array is refused before it is converted, which would read it as its text.
	private static LogicNumeric Number(string name, LogicNode argument, LogicEvaluation evaluation)
	{
		LogicValue value = argument.Evaluate(evaluation);
		return value.Kind is LogicKind.Array or LogicKind.Object
			? throw new JsonLogicException($"The operator \"{name}\" does not take an array or an object.")
			: LogicCoercion.ToNumeric(value, evaluation);
	}
}

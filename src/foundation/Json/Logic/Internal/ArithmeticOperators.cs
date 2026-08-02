// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The arithmetic operators. A result that is not a finite number is null where it leaves the rule.
/// </summary>
internal static class ArithmeticOperators
{
	// Every argument is read as the leading decimal number of its text.
	public static LogicValue Add(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicNumeric sum = LogicNumeric.From(0m);
		foreach (LogicNode argument in arguments)
		{
			sum = LogicArithmetic.Add(sum, LogicCoercion.ParseFloat(argument.Evaluate(evaluation), evaluation));
		}

		return LogicValue.From(sum);
	}

	public static LogicValue Multiply(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		if (arguments.Length == 1)
		{
			return arguments[0].Evaluate(evaluation);
		}

		LogicNumeric product = LogicCoercion.ParseFloat(arguments[0].Evaluate(evaluation), evaluation);
		for (int index = 1; index < arguments.Length; index++)
		{
			product = LogicArithmetic.Multiply(product, LogicCoercion.ParseFloat(arguments[index].Evaluate(evaluation), evaluation));
		}

		return LogicValue.From(product);
	}

	public static LogicValue Subtract(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicNumeric first = Number(arguments, 0, evaluation);
		return LogicValue.From(arguments.Length < 2
			? LogicArithmetic.Negate(first)
			: LogicArithmetic.Add(first, LogicArithmetic.Negate(Number(arguments, 1, evaluation))));
	}

	public static LogicValue Divide(LogicNode[] arguments, LogicEvaluation evaluation)
		=> LogicValue.From(LogicArithmetic.Divide(Number(arguments, 0, evaluation), Number(arguments, 1, evaluation)));

	public static LogicValue Remainder(LogicNode[] arguments, LogicEvaluation evaluation)
		=> LogicValue.From(LogicArithmetic.Remainder(Number(arguments, 0, evaluation), Number(arguments, 1, evaluation)));

	public static LogicValue Max(LogicNode[] arguments, LogicEvaluation evaluation)
		=> Extreme(arguments, evaluation, greatest: true);

	public static LogicValue Min(LogicNode[] arguments, LogicEvaluation evaluation)
		=> Extreme(arguments, evaluation, greatest: false);

	private static LogicNumeric Number(LogicNode[] arguments, int index, LogicEvaluation evaluation)
		=> LogicCoercion.ToNumeric(Operands.At(arguments, index, evaluation), evaluation);

	// Any argument that is not a number gives NaN; no argument gives minus or plus infinity.
	private static LogicValue Extreme(LogicNode[] arguments, LogicEvaluation evaluation, bool greatest)
	{
		LogicNumeric result = greatest ? LogicNumeric.NegativeInfinity : LogicNumeric.PositiveInfinity;
		bool isNaN = false;
		for (int index = 0; index < arguments.Length; index++)
		{
			LogicNumeric number = Number(arguments, index, evaluation);
			if (number.Kind == LogicNumericKind.NaN)
			{
				isNaN = true;
			}
			else if (number.CompareTo(result) is { } order && (greatest ? order > 0 : order < 0))
			{
				result = number;
			}
		}

		return LogicValue.From(isNaN ? LogicNumeric.NaN : result);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The operators on texts: <c>cat</c>, <c>substr</c> and <c>in</c>.
/// </summary>
internal static class StringOperators
{
	// Null and undefined are written as nothing.
	public static LogicValue Cat(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		StringBuilder text = new();
		foreach (LogicNode argument in arguments)
		{
			LogicValue value = argument.Evaluate(evaluation);
			if (!value.IsNullish)
			{
				string part = LogicCoercion.ToText(value, evaluation);
				evaluation.Charge(part.Length);
				_ = text.Append(part);
			}
		}

		return LogicValue.From(text.ToString());
	}

	// The source is read as text and the positions as whole numbers; a negative start counts from the end and a negative
	// length drops that many characters from the end.
	public static LogicValue Substr(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		string source = LogicCoercion.ToText(Operands.At(arguments, 0, evaluation), evaluation);
		evaluation.Charge(source.Length);
		decimal start = LogicArithmetic.ToInteger(LogicCoercion.ToNumeric(Operands.At(arguments, 1, evaluation), evaluation));
		LogicValue length = Operands.At(arguments, 2, evaluation);
		LogicNumeric lengthNumber = LogicCoercion.ToNumeric(length, evaluation);

		int from = (int)(start < 0m ? Math.Max(source.Length + start, 0m) : Math.Min(start, source.Length));
		string rest = source[from..];
		if (lengthNumber.CompareTo(LogicNumeric.From(0m)) < 0)
		{
			return LogicValue.From(rest[..(int)Math.Clamp(rest.Length + LogicArithmetic.ToInteger(lengthNumber), 0m, rest.Length)]);
		}

		return LogicValue.From(length.Kind == LogicKind.Undefined
			? rest
			: rest[..(int)Math.Clamp(LogicArithmetic.ToInteger(lengthNumber), 0m, rest.Length)]);
	}

	// A falsy, numeric, boolean or object haystack gives false; a text contains the text of the needle and an array an equal item.
	public static LogicValue In(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicValue needle = Operands.At(arguments, 0, evaluation);
		LogicValue haystack = Operands.At(arguments, 1, evaluation);
		if (!LogicCoercion.IsTruthy(haystack))
		{
			return LogicValue.From(false);
		}

		switch (haystack.Kind)
		{
			case LogicKind.String:
				evaluation.Charge(haystack.Text.Length);
				return LogicValue.From(haystack.Text.Contains(LogicCoercion.ToText(needle, evaluation), StringComparison.Ordinal));

			case LogicKind.Array:
				int count = haystack.Count;
				for (int index = 0; index < count; index++)
				{
					if (LogicEquality.IsStrictlyEqual(needle, haystack[index], evaluation))
					{
						return LogicValue.From(true);
					}
				}

				return LogicValue.From(false);

			default:
				return LogicValue.From(false);
		}
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// Converts values the way JavaScript does: to a truth value, to a number and to a text.
/// </summary>
internal static class LogicCoercion
{
	private const NumberStyles DECIMAL_STYLES = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;

	/// <summary>
	/// Determines whether a value is truthy as JSON Logic defines it.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns>
	/// <see langword="false"/> for null, undefined, false, zero, NaN, an empty text and an empty array; an object is truthy.
	/// </returns>
	public static bool IsTruthy(LogicValue value)
		=> value.Kind switch
		{
			LogicKind.Boolean => value.Boolean,
			LogicKind.Number => IsTruthyNumber(value),
			LogicKind.String => value.Text.Length > 0,
			LogicKind.Array => value.Count > 0,
			LogicKind.Object => true,
			_ => false,
		};

	/// <summary>
	/// Converts a value to a number as the JavaScript function <c>parseFloat</c> does.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <param name="evaluation">The state of the evaluation, which pays for the text of an array or object.</param>
	/// <returns>
	/// The leading decimal number of the text of the value, or infinity for <c>Infinity</c>; NaN when the text does not start
	/// with a number, as for null, true, an empty text and an object.
	/// </returns>
	/// <exception cref="JsonLogicException">Thrown when the number is outside the range of the engine.</exception>
	public static LogicNumeric ParseFloat(LogicValue value, LogicEvaluation evaluation)
	{
		if (value.Kind == LogicKind.Number)
		{
			return value.Numeric;
		}

		string text = ToText(value, evaluation).TrimStart();
		if (value.Kind == LogicKind.String)
		{
			evaluation.Charge(text.Length);
		}

		int index = text.Length > 0 && text[0] is '+' or '-' ? 1 : 0;
		if (text.AsSpan(index).StartsWith("Infinity", StringComparison.Ordinal))
		{
			return text[0] == '-' ? LogicNumeric.NegativeInfinity : LogicNumeric.PositiveInfinity;
		}

		int digits = Digits(text, ref index);
		if (index < text.Length && text[index] == '.')
		{
			index++;
			digits += Digits(text, ref index);
		}

		if (digits == 0)
		{
			return LogicNumeric.NaN;
		}

		int mantissa = index;
		if (index < text.Length && text[index] is 'e' or 'E')
		{
			index++;
			index += index < text.Length && text[index] is '+' or '-' ? 1 : 0;
			index = Digits(text, ref index) == 0 ? mantissa : index;
		}

		return decimal.TryParse(text.AsSpan(0, index), DECIMAL_STYLES, CultureInfo.InvariantCulture, out decimal number)
			? LogicNumeric.From(number)
			: throw new JsonLogicException("A number in a text is outside the range of the engine.");
	}

	private static int Digits(string text, ref int index)
	{
		int start = index;
		while (index < text.Length && char.IsAsciiDigit(text[index]))
		{
			index++;
		}

		return index - start;
	}

	// A data number outside the range of the engine is not zero, so it needs no conversion to be truthy.
	private static bool IsTruthyNumber(LogicValue value)
		=> value.NumberSource is { } source && !LogicNumber.TryRead(source, out _)
			|| value.Numeric is { Kind: LogicNumericKind.PositiveInfinity or LogicNumericKind.NegativeInfinity } or { Kind: LogicNumericKind.Finite, Value: not 0m };

	/// <summary>
	/// Converts a value to a number as the JavaScript function <c>Number</c> does.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <param name="evaluation">The state of the evaluation, which pays for the text of an array or object.</param>
	/// <returns>
	/// The number. Null, false and a blank text are zero, true is one, an array is the number of its text, and what is not a
	/// number is NaN.
	/// </returns>
	/// <exception cref="JsonLogicException">Thrown when a number is outside the range of the engine.</exception>
	public static LogicNumeric ToNumeric(LogicValue value, LogicEvaluation evaluation)
		=> value.Kind switch
		{
			LogicKind.Null => LogicNumeric.From(0m),
			LogicKind.Boolean => LogicNumeric.From(value.Boolean ? 1m : 0m),
			LogicKind.Number => value.Numeric,
			LogicKind.String => ParseNumber(Paid(value.Text, evaluation)),
			LogicKind.Array or LogicKind.Object => ParseNumber(ToText(value, evaluation)),
			_ => LogicNumeric.NaN,
		};

	/// <summary>
	/// Converts a value to a text as the JavaScript function <c>String</c> does.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <param name="evaluation">The state of the evaluation, which pays for the text.</param>
	/// <returns>
	/// The text. Null is <c>null</c>, the items of an array are joined with commas (a null item is empty), an object is
	/// <c>[object Object]</c>, and a number is written without trailing zeros.
	/// </returns>
	/// <exception cref="JsonLogicException">Thrown when the text exceeds a limit.</exception>
	public static string ToText(LogicValue value, LogicEvaluation evaluation)
	{
		if (value.Kind == LogicKind.String)
		{
			return value.Text;
		}

		StringBuilder text = new();
		Append(text, value, nested: false, evaluation);
		return text.ToString();
	}

	private static void Append(StringBuilder text, LogicValue value, bool nested, LogicEvaluation evaluation)
	{
		evaluation.Charge();
		RuntimeHelpers.EnsureSufficientExecutionStack();
		switch (value.Kind)
		{
			case LogicKind.Null or LogicKind.Undefined:
				_ = nested ? text : text.Append(value.Kind == LogicKind.Null ? "null" : "undefined");
				break;

			case LogicKind.Boolean:
				_ = text.Append(value.Boolean ? "true" : "false");
				break;

			case LogicKind.Number:
				_ = text.Append(NumberText(value.Numeric));
				break;

			case LogicKind.String:
				evaluation.Charge(value.Text.Length);
				_ = text.Append(value.Text);
				break;

			case LogicKind.Array:
				int count = value.Count;
				for (int index = 0; index < count; index++)
				{
					if (index > 0)
					{
						_ = text.Append(',');
					}

					Append(text, value[index], nested: true, evaluation);
				}

				break;

			default:
				_ = text.Append("[object Object]");
				break;
		}
	}

	public static string NumberText(LogicNumeric number)
		=> number.Kind switch
		{
			LogicNumericKind.NaN => "NaN",
			LogicNumericKind.PositiveInfinity => "Infinity",
			LogicNumericKind.NegativeInfinity => "-Infinity",
			_ => JavaScriptNumber(number.Value),
		};

	// JavaScript writes no trailing zeros, and an exponent for very large and very small numbers.
	private static string JavaScriptNumber(decimal number)
	{
		if (number == 0m)
		{
			return "0";
		}

		decimal size = Math.Abs(number);
		string format = size is >= 1e21m or < 0.000001m ? "0.############################e+0" : "0.############################";
		return number.ToString(format, CultureInfo.InvariantCulture);
	}

	private static string Paid(string text, LogicEvaluation evaluation)
	{
		evaluation.Charge(text.Length);
		return text;
	}

	// The number of a text as JavaScript reads it. A decimal number outside the range of the engine is an error.
	private static LogicNumeric ParseNumber(string text)
	{
		string trimmed = text.Trim();
		if (trimmed.Length == 0)
		{
			return LogicNumeric.From(0m);
		}

		switch (trimmed)
		{
			case "Infinity" or "+Infinity":
				return LogicNumeric.PositiveInfinity;

			case "-Infinity":
				return LogicNumeric.NegativeInfinity;
		}

		if (trimmed.Length > 2 && trimmed[0] == '0' && char.ToLowerInvariant(trimmed[1]) is 'x' or 'o' or 'b')
		{
			return ParseRadix(trimmed);
		}

		return !IsDecimalLiteral(trimmed)
			? LogicNumeric.NaN
			: decimal.TryParse(trimmed, DECIMAL_STYLES, CultureInfo.InvariantCulture, out decimal number)
				? LogicNumeric.From(number)
				: throw new JsonLogicException("A number in a text is outside the range of the engine.");
	}

	private static LogicNumeric ParseRadix(string text)
	{
		int radix = char.ToLowerInvariant(text[1]) switch { 'x' => 16, 'o' => 8, _ => 2 };
		decimal number = 0m;
		foreach (char digit in text.AsSpan(2))
		{
			int value = digit is >= '0' and <= '9' ? digit - '0' : char.ToLowerInvariant(digit) is >= 'a' and <= 'f' ? char.ToLowerInvariant(digit) - 'a' + 10 : radix;
			if (value >= radix)
			{
				return LogicNumeric.NaN;
			}

			number = (number * radix) + value;
		}

		return LogicNumeric.From(number);
	}

	// An optional sign, digits with an optional point (at least one digit), and an optional exponent.
	private static bool IsDecimalLiteral(string text)
	{
		int index = text[0] is '+' or '-' ? 1 : 0;
		int digits = 0;
		while (index < text.Length && char.IsAsciiDigit(text[index]))
		{
			index++;
			digits++;
		}

		if (index < text.Length && text[index] == '.')
		{
			index++;
			while (index < text.Length && char.IsAsciiDigit(text[index]))
			{
				index++;
				digits++;
			}
		}

		if (digits == 0)
		{
			return false;
		}

		if (index < text.Length && text[index] is 'e' or 'E')
		{
			index++;
			if (index < text.Length && text[index] is '+' or '-')
			{
				index++;
			}

			int exponent = 0;
			while (index < text.Length && char.IsAsciiDigit(text[index]))
			{
				index++;
				exponent++;
			}

			if (exponent == 0)
			{
				return false;
			}
		}

		return index == text.Length;
	}
}

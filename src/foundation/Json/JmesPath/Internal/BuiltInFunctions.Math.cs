// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Json.JmesPath.Internal;

/// <content>
/// The number functions that are extensions of this engine: <c>round</c>, <c>pow</c> and <c>sqrt</c>.
/// </content>
internal static partial class BuiltInFunctions
{
	// decimal.MaxValue is 29 digits before the point, and it has at most 28 places behind it.
	private const string LARGEST_DIGITS = "79228162514264337593543950335";
	private const int MAX_PLACES = 28;

	// Rounds the digit text, so that round(1.005, 2) is 1.01 although the nearest double lies below 1.005. A tie goes
	// away from zero.
	private static Value Round(FunctionCall call)
	{
		JsonNumber.Parts number = JsonNumber.Split(NumberText(call, 0));
		int places = call.Count > 1 ? Places(call) : 0;

		// The digits without trailing zeros compare as the numbers do at the same scale.
		if (number.Scale > LARGEST_DIGITS.Length
			|| (number.Scale == LARGEST_DIGITS.Length && string.CompareOrdinal(number.Digits, LARGEST_DIGITS) > 0))
		{
			throw JmesPathErrors.InvalidValue("The function 'round' takes a number within the range of a decimal.");
		}

		// How many of the digits stay. Below none, the number is less than half of the place it is rounded to.
		long kept = number.Scale + places;
		if (number.Sign == 0 || kept < 0)
		{
			return Value.Number("0");
		}

		int count = (int)Math.Min(kept, number.Digits.Length);
		string digits = number.Digits[..count];
		long scale = number.Scale;
		if (count < number.Digits.Length && number.Digits[count] >= '5')
		{
			// One more in the last place that stays; a carry out of the first digit moves the point.
			int last = digits.AsSpan().LastIndexOfAnyExcept('9');
			if (last < 0)
			{
				digits = "1";
				scale++;
			}
			else
			{
				digits = string.Concat(digits.AsSpan(0, last), [(char)(digits[last] + 1)]);
			}
		}

		return Produced(call, number.Sign, digits.TrimEnd('0'), scale);
	}

	private static int Places(FunctionCall call)
	{
		JsonNumber.Parts places = JsonNumber.Split(NumberText(call, 1));

		// Two digits before the point are enough for 28.
		if (places.Digits.Length <= places.Scale && places.Scale <= 2)
		{
			int magnitude = places.Sign == 0 ? 0 : int.Parse(places.Digits.PadRight((int)places.Scale, '0'), CultureInfo.InvariantCulture);
			if (magnitude <= MAX_PLACES)
			{
				return places.Sign * magnitude;
			}
		}

		throw JmesPathErrors.InvalidValue("The function 'round' takes a whole number of places from -28 to 28.");
	}

	// Writes 0.digits times ten to the power scale, without an exponent. Both are bounded by the checks of Round.
	private static Value Produced(FunctionCall call, int sign, string digits, long scale)
	{
		if (digits.Length == 0)
		{
			return Value.Number("0");
		}

		int point = (int)scale;
		string magnitude = point <= 0 ? "0." + new string('0', -point) + digits
			: point >= digits.Length ? digits + new string('0', point - digits.Length)
			: digits[..point] + "." + digits[point..];
		call.Evaluator.Charge(magnitude.Length);
		return Value.Number(sign < 0 ? "-" + magnitude : magnitude);
	}

	// Computed in double, as the arithmetic operators are.
	private static Value Power(FunctionCall call)
		=> Evaluator.Computed(Math.Pow(Operand(call, 0), Operand(call, 1)));

	private static Value SquareRoot(FunctionCall call)
		=> Evaluator.Computed(Math.Sqrt(Operand(call, 0)));

	private static double Operand(FunctionCall call, int index)
		=> call.Evaluator.Operand(Value.Number(NumberText(call, index)));

	// Taking a number apart or parsing it reads its text several times over, so its whole length is paid for first.
	private static string NumberText(FunctionCall call, int index)
	{
		string text = call.Number(index);
		call.Evaluator.Charge(text.Length);
		return text;
	}
}

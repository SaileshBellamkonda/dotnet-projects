// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// Arithmetic on <see cref="LogicNumeric"/> as JavaScript does it, with NaN and the infinities.
/// </summary>
/// <remarks>
/// <para>
/// A result that does not fit <see cref="decimal"/> raises <see cref="OverflowException"/>, which the evaluation reports as a
/// <see cref="JsonLogicException"/>.
/// </para>
/// </remarks>
internal static class LogicArithmetic
{
	public static LogicNumeric Add(LogicNumeric left, LogicNumeric right)
	{
		if (left.Kind == LogicNumericKind.NaN || right.Kind == LogicNumericKind.NaN)
		{
			return LogicNumeric.NaN;
		}

		if (left.IsFinite && right.IsFinite)
		{
			return LogicNumeric.From(left.Value + right.Value);
		}

		return left.IsFinite ? right : right.IsFinite || left.Kind == right.Kind ? left : LogicNumeric.NaN;
	}

	public static LogicNumeric Negate(LogicNumeric value)
		=> value.Kind switch
		{
			LogicNumericKind.Finite => LogicNumeric.From(-value.Value),
			LogicNumericKind.PositiveInfinity => LogicNumeric.NegativeInfinity,
			LogicNumericKind.NegativeInfinity => LogicNumeric.PositiveInfinity,
			_ => value,
		};

	public static LogicNumeric Multiply(LogicNumeric left, LogicNumeric right)
	{
		if (left.Kind == LogicNumericKind.NaN || right.Kind == LogicNumericKind.NaN)
		{
			return LogicNumeric.NaN;
		}

		if (left.IsFinite && right.IsFinite)
		{
			return LogicNumeric.From(left.Value * right.Value);
		}

		int sign = Sign(left) * Sign(right);
		return sign == 0 ? LogicNumeric.NaN : Infinity(sign);
	}

	public static LogicNumeric Divide(LogicNumeric left, LogicNumeric right)
	{
		if (left.Kind == LogicNumericKind.NaN || right.Kind == LogicNumericKind.NaN || (!left.IsFinite && !right.IsFinite))
		{
			return LogicNumeric.NaN;
		}

		if (right.IsFinite && right.Value == 0m)
		{
			return left.IsFinite && left.Value == 0m ? LogicNumeric.NaN : Infinity(Sign(left));
		}

		return left.IsFinite ? right.IsFinite ? LogicNumeric.From(left.Value / right.Value) : LogicNumeric.From(0m) : Infinity(Sign(left) * Sign(right));
	}

	public static LogicNumeric Remainder(LogicNumeric left, LogicNumeric right)
	{
		if (left.Kind == LogicNumericKind.NaN || right.Kind == LogicNumericKind.NaN || !left.IsFinite || (right.IsFinite && right.Value == 0m))
		{
			return LogicNumeric.NaN;
		}

		return right.IsFinite ? LogicNumeric.From(left.Value % right.Value) : left;
	}

	/// <summary>
	/// Truncates a number to a whole number, as the JavaScript conversion to an integer does.
	/// </summary>
	/// <param name="value">The number.</param>
	/// <returns>NaN gives 0, an infinity gives the largest or smallest <see cref="decimal"/>.</returns>
	public static decimal ToInteger(LogicNumeric value)
		=> value.Kind switch
		{
			LogicNumericKind.Finite => decimal.Truncate(value.Value),
			LogicNumericKind.PositiveInfinity => decimal.MaxValue,
			LogicNumericKind.NegativeInfinity => decimal.MinValue,
			_ => 0m,
		};

	private static int Sign(LogicNumeric value)
		=> value.Kind switch
		{
			LogicNumericKind.PositiveInfinity => 1,
			LogicNumericKind.NegativeInfinity => -1,
			_ => decimal.Sign(value.Value),
		};

	private static LogicNumeric Infinity(int sign)
		=> sign < 0 ? LogicNumeric.NegativeInfinity : LogicNumeric.PositiveInfinity;
}

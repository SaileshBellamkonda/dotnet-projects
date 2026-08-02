// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The kind of a <see cref="LogicNumeric"/>.
/// </summary>
internal enum LogicNumericKind : byte
{
	/// <summary>A number that <see cref="decimal"/> holds.</summary>
	Finite = 0,

	/// <summary>The JavaScript value that is not a number.</summary>
	NaN = 1,

	/// <summary>The JavaScript infinity.</summary>
	PositiveInfinity = 2,

	/// <summary>The negative JavaScript infinity.</summary>
	NegativeInfinity = 3,
}

/// <summary>
/// A number as an evaluation sees it: a <see cref="decimal"/>, or one of the three values JavaScript adds to its numbers.
/// </summary>
/// <remarks>
/// <para>
/// The three values exist only while a rule is evaluated; a result that is one of them is null.
/// </para>
/// </remarks>
/// <param name="Value">The number, zero unless the kind is <see cref="LogicNumericKind.Finite"/>.</param>
/// <param name="Kind">The kind.</param>
internal readonly record struct LogicNumeric(decimal Value, LogicNumericKind Kind)
{
	/// <summary>Gets the value that is not a number.</summary>
	/// <value>NaN.</value>
	public static LogicNumeric NaN => new(0m, LogicNumericKind.NaN);

	/// <summary>Gets the infinity.</summary>
	/// <value>Positive infinity.</value>
	public static LogicNumeric PositiveInfinity => new(0m, LogicNumericKind.PositiveInfinity);

	/// <summary>Gets the negative infinity.</summary>
	/// <value>Negative infinity.</value>
	public static LogicNumeric NegativeInfinity => new(0m, LogicNumericKind.NegativeInfinity);

	/// <summary>Gets a value indicating whether the number is not NaN and not an infinity.</summary>
	/// <value><see langword="true"/> for a <see cref="decimal"/>.</value>
	public bool IsFinite => Kind == LogicNumericKind.Finite;

	/// <summary>
	/// Creates a finite number.
	/// </summary>
	/// <param name="value">The number.</param>
	/// <returns>The number.</returns>
	public static LogicNumeric From(decimal value)
		=> new(value, LogicNumericKind.Finite);

	/// <summary>
	/// Orders two numbers.
	/// </summary>
	/// <param name="other">The number to compare with.</param>
	/// <returns>A negative number, zero or a positive number; <see langword="null"/> when either is NaN, which compares false.</returns>
	public int? CompareTo(LogicNumeric other)
	{
		if (Kind == LogicNumericKind.NaN || other.Kind == LogicNumericKind.NaN)
		{
			return null;
		}

		int left = Rank(Kind);
		int right = Rank(other.Kind);
		return left != 0 || right != 0 ? left.CompareTo(right) : Value.CompareTo(other.Value);
	}

	private static int Rank(LogicNumericKind kind)
		=> kind switch
		{
			LogicNumericKind.PositiveInfinity => 1,
			LogicNumericKind.NegativeInfinity => -1,
			_ => 0,
		};
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The equality operators.
/// </summary>
/// <remarks>
/// <para>
/// <c>==</c> is the loose equality of JavaScript, and <c>===</c> converts nothing. Unlike in JavaScript, two arrays or two
/// objects are equal when their content is.
/// </para>
/// </remarks>
internal static class LogicEquality
{
	public static LogicValue Equal(LogicNode[] arguments, LogicEvaluation evaluation)
		=> LogicValue.From(IsLooselyEqual(Operands.At(arguments, 0, evaluation), Operands.At(arguments, 1, evaluation), evaluation));

	public static LogicValue NotEqual(LogicNode[] arguments, LogicEvaluation evaluation)
		=> LogicValue.From(!IsLooselyEqual(Operands.At(arguments, 0, evaluation), Operands.At(arguments, 1, evaluation), evaluation));

	public static LogicValue StrictEqual(LogicNode[] arguments, LogicEvaluation evaluation)
		=> LogicValue.From(IsStrictlyEqual(Operands.At(arguments, 0, evaluation), Operands.At(arguments, 1, evaluation), evaluation));

	public static LogicValue StrictNotEqual(LogicNode[] arguments, LogicEvaluation evaluation)
		=> LogicValue.From(!IsStrictlyEqual(Operands.At(arguments, 0, evaluation), Operands.At(arguments, 1, evaluation), evaluation));

	/// <summary>
	/// Compares two values without converting either; arrays and objects are compared by their content.
	/// </summary>
	/// <param name="left">The first value.</param>
	/// <param name="right">The second value.</param>
	/// <param name="evaluation">The state of the evaluation, which pays for every item compared.</param>
	/// <returns><see langword="true"/> when the values are equal. NaN is not equal to anything.</returns>
	/// <exception cref="JsonLogicException">Thrown when the comparison exceeds a limit or reads a number outside the range.</exception>
	public static bool IsStrictlyEqual(LogicValue left, LogicValue right, LogicEvaluation evaluation)
	{
		evaluation.Charge();
		if (left.Kind != right.Kind)
		{
			return false;
		}

		RuntimeHelpers.EnsureSufficientExecutionStack();
		switch (left.Kind)
		{
			case LogicKind.Boolean:
				return left.Boolean == right.Boolean;

			case LogicKind.Number:
				return left.Numeric.CompareTo(right.Numeric) == 0;

			case LogicKind.String:
				return TextsEqual(left.Text, right.Text, evaluation);

			case LogicKind.Array:
				int count = left.Count;
				if (count != right.Count)
				{
					return false;
				}

				for (int index = 0; index < count; index++)
				{
					if (!IsStrictlyEqual(left[index], right[index], evaluation))
					{
						return false;
					}
				}

				return true;

			case LogicKind.Object:
				return left.Count == right.Count
					&& left.Members.All(member => right.TryGetMember(member.Key, out LogicValue other) && IsStrictlyEqual(member.Value, other, evaluation));

			default:
				return true;
		}
	}

	private static bool IsLooselyEqual(LogicValue left, LogicValue right, LogicEvaluation evaluation)
	{
		if (left.IsNullish || right.IsNullish)
		{
			return left.IsNullish && right.IsNullish;
		}

		if (IsContainer(left) && IsContainer(right))
		{
			return IsStrictlyEqual(left, right, evaluation);
		}

		left = ToPrimitive(left, evaluation);
		right = ToPrimitive(right, evaluation);
		return left.Kind == LogicKind.String && right.Kind == LogicKind.String
			? TextsEqual(left.Text, right.Text, evaluation)
			: LogicCoercion.ToNumeric(left, evaluation).CompareTo(LogicCoercion.ToNumeric(right, evaluation)) == 0;
	}

	// Texts of different lengths differ at once; texts of the same length are read to the end, and every character is work.
	private static bool TextsEqual(string left, string right, LogicEvaluation evaluation)
	{
		if (left.Length != right.Length)
		{
			return false;
		}

		evaluation.Charge(left.Length);
		return string.Equals(left, right, StringComparison.Ordinal);
	}

	private static bool IsContainer(LogicValue value)
		=> value.Kind is LogicKind.Array or LogicKind.Object;

	// A boolean counts as a number and a container as its text, so only numbers and texts remain.
	private static LogicValue ToPrimitive(LogicValue value, LogicEvaluation evaluation)
		=> value.Kind switch
		{
			LogicKind.Boolean => LogicValue.From(value.Boolean ? 1m : 0m),
			LogicKind.Array or LogicKind.Object => LogicValue.From(LogicCoercion.ToText(value, evaluation)),
			_ => value,
		};
}

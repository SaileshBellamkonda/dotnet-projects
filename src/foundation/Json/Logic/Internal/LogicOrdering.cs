// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The four comparison operators.
/// </summary>
/// <remarks>
/// <para>
/// An array or object first becomes its text. Two texts are compared by character (UTF-16 order), anything else is converted to
/// numbers. A comparison with NaN, which an argument that is not there converts to, is false.
/// </para>
/// </remarks>
internal static class LogicOrdering
{
	public static LogicValue Greater(LogicNode[] arguments, LogicEvaluation evaluation)
		=> LogicValue.From(Holds(Operands.At(arguments, 0, evaluation), Operands.At(arguments, 1, evaluation), evaluation, static order => order > 0));

	public static LogicValue GreaterOrEqual(LogicNode[] arguments, LogicEvaluation evaluation)
		=> LogicValue.From(Holds(Operands.At(arguments, 0, evaluation), Operands.At(arguments, 1, evaluation), evaluation, static order => order >= 0));

	public static LogicValue Less(LogicNode[] arguments, LogicEvaluation evaluation)
		=> Between(arguments, evaluation, static order => order < 0);

	public static LogicValue LessOrEqual(LogicNode[] arguments, LogicEvaluation evaluation)
		=> Between(arguments, evaluation, static order => order <= 0);

	/// <summary>
	/// Orders two values.
	/// </summary>
	/// <param name="left">The first value.</param>
	/// <param name="right">The second value.</param>
	/// <param name="evaluation">The state of the evaluation.</param>
	/// <returns>A negative number, zero or a positive number; <see langword="null"/> when either value is NaN.</returns>
	/// <exception cref="JsonLogicException">Thrown when a number is outside the range of the engine.</exception>
	public static int? Compare(LogicValue left, LogicValue right, LogicEvaluation evaluation)
	{
		left = ToText(left, evaluation);
		right = ToText(right, evaluation);
		if (left.Kind == LogicKind.String && right.Kind == LogicKind.String)
		{
			evaluation.Charge(Math.Min(left.Text.Length, right.Text.Length));
			return string.CompareOrdinal(left.Text, right.Text);
		}

		return LogicCoercion.ToNumeric(left, evaluation).CompareTo(LogicCoercion.ToNumeric(right, evaluation));
	}

	private static LogicValue ToText(LogicValue value, LogicEvaluation evaluation)
		=> value.Kind is LogicKind.Array or LogicKind.Object ? LogicValue.From(LogicCoercion.ToText(value, evaluation)) : value;

	private static bool Holds(LogicValue left, LogicValue right, LogicEvaluation evaluation, Func<int, bool> test)
		=> Compare(left, right, evaluation) is { } order && test(order);

	// A third argument, also an explicit null, makes the comparison a between test.
	private static LogicValue Between(LogicNode[] arguments, LogicEvaluation evaluation, Func<int, bool> test)
	{
		LogicValue first = Operands.At(arguments, 0, evaluation);
		LogicValue second = Operands.At(arguments, 1, evaluation);
		bool result = Holds(first, second, evaluation, test);
		return LogicValue.From(arguments.Length < 3 ? result : result && Holds(second, Operands.At(arguments, 2, evaluation), evaluation, test));
	}
}

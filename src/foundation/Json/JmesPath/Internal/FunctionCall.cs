// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath.Internal;

/// <summary>
/// One argument of a call: a value, or the expression of <c>&amp;expression</c>.
/// </summary>
/// <param name="Value">The value of a value argument.</param>
/// <param name="Expression">The expression of an expression argument, otherwise <see langword="null"/>.</param>
internal readonly record struct FunctionArgument(Value Value, SyntaxNode? Expression);

/// <summary>
/// One call of a function: its arguments, read with the type the function asks for.
/// </summary>
/// <param name="evaluator">The evaluation.</param>
/// <param name="name">The function name.</param>
/// <param name="arguments">The arguments; the parser checked their number.</param>
/// <param name="scope">The variables bound where the call is, which expression arguments see.</param>
internal sealed class FunctionCall(Evaluator evaluator, string name, FunctionArgument[] arguments, Scope? scope)
{
	/// <summary>
	/// Gets the evaluation.
	/// </summary>
	/// <value>The evaluation.</value>
	public Evaluator Evaluator => evaluator;

	/// <summary>
	/// Gets the function name.
	/// </summary>
	/// <value>The name.</value>
	public string Name => name;

	/// <summary>
	/// Gets the number of arguments.
	/// </summary>
	/// <value>The number.</value>
	public int Count => arguments.Length;

	/// <summary>
	/// Determines whether an argument is an expression argument.
	/// </summary>
	/// <param name="index">The argument position.</param>
	/// <returns><see langword="true"/> for an expression argument.</returns>
	public bool IsExpression(int index)
		=> arguments[index].Expression is not null;

	/// <summary>
	/// Gets a value argument.
	/// </summary>
	/// <param name="index">The argument position.</param>
	/// <returns>The value.</returns>
	/// <exception cref="JmesPathException">Thrown for an expression argument.</exception>
	public Value Value(int index)
		=> IsExpression(index) ? throw Wrong(index, "a value, not an expression") : arguments[index].Value;

	/// <summary>
	/// Checks that an argument is an expression argument, also when the function never runs it.
	/// </summary>
	/// <param name="index">The argument position.</param>
	/// <returns>The expression.</returns>
	/// <exception cref="JmesPathException">Thrown for a value argument.</exception>
	public SyntaxNode Expression(int index)
		=> arguments[index].Expression ?? throw Wrong(index, "an expression");

	/// <summary>
	/// Runs an expression argument.
	/// </summary>
	/// <param name="index">The argument position.</param>
	/// <param name="input">The current node of the expression.</param>
	/// <returns>The result.</returns>
	/// <exception cref="JmesPathException">Thrown for a value argument and when the evaluation fails.</exception>
	public Value Apply(int index, Value input)
		=> evaluator.Evaluate(Expression(index), input, scope);

	/// <summary>
	/// Gets a string argument.
	/// </summary>
	/// <param name="index">The argument position.</param>
	/// <returns>The string.</returns>
	/// <exception cref="JmesPathException">Thrown for anything but a string.</exception>
	public string String(int index)
		=> evaluator.Text(Typed(index, ValueKind.String, "a string"));

	/// <summary>
	/// Gets a number argument.
	/// </summary>
	/// <param name="index">The argument position.</param>
	/// <returns>The number as JSON text.</returns>
	/// <exception cref="JmesPathException">Thrown for anything but a number.</exception>
	public string Number(int index)
		=> evaluator.Text(Typed(index, ValueKind.Number, "a number"));

	/// <summary>
	/// Gets an integer argument, held within the range whose negation is also an <see cref="int"/>.
	/// </summary>
	/// <param name="index">The argument position.</param>
	/// <returns>The integer.</returns>
	/// <exception cref="JmesPathException">Thrown for anything but a number without a fraction.</exception>
	public int Integer(int index)
		=> JsonNumber.TryGetInteger(Number(index), out int value)
			? value
			: throw JmesPathErrors.InvalidValue($"The function '{name}' takes an integer here.");

	/// <summary>
	/// Gets the items of an array argument.
	/// </summary>
	/// <param name="index">The argument position.</param>
	/// <returns>The items, which the caller must not change.</returns>
	/// <exception cref="JmesPathException">Thrown for anything but an array.</exception>
	public Value[] Items(int index)
		=> evaluator.Items(Typed(index, ValueKind.Array, "an array"));

	/// <summary>
	/// Gets the entries of an object argument.
	/// </summary>
	/// <param name="index">The argument position.</param>
	/// <returns>The entries, which the caller must not change.</returns>
	/// <exception cref="JmesPathException">Thrown for anything but an object.</exception>
	public OrderedDictionary<string, Value> Entries(int index)
		=> evaluator.Entries(Typed(index, ValueKind.Object, "an object"));

	/// <summary>
	/// Creates the error of an argument the function does not accept.
	/// </summary>
	/// <param name="index">The argument position.</param>
	/// <param name="expected">What the function takes there.</param>
	/// <returns>The exception.</returns>
	public JmesPathException Wrong(int index, string expected)
		=> JmesPathErrors.InvalidType($"Argument {index + 1} of the function '{name}' must be {expected}.");

	private Value Typed(int index, ValueKind kind, string expected)
	{
		Value value = Value(index);
		return value.Kind == kind ? value : throw Wrong(index, expected);
	}
}

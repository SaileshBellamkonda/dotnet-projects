// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.JmesPath.Internal;

namespace GoldBull.Json.JmesPath;

/// <summary>
/// The arguments of one call of a custom function.
/// </summary>
/// <remarks>
/// <para>
/// A value argument is read with the indexer. An expression argument, written <c>&amp;expression</c>, is run with
/// <see cref="Apply(int, JsonNode?)"/>.
/// </para>
/// </remarks>
public readonly ref struct JmesPathArguments
{
	private readonly FunctionCall? _call;

	internal JmesPathArguments(FunctionCall call)
		=> _call = call;

	/// <summary>
	/// Gets the number of arguments.
	/// </summary>
	/// <value>The number the expression passes.</value>
	public int Count => _call?.Count ?? 0;

	/// <summary>
	/// Gets the value of a value argument.
	/// </summary>
	/// <param name="index">The zero-based argument position.</param>
	/// <value>The value, a node without a parent.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="index"/> is not an argument position.</exception>
	/// <exception cref="JmesPathException">Thrown when the argument is an expression argument.</exception>
	public JsonNode? this[int index]
	{
		get
		{
			FunctionCall call = Call(index);
			return call.Evaluator.ToNode(call.Value(index));
		}
	}

	/// <summary>
	/// Determines whether an argument is an expression argument.
	/// </summary>
	/// <param name="index">The zero-based argument position.</param>
	/// <returns><see langword="true"/> for an expression argument.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="index"/> is not an argument position.</exception>
	public bool IsExpression(int index)
		=> Call(index).IsExpression(index);

	/// <summary>
	/// Runs an expression argument against a value.
	/// </summary>
	/// <param name="index">The zero-based argument position.</param>
	/// <param name="input">The value the expression reads as its current node.</param>
	/// <returns>The result, a node without a parent.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="index"/> is not an argument position.</exception>
	/// <exception cref="JmesPathException">
	/// Thrown when the argument is not an expression argument, or when the evaluation fails or exceeds a limit.
	/// </exception>
	public JsonNode? Apply(int index, JsonNode? input)
	{
		FunctionCall call = Call(index);
		return call.Evaluator.ToNode(call.Apply(index, call.Evaluator.FromNode(input)));
	}

	/// <summary>
	/// Gets the call, after checking that it has an argument at the position.
	/// </summary>
	private FunctionCall Call(int index)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(index);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
		return _call!;
	}
}

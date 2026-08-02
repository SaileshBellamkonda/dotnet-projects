// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Logic.Internal;

namespace GoldBull.Json.Logic;

/// <summary>
/// The arguments of one use of a custom operator.
/// </summary>
/// <remarks>
/// <para>
/// Arguments are lazy: each is evaluated when it is read, so an operator can skip one. Results are not cached: every read evaluates
/// the argument again and is charged to the work of the evaluation, so an operator should read each argument once and keep the value.
/// </para>
/// </remarks>
public readonly ref struct JsonLogicArguments
{
	private readonly LogicNode[] _arguments;
	private readonly LogicEvaluation _evaluation;
	private readonly bool _readsData;

	internal JsonLogicArguments(LogicNode[] arguments, LogicEvaluation evaluation, bool readsData)
	{
		_arguments = arguments;
		_evaluation = evaluation;
		_readsData = readsData;
	}

	/// <summary>
	/// Gets the number of arguments.
	/// </summary>
	/// <value>The number the rule passes.</value>
	public int Count => _arguments.Length;

	/// <summary>
	/// Gets the current data.
	/// </summary>
	/// <value>A copy of the data in scope where the operator is used.</value>
	/// <exception cref="JsonLogicException">Thrown when the operator does not set <see cref="IJsonLogicOperator.ReadsData"/>.</exception>
	public JsonNode? Data
	{
		get
		{
			RequireReadsData();
			return LogicOutput.ToNode(_evaluation.Data, _evaluation);
		}
	}

	/// <summary>
	/// Evaluates one argument against the current data.
	/// </summary>
	/// <param name="index">The zero-based argument position.</param>
	/// <value>The value of the argument, a node without a parent.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="index"/> is not an argument position.</exception>
	/// <exception cref="JsonLogicException">Thrown when the evaluation fails or exceeds a limit.</exception>
	public JsonNode? this[int index] => Read(index);

	/// <summary>
	/// Evaluates one argument against other data.
	/// </summary>
	/// <param name="index">The zero-based argument position.</param>
	/// <param name="data">The data the argument reads.</param>
	/// <returns>The value of the argument, a node without a parent.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="index"/> is not an argument position.</exception>
	/// <exception cref="JsonLogicException">
	/// Thrown when the operator does not set <see cref="IJsonLogicOperator.ReadsData"/>, or when the evaluation fails.
	/// </exception>
	public JsonNode? Evaluate(int index, JsonNode? data)
	{
		RequireReadsData();
		LogicValue outer = _evaluation.Data;
		_evaluation.Data = LogicValue.From(data);
		try
		{
			return Read(index);
		}
		finally
		{
			_evaluation.Data = outer;
		}
	}

	private JsonNode? Read(int index)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(index);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _arguments.Length);
		_evaluation.Charge();
		return LogicOutput.ToNode(_arguments[index].Evaluate(_evaluation), _evaluation);
	}

	private void RequireReadsData()
	{
		if (!_readsData)
		{
			throw new JsonLogicException("The operator reads the data but does not set ReadsData.");
		}
	}}

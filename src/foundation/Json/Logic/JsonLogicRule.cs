// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Internal;
using GoldBull.Json.Logic.Internal;

namespace GoldBull.Json.Logic;

/// <summary>
/// A parsed JSON Logic rule that can be evaluated many times.
/// </summary>
/// <remarks>
/// <para>
/// A rule is immutable and thread-safe. It keeps no reference to the node it was parsed from, and it neither keeps nor
/// changes the data it is evaluated against. The data must not be changed while an evaluation runs.
/// </para>
/// </remarks>
public sealed class JsonLogicRule
{
	private readonly LogicNode _root;
	private readonly JsonLogicEngineOptions _options;
	private readonly RegexCache _regexes;
	private readonly Lazy<RuleAnalysis> _analysis;

	internal JsonLogicRule(LogicNode root, JsonLogicEngineOptions options, RegexCache regexes)
	{
		_root = root;
		_options = options;
		_regexes = regexes;
		_analysis = new(() => RuleAnalysis.Of(root));
	}

	/// <summary>
	/// Gets the operators the rule uses.
	/// </summary>
	/// <value>The canonical operator names; an alias is reported as the operator it stands for.</value>
	public IReadOnlySet<string> Operators => _analysis.Value.Operators;

	/// <summary>
	/// Gets the variables the rule reads, in document order.
	/// </summary>
	/// <value>One entry for each place in the rule that reads a variable.</value>
	public IReadOnlyList<JsonLogicVariable> Variables => _analysis.Value.Variables;

	/// <summary>
	/// Gets a value indicating whether the rule can read data that <see cref="Variables"/> does not list.
	/// </summary>
	/// <value><see langword="true"/> when the rule uses a custom operator that reads data.</value>
	public bool ReadsDataDynamically => _analysis.Value.ReadsDataDynamically;

	/// <summary>
	/// Evaluates the rule against data.
	/// </summary>
	/// <param name="data">The data the rule reads, or <see langword="null"/> for none.</param>
	/// <returns>The result, a node without a parent.</returns>
	/// <exception cref="JsonLogicException">Thrown when the evaluation fails or exceeds a limit.</exception>
	public JsonNode? Evaluate(JsonNode? data = null)
	{
		try
		{
			LogicEvaluation evaluation = new(_options, LogicValue.From(data), _regexes);
			return LogicOutput.ToNode(_root.Evaluate(evaluation), evaluation);
		}
		catch (Exception exception) when (LogicErrors.IsForeign(exception))
		{
			throw LogicErrors.Wrap(exception);
		}
	}

	/// <summary>
	/// Evaluates the rule against data and tests the result for truthiness.
	/// </summary>
	/// <param name="data">The data the rule reads, or <see langword="null"/> for none.</param>
	/// <returns><see langword="true"/> when the result is truthy as JSON Logic defines it.</returns>
	/// <exception cref="JsonLogicException">Thrown when the evaluation fails or exceeds a limit.</exception>
	public bool IsMatch(JsonNode? data = null)
	{
		try
		{
			LogicEvaluation evaluation = new(_options, LogicValue.From(data), _regexes);
			return LogicCoercion.IsTruthy(_root.Evaluate(evaluation));
		}
		catch (Exception exception) when (LogicErrors.IsForeign(exception))
		{
			throw LogicErrors.Wrap(exception);
		}
	}

	/// <summary>
	/// Evaluates the rule and reads the result as a string.
	/// </summary>
	/// <param name="data">The data, or <see langword="null"/> for the JSON value <c>null</c>.</param>
	/// <param name="value">The result when the method returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the result is a string.</returns>
	public bool TryEvaluateString(JsonNode? data, [NotNullWhen(true)] out string? value)
		=> ResultReader.TryReadString(Evaluate(data), out value);

	/// <summary>
	/// Evaluates the rule and reads the result as true or false.
	/// </summary>
	/// <param name="data">The data, or <see langword="null"/> for the JSON value <c>null</c>.</param>
	/// <param name="value">The result when the method returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the result is true or false.</returns>
	public bool TryEvaluateBoolean(JsonNode? data, out bool value)
		=> ResultReader.TryReadBoolean(Evaluate(data), out value);

	/// <summary>
	/// Evaluates the rule and reads the result as an integer within <see cref="int"/>.
	/// </summary>
	/// <param name="data">The data, or <see langword="null"/> for the JSON value <c>null</c>.</param>
	/// <param name="value">The result when the method returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the result is an integer within <see cref="int"/>.</returns>
	public bool TryEvaluateInt32(JsonNode? data, out int value)
		=> ResultReader.TryReadInt32(Evaluate(data), out value);

	/// <summary>
	/// Evaluates the rule and reads the result as an integer within <see cref="long"/>.
	/// </summary>
	/// <param name="data">The data, or <see langword="null"/> for the JSON value <c>null</c>.</param>
	/// <param name="value">The result when the method returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the result is an integer within <see cref="long"/>.</returns>
	public bool TryEvaluateInt64(JsonNode? data, out long value)
		=> ResultReader.TryReadInt64(Evaluate(data), out value);

	/// <summary>
	/// Evaluates the rule and reads the result as a number within the range of <see cref="double"/>.
	/// </summary>
	/// <param name="data">The data, or <see langword="null"/> for the JSON value <c>null</c>.</param>
	/// <param name="value">The result when the method returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the result is a finite number; one too small for <see cref="double"/> reads as zero.</returns>
	public bool TryEvaluateDouble(JsonNode? data, out double value)
		=> ResultReader.TryReadDouble(Evaluate(data), out value);

	/// <summary>
	/// Evaluates the rule and reads the result as a number that <see cref="decimal"/> holds exactly.
	/// </summary>
	/// <param name="data">The data, or <see langword="null"/> for the JSON value <c>null</c>.</param>
	/// <param name="value">The result when the method returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the result is a number that <see cref="decimal"/> holds exactly.</returns>
	public bool TryEvaluateDecimal(JsonNode? data, out decimal value)
		=> ResultReader.TryReadDecimal(Evaluate(data), out value);
}

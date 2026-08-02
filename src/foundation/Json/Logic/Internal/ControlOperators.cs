// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The branching and boolean operators. They evaluate only the arguments they need.
/// </summary>
internal static class ControlOperators
{
	public static LogicValue If(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		// Pairs of condition and value, then an optional value for none of them.
		int index = 0;
		for (; index + 1 < arguments.Length; index += 2)
		{
			if (LogicCoercion.IsTruthy(arguments[index].Evaluate(evaluation)))
			{
				return arguments[index + 1].Evaluate(evaluation);
			}
		}

		return index < arguments.Length ? arguments[index].Evaluate(evaluation) : default;
	}

	public static LogicValue And(LogicNode[] arguments, LogicEvaluation evaluation)
		=> FirstWith(truthiness: false, arguments, evaluation);

	public static LogicValue Or(LogicNode[] arguments, LogicEvaluation evaluation)
		=> FirstWith(truthiness: true, arguments, evaluation);

	// The value goes to the log delegate of the engine, when there is one, and stays the result. What the delegate throws is handled
	// like what a custom operator throws; without a delegate the value is not converted.
	public static LogicValue Log(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicValue value = Operands.At(arguments, 0, evaluation);
		if (evaluation.Options.Log is { } log)
		{
			JsonNode? node = LogicOutput.ToNode(value, evaluation);
			try
			{
				log(node);
			}
			catch (Exception exception) when (exception is not (JsonLogicException or OperationCanceledException) && !LogicErrors.IsForeign(exception))
			{
				throw LogicErrors.Wrap(exception);
			}
		}

		return value.Kind == LogicKind.Undefined ? default : value;
	}

	public static LogicValue Not(LogicNode[] arguments, LogicEvaluation evaluation)
		=> LogicValue.From(!LogicCoercion.IsTruthy(Operands.At(arguments, 0, evaluation)));

	public static LogicValue Truth(LogicNode[] arguments, LogicEvaluation evaluation)
		=> LogicValue.From(LogicCoercion.IsTruthy(Operands.At(arguments, 0, evaluation)));

	// The first argument with that truthiness, or else the last one.
	private static LogicValue FirstWith(bool truthiness, LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicValue value = default;
		foreach (LogicNode argument in arguments)
		{
			value = argument.Evaluate(evaluation);
			if (LogicCoercion.IsTruthy(value) == truthiness)
			{
				break;
			}
		}

		return value;
	}
}

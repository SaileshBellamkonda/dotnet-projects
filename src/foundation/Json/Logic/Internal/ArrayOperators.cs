// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The operators on arrays. The rule of <c>map</c>, <c>filter</c>, <c>reduce</c>, <c>all</c>, <c>some</c> and <c>none</c>
/// runs with the item as its data; the outer data is not in scope there.
/// </summary>
internal static class ArrayOperators
{
	public static LogicValue Map(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicValue list = Operands.At(arguments, 0, evaluation);
		if (list.Kind != LogicKind.Array)
		{
			return LogicValue.From(Array.Empty<LogicValue>());
		}

		LogicValue[] results = new LogicValue[list.Count];
		for (int index = 0; index < results.Length; index++)
		{
			results[index] = RunRule(arguments, list[index], evaluation);
		}

		return LogicValue.From(results);
	}

	public static LogicValue Filter(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicValue list = Operands.At(arguments, 0, evaluation);
		List<LogicValue> kept = [];
		if (list.Kind == LogicKind.Array)
		{
			for (int index = 0; index < list.Count; index++)
			{
				LogicValue item = list[index];
				if (LogicCoercion.IsTruthy(RunRule(arguments, item, evaluation)))
				{
					kept.Add(item);
				}
			}
		}

		return LogicValue.From([.. kept]);
	}

	public static LogicValue All(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicValue list = Operands.At(arguments, 0, evaluation);
		if (list.Kind != LogicKind.Array || list.Count == 0)
		{
			return LogicValue.From(false);
		}

		for (int index = 0; index < list.Count; index++)
		{
			if (!LogicCoercion.IsTruthy(RunRule(arguments, list[index], evaluation)))
			{
				return LogicValue.From(false);
			}
		}

		return LogicValue.From(true);
	}

	public static LogicValue Some(LogicNode[] arguments, LogicEvaluation evaluation)
		=> LogicValue.From(AnyMatches(arguments, evaluation));

	public static LogicValue None(LogicNode[] arguments, LogicEvaluation evaluation)
		=> LogicValue.From(!AnyMatches(arguments, evaluation));

	// The initial value is read against the outer data, and is null when there is none; a list that is not an array or is empty gives it back.
	public static LogicValue Reduce(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicValue list = Operands.At(arguments, 0, evaluation);
		LogicValue accumulator = arguments.Length > 2 ? arguments[2].Evaluate(evaluation) : default;
		if (list.Kind != LogicKind.Array)
		{
			return accumulator;
		}

		LogicValue outer = evaluation.Data;
		try
		{
			for (int index = 0; index < list.Count; index++)
			{
				evaluation.Charge();
				OrderedDictionary<string, LogicValue> scope = new() { ["current"] = list[index] };
				if (accumulator.Kind != LogicKind.Undefined)
				{
					scope["accumulator"] = accumulator;
				}

				evaluation.Data = LogicValue.From(scope);
				accumulator = arguments.Length > 1 ? arguments[1].Evaluate(evaluation) : LogicValue.Undefined;
			}
		}
		finally
		{
			evaluation.Data = outer;
		}

		return accumulator;
	}

	// Arrays are joined one level deep; any other value is one item.
	public static LogicValue Merge(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		List<LogicValue> items = [];
		foreach (LogicNode argument in arguments)
		{
			LogicValue value = argument.Evaluate(evaluation);
			if (value.Kind == LogicKind.Array)
			{
				evaluation.Charge(value.Count);
				for (int index = 0; index < value.Count; index++)
				{
					items.Add(value[index]);
				}
			}
			else
			{
				evaluation.Charge();
				items.Add(value);
			}
		}

		return LogicValue.From([.. items]);
	}

	private static bool AnyMatches(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicValue list = Operands.At(arguments, 0, evaluation);
		if (list.Kind != LogicKind.Array)
		{
			return false;
		}

		for (int index = 0; index < list.Count; index++)
		{
			if (LogicCoercion.IsTruthy(RunRule(arguments, list[index], evaluation)))
			{
				return true;
			}
		}

		return false;
	}

	// A missing rule evaluates to undefined.
	private static LogicValue RunRule(LogicNode[] arguments, LogicValue item, LogicEvaluation evaluation)
	{
		evaluation.Charge();
		if (arguments.Length < 2)
		{
			return LogicValue.Undefined;
		}

		LogicValue outer = evaluation.Data;
		evaluation.Data = item;
		try
		{
			return arguments[1].Evaluate(evaluation);
		}
		finally
		{
			evaluation.Data = outer;
		}
	}
}

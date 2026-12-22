// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The operators that read the data: <c>var</c>, <c>missing</c> and <c>missing_some</c>.
/// </summary>
internal static class DataOperators
{
	public static LogicValue Variable(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicValue path = Operands.At(arguments, 0, evaluation);
		return TryRead(evaluation.Data, path, evaluation, out LogicValue value)
			? value
			: arguments.Length > 1 ? arguments[1].Evaluate(evaluation) : default;
	}

	public static LogicValue Missing(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		if (arguments.Length == 0)
		{
			return LogicValue.From(Array.Empty<LogicValue>());
		}

		// A list in the first argument is the keys; the other arguments are then not used and not evaluated.
		LogicValue first = arguments[0].Evaluate(evaluation);
		LogicValue[] keys = first.Kind == LogicKind.Array ? Items(first) : [first, .. arguments.Skip(1).Select(argument => argument.Evaluate(evaluation))];
		return LogicValue.From([.. keys.Where(key => IsMissing(key, evaluation))]);
	}

	public static LogicValue MissingSome(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicNumeric required = LogicCoercion.ToNumeric(Operands.At(arguments, 0, evaluation), evaluation);
		LogicValue list = Operands.At(arguments, 1, evaluation);
		LogicValue[] keys = list.Kind switch
		{
			LogicKind.Array => Items(list),
			LogicKind.Undefined => [],
			_ => [list],
		};

		LogicValue[] missing = [.. keys.Where(key => IsMissing(key, evaluation))];
		return LogicValue.From(LogicNumeric.From(keys.Length - missing.Length).CompareTo(required) is >= 0 ? [] : missing);
	}

	private static LogicValue[] Items(LogicValue array)
	{
		LogicValue[] items = new LogicValue[array.Count];
		for (int index = 0; index < items.Length; index++)
		{
			items[index] = array[index];
		}

		return items;
	}

	// A key is missing when its value is absent, null or an empty text.
	private static bool IsMissing(LogicValue key, LogicEvaluation evaluation)
		=> !TryRead(evaluation.Data, key, evaluation, out LogicValue value)
			|| value.Kind == LogicKind.Null
			|| (value.Kind == LogicKind.String && value.Text.Length == 0);

	// An absent, null or empty path is the whole data; otherwise the text of the path is split on dots.
	private static bool TryRead(LogicValue data, LogicValue path, LogicEvaluation evaluation, out LogicValue value)
	{
		value = data;
		if (path.IsNullish || (path.Kind == LogicKind.String && path.Text.Length == 0))
		{
			return true;
		}

		string text = LogicCoercion.ToText(path, evaluation);
		evaluation.Charge(text.Length);
		foreach (string segment in text.Split('.'))
		{
			if (!TryStep(value, segment, out value))
			{
				value = default;
				return false;
			}
		}

		return true;
	}

	internal static bool TryStep(LogicValue current, string segment, out LogicValue next)
	{
		next = default;
		switch (current.Kind)
		{
			case LogicKind.Object:
				return current.TryGetMember(segment, out next);

			case LogicKind.Array:
				if (segment == "length")
				{
					next = LogicValue.From(current.Count);
					return true;
				}

				if (IsIndex(segment, current.Count, out int index))
				{
					next = current[index];
					return true;
				}

				return false;

			case LogicKind.String:
				if (segment == "length")
				{
					next = LogicValue.From(current.Text.Length);
					return true;
				}

				if (IsIndex(segment, current.Text.Length, out int position))
				{
					next = LogicValue.From(current.Text[position].ToString());
					return true;
				}

				return false;

			default:
				return false;
		}
	}

	// Digits without a leading zero, as JavaScript names an array position.
	private static bool IsIndex(string segment, int count, out int index)
	{
		index = 0;
		return segment.Length is > 0 and <= 9
			&& segment.All(char.IsAsciiDigit)
			&& (segment.Length == 1 || segment[0] != '0')
			&& int.TryParse(segment, out index)
			&& index < count;
	}
}

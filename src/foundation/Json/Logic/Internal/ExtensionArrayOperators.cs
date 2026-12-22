// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// The extension operators on arrays and texts: <c>length</c>, <c>sort</c> and <c>slice</c>.
/// </summary>
/// <remarks>
/// <para>
/// A text is counted and cut in UTF-16 code units. Work is charged before an array or a text is built.
/// </para>
/// </remarks>
internal static class ExtensionArrayOperators
{
	private static readonly Comparer<SortKey> _order = Comparer<SortKey>.Create(Compare);

	public static LogicValue Length(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicValue value = arguments[0].Evaluate(evaluation);
		return value.Kind switch
		{
			LogicKind.String => LogicValue.From(value.Text.Length),
			LogicKind.Array or LogicKind.Object => LogicValue.From(value.Count),
			_ => throw new JsonLogicException("The operator \"length\" takes a text, an array or an object."),
		};
	}

	// The arguments are the array, false to descend, and a rule that reads the key of an item with the item as its data.
	public static LogicValue Sort(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicValue list = arguments[0].Evaluate(evaluation);
		if (list.Kind != LogicKind.Array)
		{
			throw new JsonLogicException("The operator \"sort\" takes an array.");
		}

		LogicValue direction = Operands.At(arguments, 1, evaluation);
		bool descending = direction.Kind == LogicKind.Boolean && !direction.Boolean;

		// About n log n comparisons, paid before the keys are made.
		int count = list.Count;
		int levels = count > 1 ? BitOperations.Log2((uint)(count - 1)) + 1 : 1;
		evaluation.Charge((int)Math.Min((long)count * levels, int.MaxValue));

		// Every key is read before the sort starts, so the comparison itself cannot fail.
		LogicValue[] items = new LogicValue[count];
		SortKey[] keys = new SortKey[count];
		for (int index = 0; index < count; index++)
		{
			items[index] = list[index];
			keys[index] = KeyOf(arguments.Length > 2 ? KeyRule(arguments[2], items[index], evaluation) : items[index], evaluation);
		}

		// Both orderings are stable, so items with equal keys keep their order in either direction.
		IEnumerable<int> positions = Enumerable.Range(0, count);
		IOrderedEnumerable<int> ordered = descending
			? positions.OrderByDescending(index => keys[index], _order)
			: positions.OrderBy(index => keys[index], _order);
		return LogicValue.From([.. ordered.Select(index => items[index])]);
	}

	// The arguments are the collection, a start, an end that is not included and a step; a negative position counts from the end.
	public static LogicValue Slice(LogicNode[] arguments, LogicEvaluation evaluation)
	{
		LogicValue source = arguments[0].Evaluate(evaluation);
		int length = source.Kind switch
		{
			LogicKind.Array => source.Count,
			LogicKind.String => source.Text.Length,
			_ => throw new JsonLogicException("The operator \"slice\" takes an array or a text."),
		};

		decimal? start = Whole(arguments, 1, evaluation);
		decimal? end = Whole(arguments, 2, evaluation);
		decimal step = Whole(arguments, 3, evaluation) ?? 1m;
		if (step == 0m)
		{
			throw new JsonLogicException("The operator \"slice\" does not take a step of zero.");
		}

		// Walking backward, the position before the first item ends the walk.
		bool backward = step < 0m;
		int lowest = backward ? -1 : 0;
		int highest = backward ? length - 1 : length;
		int from = Position(start, length, lowest, highest) ?? (backward ? highest : lowest);
		int to = Position(end, length, lowest, highest) ?? (backward ? lowest : highest);
		long stride = (long)Math.Min(Math.Abs(step), length + 1L);
		long distance = backward ? from - to : to - from;
		int count = distance > 0 ? (int)(((distance - 1) / stride) + 1) : 0;
		long signed = backward ? -stride : stride;
		evaluation.Charge(count);

		if (source.Kind == LogicKind.Array)
		{
			LogicValue[] items = new LogicValue[count];
			for (int index = 0; index < count; index++)
			{
				items[index] = source[(int)(from + (index * signed))];
			}

			return LogicValue.From(items);
		}

		return LogicValue.From(string.Create(count, (source.Text, from, signed), static (characters, state) =>
		{
			for (int index = 0; index < characters.Length; index++)
			{
				characters[index] = state.Text[(int)(state.from + (index * state.signed))];
			}
		}));
	}

	// An argument that is not there or is null takes its default; any other is truncated to a whole number, as for substr.
	private static decimal? Whole(LogicNode[] arguments, int index, LogicEvaluation evaluation)
	{
		LogicValue value = Operands.At(arguments, index, evaluation);
		return value.IsNullish ? null : LogicArithmetic.ToInteger(LogicCoercion.ToNumeric(value, evaluation));
	}

	private static int? Position(decimal? position, int length, int lowest, int highest)
		=> position is { } value ? (int)Math.Clamp(value < 0m ? value + length : value, lowest, highest) : null;

	private static LogicValue KeyRule(LogicNode rule, LogicValue item, LogicEvaluation evaluation)
	{
		evaluation.Charge();
		LogicValue outer = evaluation.Data;
		evaluation.Data = item;
		try
		{
			return rule.Evaluate(evaluation);
		}
		finally
		{
			evaluation.Data = outer;
		}
	}

	// The order of the kinds is null, false, true, numbers, texts, arrays, objects. Arrays and objects are not read, so their depth
	// does not matter, and all of one kind are equal.
	private static SortKey KeyOf(LogicValue value, LogicEvaluation evaluation)
	{
		switch (value.Kind)
		{
			case LogicKind.Boolean:
				return new(value.Boolean ? 2 : 1);

			case LogicKind.Number:
				LogicNumeric number = value.Numeric;
				int place = number.Kind switch
				{
					LogicNumericKind.NaN => 0,
					LogicNumericKind.NegativeInfinity => 1,
					LogicNumericKind.Finite => 2,
					_ => 3,
				};
				return new(3, place, number.Value);

			case LogicKind.String:
				evaluation.Charge(value.Text.Length);
				return new(4, Text: value.Text);

			case LogicKind.Array:
				return new(5);

			case LogicKind.Object:
				return new(6);

			default:
				return new(0);
		}
	}

	private static int Compare(SortKey left, SortKey right)
	{
		int order = left.Kind.CompareTo(right.Kind);
		order = order != 0 ? order : left.Place.CompareTo(right.Place);
		order = order != 0 ? order : left.Number.CompareTo(right.Number);
		return order != 0 ? order : string.CompareOrdinal(left.Text, right.Text);
	}

	private readonly record struct SortKey(int Kind, int Place = 0, decimal Number = 0m, string? Text = null);
}

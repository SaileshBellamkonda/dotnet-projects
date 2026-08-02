// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath.Internal;

/// <content>
/// Functions that order values: only numbers among themselves, or strings among themselves.
/// </content>
internal static partial class BuiltInFunctions
{
	private static readonly Comparer<string> NumberOrder = Comparer<string>.Create(JsonNumber.Compare);

	private static readonly Comparer<string> CodePointOrder = Comparer<string>.Create(Evaluator.CompareCodePoints);

	private static Value Sort(FunctionCall call)
	{
		Value[] items = call.Items(0);
		return Ordered(call, items, items, 0);
	}

	private static Value SortBy(FunctionCall call)
	{
		Value[] items = call.Items(0);
		return Ordered(call, items, KeysOf(call, items), 1);
	}

	private static Value Extreme(FunctionCall call, bool greatest)
	{
		Value[] items = call.Items(0);
		return Extreme(call, items, items, 0, greatest);
	}

	private static Value ExtremeBy(FunctionCall call, bool greatest)
	{
		Value[] items = call.Items(0);
		return Extreme(call, items, KeysOf(call, items), 1, greatest);
	}

	private static Value[] KeysOf(FunctionCall call, Value[] items)
	{
		// An argument that is no expression is refused even when there is no item to run it on.
		_ = call.Expression(1);
		return [.. items.Select(item => call.Apply(1, item))];
	}

	/// <summary>
	/// Gets the items in the order of their keys; items with equal keys keep their order.
	/// </summary>
	private static Value Ordered(FunctionCall call, Value[] items, Value[] keys, int argument)
	{
		(string[] texts, Comparer<string> order) = Comparable(call, keys, argument);
		return Produced(call, [.. Enumerable.Range(0, items.Length).OrderBy(index => texts[index], order).Select(index => items[index])]);
	}

	/// <summary>
	/// Gets the item with the greatest or least key, of equal keys the last one.
	/// </summary>
	private static Value Extreme(FunctionCall call, Value[] items, Value[] keys, int argument, bool greatest)
	{
		(string[] texts, Comparer<string> order) = Comparable(call, keys, argument);
		if (items.Length == 0)
		{
			return Value.Null;
		}

		int found = 0;
		for (int index = 1; index < texts.Length; index++)
		{
			int compared = order.Compare(texts[index], texts[found]);
			found = (greatest ? compared >= 0 : compared <= 0) ? index : found;
		}

		return items[found];
	}

	private static (string[] Texts, Comparer<string> Order) Comparable(FunctionCall call, Value[] keys, int argument)
	{
		const string EXPECTED = "all numbers or all strings";
		ValueKind kind = keys.Length > 0 ? keys[0].Kind : ValueKind.Number;
		if (kind is not (ValueKind.Number or ValueKind.String))
		{
			throw call.Wrong(argument, EXPECTED);
		}

		string[] texts = new string[keys.Length];
		for (int index = 0; index < keys.Length; index++)
		{
			texts[index] = keys[index].Kind == kind ? call.Evaluator.Text(keys[index]) : throw call.Wrong(argument, EXPECTED);
		}

		return (texts, kind is ValueKind.Number ? NumberOrder : CodePointOrder);
	}
}

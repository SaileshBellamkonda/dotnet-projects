// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Json.JmesPath.Internal;

/// <content>
/// Numbers, types and conversions.
/// </content>
internal static partial class BuiltInFunctions
{
	private static Value Abs(FunctionCall call)
	{
		// Dropping the sign is exact for a number of any size.
		string number = call.Number(0);
		return Value.Number(number.StartsWith('-') ? number[1..] : number);
	}

	private static Value Average(FunctionCall call)
	{
		double total = Total(call, out int count);
		return count == 0 ? Value.Null : Evaluator.Computed(total / count);
	}

	private static Value Sum(FunctionCall call)
		=> Evaluator.Computed(Total(call, out _));

	private static double Total(FunctionCall call, out int count)
	{
		Value[] items = call.Items(0);
		count = items.Length;
		double total = 0;
		foreach (Value item in items)
		{
			total += item.Kind is ValueKind.Number ? call.Evaluator.Operand(item) : throw call.Wrong(0, "an array of numbers");
		}

		return total;
	}

	private static Value Length(FunctionCall call)
	{
		Value value = call.Value(0);
		return value.Kind switch
		{
			ValueKind.String => Integer(CodePoints.Count(call.Evaluator.Text(value))),
			ValueKind.Array => Integer(value.Computed is Value[] items ? items.Length : value.Element.GetArrayLength()),
			ValueKind.Object => Integer(call.Evaluator.Entries(value).Count),
			_ => throw call.Wrong(0, "a string, an array or an object"),
		};
	}

	private static Value NotNull(FunctionCall call)
	{
		Value found = Value.Null;
		for (int index = 0; index < call.Count; index++)
		{
			// Every argument is read, so that an expression argument is refused wherever it stands.
			Value value = call.Value(index);
			found = found.IsNull ? value : found;
		}

		return found;
	}

	private static Value ToArray(FunctionCall call)
	{
		Value value = call.Value(0);
		return value.Kind is ValueKind.Array ? value : Produced(call, [value]);
	}

	private static Value ToText(FunctionCall call)
	{
		Value value = call.Value(0);
		return value.Kind is ValueKind.String ? value : Produced(call, ValueJson.ToText(value, call.Evaluator));
	}

	private static Value ToNumber(FunctionCall call)
	{
		Value value = call.Value(0);
		if (value.Kind is not ValueKind.String)
		{
			return value.Kind is ValueKind.Number ? value : Value.Null;
		}

		// An integer keeps every digit; anything else is read as a double.
		string text = call.Evaluator.Text(value);
		if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long integer))
		{
			return Value.Number(integer.ToString(CultureInfo.InvariantCulture));
		}

		return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number)
			? Evaluator.Computed(number)
			: Value.Null;
	}

	private static Value TypeName(FunctionCall call)
		=> Value.String(call.Value(0).Kind switch
		{
			ValueKind.Null => "null",
			ValueKind.False or ValueKind.True => "boolean",
			ValueKind.Number => "number",
			ValueKind.String => "string",
			ValueKind.Array => "array",
			_ => "object",
		});
}

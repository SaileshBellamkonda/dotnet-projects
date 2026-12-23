// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Json.JmesPath.Internal;

/// <summary>
/// The built-in functions. <see cref="FunctionSignature.BuiltIns"/> holds their names and numbers of arguments.
/// </summary>
internal static partial class BuiltInFunctions
{
	/// <summary>
	/// Computes the value of a call of a built-in function.
	/// </summary>
	/// <param name="call">The call, whose number of arguments the parser checked.</param>
	/// <returns>The value.</returns>
	/// <exception cref="JmesPathException">Thrown when the arguments cannot be used or a limit is exceeded.</exception>
	public static Value Invoke(FunctionCall call)
		=> call.Name switch
		{
			"abs" => Abs(call),
			"avg" => Average(call),
			"ceil" => Value.Number(JsonNumber.Ceiling(call.Number(0))),
			"chunk" => Chunk(call),
			"contains" => Contains(call),
			"ends_with" => Value.Boolean(call.String(0).EndsWith(call.String(1), StringComparison.Ordinal)),
			"find_first" => Find(call, fromEnd: false),
			"find_last" => Find(call, fromEnd: true),
			"flatten_deep" => FlattenDeep(call),
			"floor" => Value.Number(JsonNumber.Floor(call.Number(0))),
			"from_items" => FromItems(call),
			"group_by" => GroupBy(call),
			"index_of" => IndexOf(call),
			"items" => ToItems(call),
			"join" => Join(call),
			"keys" => Keys(call),
			"length" => Length(call),
			"lower" => Lower(call),
			"map" => Map(call),
			"max" => Extreme(call, greatest: true),
			"max_by" => ExtremeBy(call, greatest: true),
			"merge" => Merge(call),
			"min" => Extreme(call, greatest: false),
			"min_by" => ExtremeBy(call, greatest: false),
			"not_null" => NotNull(call),
			"omit" => Select(call, listed: false),
			"pad_left" => Pad(call, atStart: true),
			"pad_right" => Pad(call, atStart: false),
			"pick" => Select(call, listed: true),
			"pow" => Power(call),
			"range" => Range(call),
			"replace" => Replace(call),
			"reverse" => Reverse(call),
			"round" => Round(call),
			"sort" => Sort(call),
			"sort_by" => SortBy(call),
			"split" => Split(call),
			"sqrt" => SquareRoot(call),
			"starts_with" => Value.Boolean(call.String(0).StartsWith(call.String(1), StringComparison.Ordinal)),
			"sum" => Sum(call),
			"to_array" => ToArray(call),
			"to_number" => ToNumber(call),
			"to_string" => ToText(call),
			"trim" => Trim(call, atStart: true, atEnd: true),
			"trim_left" => Trim(call, atStart: true, atEnd: false),
			"trim_right" => Trim(call, atStart: false, atEnd: true),
			"type" => TypeName(call),
			"unique" => Unique(call),
			"upper" => Upper(call),
			"values" => Values(call),
			"zip" => Zip(call),
			_ => throw JmesPathErrors.InvalidValue($"The function '{call.Name}' has no implementation."),
		};

	private static Value Integer(int value)
		=> Value.Number(value.ToString(CultureInfo.InvariantCulture));

	/// <summary>
	/// Makes a computed string and counts its characters.
	/// </summary>
	private static Value Produced(FunctionCall call, string text)
	{
		call.Evaluator.Charge(text.Length);
		return Value.String(text);
	}

	private static Value Produced(FunctionCall call, Value[] items)
	{
		call.Evaluator.Charge(items.Length);
		return Value.Array(items);
	}
}

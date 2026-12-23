// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.Json.JmesPath.Internal;

/// <content>
/// The functions on arrays that are extensions of this engine.
/// </content>
internal static partial class BuiltInFunctions
{
	// The first of the items that == finds equal stays. Each item is written as a key once, so the work grows with the size
	// of the array and not with its square.
	private static Value Unique(FunctionCall call)
	{
		Value[] items = call.Items(0);
		HashSet<string> seen = new(StringComparer.Ordinal);
		List<Value> first = [];
		StringBuilder key = new();
		foreach (Value item in items)
		{
			key.Clear();
			AppendKey(call.Evaluator, key, item, 0);
			if (seen.Add(key.ToString()))
			{
				first.Add(item);
			}
		}

		return Produced(call, [.. first]);
	}

	// Two values get the same text exactly when == finds them equal. Every part is paid for before it is added.
	private static void AppendKey(Evaluator evaluator, StringBuilder key, Value value, int depth)
	{
		evaluator.Charge(1);
		switch (value.Kind)
		{
			case ValueKind.Number:
				string number = evaluator.Text(value);
				evaluator.Charge(number.Length);
				key.Append('#').Append(JsonNumber.Key(number)).Append(';');
				break;
			case ValueKind.String:
				AppendString(evaluator, key, evaluator.Text(value));
				break;
			case ValueKind.Array:
				evaluator.Descend(depth);
				key.Append('[');
				foreach (Value item in evaluator.Items(value))
				{
					AppendKey(evaluator, key, item, depth + 1);
				}

				key.Append(']');
				break;
			case ValueKind.Object:
				evaluator.Descend(depth);
				key.Append('{');
				foreach ((string name, Value member) in evaluator.Entries(value).OrderBy(entry => entry.Key, StringComparer.Ordinal))
				{
					AppendString(evaluator, key, name);
					AppendKey(evaluator, key, member, depth + 1);
				}

				key.Append('}');
				break;
			default:
				key.Append((char)('a' + (int)value.Kind));
				break;
		}
	}

	// The length in front keeps the text of a string apart from what follows it.
	private static void AppendString(Evaluator evaluator, StringBuilder key, string text)
	{
		evaluator.Charge(text.Length);
		key.Append(CultureInfo.InvariantCulture, $"\"{text.Length}:{text}");
	}

	// The number of items is known and paid for before any of them is made.
	private static Value Range(FunctionCall call)
	{
		long start = Bound(call, 0);
		long stop = Bound(call, 1);
		long step = call.Count > 2 ? Bound(call, 2) : 1;
		if (step == 0)
		{
			throw JmesPathErrors.InvalidValue("The function 'range' takes a step other than zero.");
		}

		// Int128 holds the distance between any two long values.
		Int128 distance = (Int128)stop - start;
		Int128 count = distance != 0 && Int128.Sign(distance) == Math.Sign(step) ? ((distance - Math.Sign(step)) / step) + 1 : 0;
		// MaxWork is an int, so any larger count is refused as it is, without overflowing the sum of the work.
		call.Evaluator.Charge((long)Int128.Min(count, 1L + int.MaxValue));
		Value[] items = new Value[(int)count];
		for (int index = 0; index < items.Length; index++)
		{
			items[index] = Value.Number((start + (index * step)).ToString(CultureInfo.InvariantCulture));
		}

		return Value.Array(items);
	}

	// A whole number within long. It has at most 19 digits, so no larger one is ever written out.
	private static long Bound(FunctionCall call, int index)
	{
		JsonNumber.Parts number = JsonNumber.Split(NumberText(call, index));
		if (number.Sign == 0)
		{
			return 0;
		}

		return number.Digits.Length <= number.Scale && number.Scale <= 19
			&& long.TryParse(
				(number.Sign < 0 ? "-" : string.Empty) + number.Digits.PadRight((int)number.Scale, '0'),
				NumberStyles.AllowLeadingSign,
				CultureInfo.InvariantCulture,
				out long value)
			? value
			: throw JmesPathErrors.InvalidValue("The function 'range' takes whole numbers within the range of a 64-bit integer.");
	}

	private static Value Chunk(FunctionCall call)
	{
		Value[] items = call.Items(0);
		JsonNumber.Parts size = JsonNumber.Split(NumberText(call, 1));
		if (size.Sign <= 0 || size.Digits.Length > size.Scale)
		{
			throw JmesPathErrors.InvalidValue("The function 'chunk' takes a whole number of at least one as size.");
		}

		// Ten digits are more than any array has items.
		long length = size.Scale > 10
			? int.MaxValue
			: long.Parse(size.Digits.PadRight((int)size.Scale, '0'), CultureInfo.InvariantCulture);
		int step = (int)Math.Min(length, int.MaxValue);
		int count = (items.Length / step) + (items.Length % step == 0 ? 0 : 1);

		// The items are copied into the chunks.
		call.Evaluator.Charge(items.Length);
		Value[] chunks = new Value[count];
		for (int index = 0; index < count; index++)
		{
			int start = index * step;
			chunks[index] = Value.Array(items[start..(start + Math.Min(step, items.Length - start))]);
		}

		return Produced(call, chunks);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath.Internal;

/// <content>
/// Arrays and objects.
/// </content>
internal static partial class BuiltInFunctions
{
	private static Value Contains(FunctionCall call)
	{
		Value subject = call.Value(0);
		Value search = call.Value(1);
		return subject.Kind switch
		{
			ValueKind.Array => Value.Boolean(call.Evaluator.Items(subject).Any(item => call.Evaluator.AreEqual(item, search))),
			ValueKind.String => Value.Boolean(search.Kind is ValueKind.String && Contained(call, call.Evaluator.Text(subject), call.Evaluator.Text(search))),
			_ => throw call.Wrong(0, "an array or a string"),
		};
	}

	private static bool Contained(FunctionCall call, string subject, string search)
	{
		call.Evaluator.Charge(TextSearch.Cost(subject.Length, search.Length));
		return TextSearch.IndexOf(subject.AsSpan(), search.AsSpan()) >= 0;
	}

	private static Value Join(FunctionCall call)
	{
		string glue = call.String(0);
		Value[] items = call.Items(1);
		string[] parts = new string[items.Length];
		long length = 0;
		for (int index = 0; index < items.Length; index++)
		{
			parts[index] = items[index].Kind is ValueKind.String
				? call.Evaluator.Text(items[index])
				: throw call.Wrong(1, "an array of strings");
			length += parts[index].Length + (index > 0 ? glue.Length : 0);
		}

		// Counted before it is built, because the result may be far longer than what it is built from.
		call.Evaluator.Charge(length);
		return Value.String(string.Join(glue, parts));
	}

	private static Value Keys(FunctionCall call)
		=> Produced(call, [.. call.Entries(0).Keys.Select(key => Produced(call, key))]);

	private static Value Values(FunctionCall call)
		=> Produced(call, [.. call.Entries(0).Values]);

	private static Value Map(FunctionCall call)
	{
		_ = call.Expression(0);
		return Produced(call, [.. call.Items(1).Select(item => call.Apply(0, item))]);
	}

	private static Value Merge(FunctionCall call)
	{
		OrderedDictionary<string, Value> merged = new(StringComparer.Ordinal);
		for (int index = 0; index < call.Count; index++)
		{
			foreach ((string key, Value value) in call.Entries(index))
			{
				call.Evaluator.Charge(key.Length);
				merged[key] = value;
			}
		}

		return Value.Object(merged);
	}

	private static Value Reverse(FunctionCall call)
	{
		Value value = call.Value(0);
		switch (value.Kind)
		{
			case ValueKind.Array:
				return Produced(call, [.. Enumerable.Reverse(call.Evaluator.Items(value))]);
			case ValueKind.String:
				int[] codePoints = CodePoints.Of(call.Evaluator.Text(value));
				Array.Reverse(codePoints);
				return Produced(call, CodePoints.ToText(codePoints));
			default:
				throw call.Wrong(0, "an array or a string");
		}
	}

	private static Value ToItems(FunctionCall call)
		=> Produced(call, [.. call.Entries(0).Select(entry => Produced(call, [Produced(call, entry.Key), entry.Value]))]);

	private static Value FromItems(FunctionCall call)
	{
		OrderedDictionary<string, Value> entries = new(StringComparer.Ordinal);
		foreach (Value item in call.Items(0))
		{
			if (item.Kind is not ValueKind.Array)
			{
				throw call.Wrong(0, "an array of key and value pairs");
			}

			Value[] pair = call.Evaluator.Items(item);
			if (pair.Length != 2 || pair[0].Kind is not ValueKind.String)
			{
				throw JmesPathErrors.InvalidValue("The function 'from_items' takes pairs of a string key and a value.");
			}

			string key = call.Evaluator.Text(pair[0]);
			call.Evaluator.Charge(key.Length);
			entries[key] = pair[1];
		}

		return Value.Object(entries);
	}

	private static Value GroupBy(FunctionCall call)
	{
		Value[] items = call.Items(0);
		_ = call.Expression(1);
		if (!Array.TrueForAll(items, item => item.Kind is ValueKind.Object))
		{
			throw call.Wrong(0, "an array of objects");
		}

		OrderedDictionary<string, List<Value>> groups = new(StringComparer.Ordinal);
		foreach (Value item in items)
		{
			Value key = call.Apply(1, item);
			if (key.IsNull)
			{
				continue;
			}

			string name = key.Kind is ValueKind.String ? call.Evaluator.Text(key) : throw call.Wrong(1, "an expression that gives a string");
			if (!groups.TryGetValue(name, out List<Value>? group))
			{
				call.Evaluator.Charge(1 + name.Length);
				groups.Add(name, group = []);
			}

			group.Add(item);
		}

		OrderedDictionary<string, Value> entries = new(StringComparer.Ordinal);
		foreach ((string name, List<Value> group) in groups)
		{
			entries.Add(name, Produced(call, [.. group]));
		}

		return Value.Object(entries);
	}

	private static Value Zip(FunctionCall call)
	{
		Value[][] arrays = new Value[call.Count][];
		for (int index = 0; index < arrays.Length; index++)
		{
			arrays[index] = call.Items(index);
		}

		Value[] zipped = new Value[arrays.Min(array => array.Length)];
		for (int index = 0; index < zipped.Length; index++)
		{
			zipped[index] = Produced(call, [.. arrays.Select(array => array[index])]);
		}

		return Produced(call, zipped);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath.Internal;

/// <content>
/// <c>pick</c>, <c>omit</c> and <c>flatten_deep</c>, extensions of this engine.
/// </content>
internal static partial class BuiltInFunctions
{
	// pick keeps the listed members and omit the others, in the order of the object.
	private static Value Select(FunctionCall call, bool listed)
	{
		OrderedDictionary<string, Value> members = call.Entries(0);
		HashSet<string> keys = new(StringComparer.Ordinal);
		foreach (Value key in call.Items(1))
		{
			if (key.Kind is not ValueKind.String)
			{
				throw call.Wrong(1, "an array of strings");
			}

			string name = call.Evaluator.Text(key);
			call.Evaluator.Charge(name.Length);
			keys.Add(name);
		}

		OrderedDictionary<string, Value> selected = new(StringComparer.Ordinal);
		foreach ((string name, Value value) in members)
		{
			// Looking a name up reads it.
			call.Evaluator.Charge(name.Length);
			if (keys.Contains(name) == listed)
			{
				selected.Add(name, value);
			}
		}

		call.Evaluator.Charge(selected.Count);
		return Value.Object(selected);
	}

	// The open arrays are on a stack of their own, so that deep nesting takes no calls. Items charges for what it reads.
	private static Value FlattenDeep(FunctionCall call)
	{
		List<Value> flat = [];
		Stack<(Value[] Items, int Next)> open = new();
		open.Push((call.Items(0), 0));
		while (open.TryPop(out (Value[] Items, int Next) array))
		{
			for (int index = array.Next; index < array.Items.Length; index++)
			{
				Value item = array.Items[index];
				if (item.Kind is not ValueKind.Array)
				{
					flat.Add(item);
					continue;
				}

				// Come back to the rest of this array after the one inside it.
				open.Push((array.Items, index + 1));
				call.Evaluator.Descend(open.Count);
				open.Push((call.Evaluator.Items(item), 0));
				break;
			}
		}

		return Produced(call, [.. flat]);
	}
}

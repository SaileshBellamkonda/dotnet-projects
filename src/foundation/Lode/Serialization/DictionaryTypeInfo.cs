// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;
using GoldBull.Lode.Serialization.Converters;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// The metadata of a dictionary, which is written as a map.
/// </summary>
/// <typeparam name="TDictionary">The type.</typeparam>
/// <typeparam name="TKey">The type of the keys.</typeparam>
/// <typeparam name="TValue">The type of the values.</typeparam>
/// <param name="keys">The text form of the keys.</param>
/// <param name="element">Gets the metadata of the values.</param>
/// <param name="create">Makes the dictionary from a filled one.</param>
/// <param name="valuesNullable">Whether a value may be null.</param>
internal sealed class DictionaryTypeInfo<TDictionary, TKey, TValue>(LodeKeyInfo<TKey> keys, Func<LodeTypeInfo<TValue>> element, Func<Dictionary<TKey, TValue>, TDictionary> create, bool valuesNullable) : LodeTypeInfo<TDictionary>
	where TDictionary : IEnumerable<KeyValuePair<TKey, TValue>>
	where TKey : notnull
{
	/// <inheritdoc/>
	internal override LodeNode Write(LodeNodeWriter writer, object value, int depth)
	{
		writer.Enter(depth);
		LodeTypeInfo<TValue> info = element();
		List<KeyValuePair<string, LodeNode>> entries = [];
		foreach ((TKey key, TValue item) in (TDictionary)value)
		{
			if (item is null && !valuesNullable && !info.AcceptsNull)
			{
				throw new InvalidOperationException("A value of the dictionary is null and not nullable.");
			}

			entries.Add(new(keys.Write(key), writer.Write(info, item, depth + 1)));
		}

		return new LodeMap(entries);
	}

	/// <inheritdoc/>
	private protected override bool TryBindValue(LodeBinder binder, LodeNode node, out object? value)
	{
		value = null;
		if (node is not LodeMap map)
		{
			return binder.DoesNotFit(node, Type);
		}

		LodeTypeInfo<TValue> info = element();
		Dictionary<TKey, TValue> items = new(map.Entries.Count, SeededComparer<TKey>.Instance);
		bool succeeded = true;
		for (int entry = 0; entry < map.Entries.Count && !binder.Full; entry++)
		{
			(string text, LodeNode child) = map.Entries[entry];
			binder.Push(text);
			if (!keys.TryRead(text, out TKey? key))
			{
				succeeded = binder.FailKey(DiagnosticCodes.GBLD0308, map, entry, DisplayName);
			}
			else if (binder.Bind(info, child, valuesNullable, out object? item))
			{
				// Bind gives null only for a type that admits it.
				items.Add(key, (TValue)item!);
			}
			else
			{
				succeeded = false;
			}

			binder.Pop();
		}

		if (succeeded && !binder.Full)
		{
			value = create(items);
			return true;
		}

		return false;
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// The metadata of an array, list or set type, all of which are written as a list.
/// </summary>
/// <typeparam name="TCollection">The type.</typeparam>
/// <typeparam name="TElement">The type of the elements.</typeparam>
/// <param name="element">Gets the metadata of the elements.</param>
/// <param name="create">Makes the collection from its elements.</param>
/// <param name="elementsNullable">Whether an element may be null.</param>
/// <param name="distinct">Whether two elements that the default comparer holds equal are an error, as for a set.</param>
internal sealed class ListTypeInfo<TCollection, TElement>(Func<LodeTypeInfo<TElement>> element, Func<List<TElement>, TCollection> create, bool elementsNullable, bool distinct = false) : LodeTypeInfo<TCollection>
	where TCollection : IEnumerable<TElement>
{
	/// <inheritdoc/>
	internal override LodeNode Write(LodeNodeWriter writer, object value, int depth)
	{
		writer.Enter(depth);
		LodeTypeInfo<TElement> info = element();
		List<LodeNode> items = [];
		foreach (TElement item in (TCollection)value)
		{
			if (item is null && !elementsNullable && !info.AcceptsNull)
			{
				throw new InvalidOperationException("An element is null and not nullable.");
			}

			items.Add(writer.Write(info, item, depth + 1));
		}

		return new LodeList(items);
	}

	/// <inheritdoc/>
	private protected override bool TryBindValue(LodeBinder binder, LodeNode node, out object? value)
	{
		value = null;
		if (node is not LodeList list)
		{
			return binder.DoesNotFit(node, Type);
		}

		LodeTypeInfo<TElement> info = element();
		List<TElement> items = new(list.Items.Count);
		HashSet<TElement>? seen = distinct ? new(SeededComparer<TElement>.Instance) : null;
		bool succeeded = true;
		for (int index = 0; index < list.Items.Count && !binder.Full; index++)
		{
			binder.Push(index);
			if (binder.Bind(info, list.Items[index], elementsNullable, out object? item))
			{
				// Bind gives null only for a type that admits it.
				TElement element = (TElement)item!;
				if (seen?.Add(element) == false)
				{
					succeeded = binder.DoesNotFit(list.Items[index], Type);
				}

				items.Add(element);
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

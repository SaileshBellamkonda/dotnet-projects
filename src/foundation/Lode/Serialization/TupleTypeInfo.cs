// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// The metadata of a tuple, a list with one element for each item.
/// </summary>
/// <typeparam name="T">The tuple.</typeparam>
/// <param name="items">The items, in order; their names are not used.</param>
/// <param name="create">Makes the tuple from the item values.</param>
internal sealed class TupleTypeInfo<T>(IReadOnlyList<LodeMember<T>> items, Func<LodeMemberValues, T> create) : LodeTypeInfo<T>
	where T : notnull
{
	/// <inheritdoc/>
	internal override LodeNode Write(LodeNodeWriter writer, object value, int depth)
	{
		writer.Enter(depth);
		List<LodeNode> written = new(items.Count);
		foreach (LodeMember<T> item in items)
		{
			object? part = item.Get((T)value);
			LodeTypeInfo info = item.Info();
			if (part is null && !item.IsNullable && !info.AcceptsNull)
			{
				throw new InvalidOperationException("An item of the tuple is null and not nullable.");
			}

			written.Add(writer.Write(info, part, depth + 1));
		}

		return new LodeList(written);
	}

	/// <inheritdoc/>
	private protected override bool TryBindValue(LodeBinder binder, LodeNode node, out object? value)
	{
		value = null;
		if (node is not LodeList list || list.Items.Count != items.Count)
		{
			return binder.DoesNotFit(node, Type);
		}

		LodeMemberValues values = new(items.Count);
		bool succeeded = true;
		for (int index = 0; index < items.Count && !binder.Full; index++)
		{
			binder.Push(index);
			if (binder.Bind(items[index].Info(), list.Items[index], items[index].IsNullable, out object? item))
			{
				values.Set(index, item);
			}
			else
			{
				succeeded = false;
			}

			binder.Pop();
		}

		value = succeeded && !binder.Full ? create(values) : null;
		return value is not null;
	}
}

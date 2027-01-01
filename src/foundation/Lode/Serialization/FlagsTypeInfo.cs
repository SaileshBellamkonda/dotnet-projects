// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// The metadata of a <c>[Flags]</c> enum, a list of member names.
/// </summary>
/// <typeparam name="T">The enum.</typeparam>
internal sealed class FlagsTypeInfo<T> : LodeTypeInfo<T>
	where T : struct, Enum
{
	private readonly Func<T, ulong> _toBits;
	private readonly Func<ulong, T> _fromBits;
	private readonly (string Name, ulong Bits)[] _members;
	private readonly Dictionary<string, ulong> _byName = new(StringComparer.Ordinal);

	/// <summary>Initializes the metadata.</summary>
	/// <param name="toBits">Gives the bits of a value.</param>
	/// <param name="fromBits">Gives the value of bits.</param>
	/// <param name="members">The names and values, in the order of declaration.</param>
	public FlagsTypeInfo(Func<T, ulong> toBits, Func<ulong, T> fromBits, IReadOnlyList<KeyValuePair<string, T>> members)
	{
		_toBits = toBits;
		_fromBits = fromBits;
		_members = [.. members.Select(m => (m.Key, toBits(m.Value)))];
		foreach ((string name, ulong bits) in _members)
		{
			_byName.Add(name, bits);
		}
	}

	/// <inheritdoc/>
	internal override LodeNode Write(LodeNodeWriter writer, object value, int depth)
	{
		writer.Enter(depth);
		ulong bits = _toBits((T)value);
		return new LodeList([.. Names(bits).Select(name => new LodeString(name))]);
	}

	/// <inheritdoc/>
	private protected override bool TryBindValue(LodeBinder binder, LodeNode node, out object? value)
	{
		value = null;
		if (node is not LodeList list)
		{
			return binder.DoesNotFit(node, Type);
		}

		ulong bits = 0;
		bool succeeded = true;
		for (int index = 0; index < list.Items.Count && !binder.Full; index++)
		{
			if (list.Items[index] is LodeString name && _byName.TryGetValue(name.Value, out ulong member))
			{
				bits |= member;
				continue;
			}

			binder.Push(index);
			succeeded = binder.DoesNotFit(list.Items[index], Type);
			binder.Pop();
		}

		value = succeeded ? _fromBits(bits) : null;
		return succeeded;
	}

	// A declared value is its own name; any other is made of the single bits, in the order of declaration.
	private List<string> Names(ulong bits)
	{
		foreach ((string name, ulong member) in _members)
		{
			if (member == bits)
			{
				return [name];
			}
		}

		List<string> names = [];
		ulong rest = bits;
		foreach ((string name, ulong member) in _members)
		{
			if (ulong.IsPow2(member) && (rest & member) != 0)
			{
				names.Add(name);
				rest &= ~member;
			}
		}

		return rest == 0 ? names : throw new InvalidOperationException("The flags value has a bit that no member covers.");
	}
}

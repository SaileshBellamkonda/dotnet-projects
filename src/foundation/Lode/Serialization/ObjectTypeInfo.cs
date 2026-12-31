// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// The metadata of a record or class, a newtype or a unit type.
/// </summary>
/// <typeparam name="T">The type.</typeparam>
internal sealed class ObjectTypeInfo<T> : LodeTypeInfo<T>
	where T : notnull
{
	private readonly LodeMember<T>[] _members;
	private readonly Func<LodeMemberValues, T> _create;
	private readonly bool _isNewtype;
	private readonly IReadOnlyList<LodeTag> _baseTags;
	private readonly Dictionary<string, int> _indexes = new(StringComparer.Ordinal);

	/// <summary>Initializes the metadata.</summary>
	/// <param name="members">The members.</param>
	/// <param name="create">Makes an object from the member values.</param>
	/// <param name="isNewtype">Whether the payload is the value of the only member.</param>
	/// <param name="baseTags">The tags under which the registries of the base types hold the type.</param>
	public ObjectTypeInfo(IReadOnlyList<LodeMember<T>> members, Func<LodeMemberValues, T> create, bool isNewtype, IReadOnlyList<LodeTag> baseTags)
	{
		_members = [.. members];
		_create = create;
		_isNewtype = isNewtype;
		_baseTags = baseTags;
		if (isNewtype && _members.Length != 1)
		{
			throw new ArgumentException("A newtype has exactly one member.", nameof(isNewtype));
		}

		for (int index = 0; index < _members.Length; index++)
		{
			_indexes.Add(_members[index].Name, index);
		}
	}

	private bool IsUnit => _members.Length == 0;

	/// <inheritdoc/>
	internal override bool TryBind(LodeBinder binder, LodeNode node, out object? value)
	{
		value = null;
		if (node is LodeTagged tagged)
		{
			bool registered = _baseTags.Any(t => t.Tag == tagged.Name || t.ReadAliases.Contains(tagged.Name, StringComparer.Ordinal));
			return registered ? TryBindPayload(binder, tagged.Payload, tagged, out value) : binder.Unregistered(tagged, Type);
		}

		return IsUnit ? binder.DoesNotFit(node, Type) : TryBindPayload(binder, node, node, out value);
	}

	/// <inheritdoc/>
	internal override bool TryBindPayload(LodeBinder binder, LodeNode? payload, LodeNode at, out object? value)
	{
		value = null;
		LodeMemberValues values = new(_members.Length);
		if (IsUnit)
		{
			if (payload is not null)
			{
				return binder.DoesNotFit(payload, Type);
			}
		}
		else if (payload is null)
		{
			return binder.DoesNotFit(at, Type);
		}
		else if (_isNewtype)
		{
			if (!binder.Bind(_members[0].Info(), payload, _members[0].IsNullable, out object? inner))
			{
				return false;
			}

			values.Set(0, inner);
		}
		else if (payload is not LodeMap map)
		{
			return binder.DoesNotFit(payload, Type);
		}
		else if (!TryBindMembers(binder, map, values))
		{
			return false;
		}

		value = _create(values);
		return true;
	}

	/// <inheritdoc/>
	internal override LodeNode Write(LodeNodeWriter writer, object value, int depth)
	{
		CheckRuntimeType(value);
		if (!IsUnit)
		{
			// Only a unit type has no payload.
			return WritePayload(writer, value, depth)!;
		}

		string[] tags = [.. _baseTags.Select(t => t.Tag).Distinct(StringComparer.Ordinal)];
		return tags.Length == 1
			? new LodeTagged(tags[0], null)
			: throw new InvalidOperationException("A unit value needs exactly one tag, and the registries give none or several.");
	}

	/// <inheritdoc/>
	internal override LodeNode? WritePayload(LodeNodeWriter writer, object value, int depth)
	{
		CheckRuntimeType(value);
		if (IsUnit)
		{
			return null;
		}

		if (_isNewtype)
		{
			writer.EnterNewtype();
			LodeNode wrapped = WriteMember(writer, _members[0], (T)value, depth);
			writer.LeaveNewtype();
			return wrapped;
		}

		writer.Enter(depth);
		KeyValuePair<string, LodeNode>[] entries = new KeyValuePair<string, LodeNode>[_members.Length];
		for (int index = 0; index < entries.Length; index++)
		{
			entries[index] = new(_members[index].Name, WriteMember(writer, _members[index], (T)value, depth + 1));
		}

		return new LodeMap(entries);
	}

	// Writing the members of a subclass as those of its base would lose data.
	private static void CheckRuntimeType(object value)
	{
		if (value.GetType() != typeof(T))
		{
			throw new InvalidOperationException("The runtime type of the value is not the declared type, and no registry holds it.");
		}
	}

	private static LodeNode WriteMember(LodeNodeWriter writer, LodeMember<T> member, T owner, int depth)
	{
		object? value = member.Get(owner);
		LodeTypeInfo info = member.Info();
		return value is null && !member.IsNullable && !info.AcceptsNull
			? throw new InvalidOperationException($"The member '{member.Name}' is null and not nullable.")
			: writer.Write(info, value, depth);
	}

	private bool TryBindMembers(LodeBinder binder, LodeMap map, LodeMemberValues values)
	{
		bool succeeded = true;
		bool[] seen = new bool[_members.Length];
		for (int entry = 0; entry < map.Entries.Count && !binder.Full; entry++)
		{
			(string key, LodeNode node) = map.Entries[entry];
			if (!_indexes.TryGetValue(key, out int index))
			{
				succeeded = binder.FailKey(DiagnosticCodes.GBLD0506, map, entry, key);
				continue;
			}

			seen[index] = true;
			binder.Push(key);
			if (binder.Bind(_members[index].Info(), node, _members[index].IsNullable, out object? value))
			{
				values.Set(index, value);
			}
			else
			{
				succeeded = false;
			}

			binder.Pop();
		}

		for (int index = 0; index < _members.Length; index++)
		{
			if (seen[index] || _members[index].HasDefault)
			{
				continue;
			}

			if (_members[index].IsNullable)
			{
				values.Set(index, null);
			}
			else
			{
				succeeded = binder.Fail(DiagnosticCodes.GBLD0505, map, _members[index].Name);
			}
		}

		return succeeded && !binder.Full;
	}
}

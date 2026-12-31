// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Serialization.Converters;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// Makes serializer metadata. The source generator calls these methods.
/// </summary>
/// <remarks>
/// <para>
/// Supports the code that the source generator emits. It is not for direct use.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class LodeMetadata
{
	private static readonly LodeKeyInfo<string> _stringKeys = new(
		(string text, [MaybeNullWhen(false)] out string key) =>
		{
			key = text;
			return true;
		},
		key => key);

	/// <summary>Makes the metadata of a record or class, a newtype or, without members, a unit type.</summary>
	/// <typeparam name="T">The type.</typeparam>
	/// <param name="members">The members, in an order that <paramref name="create"/> relies on.</param>
	/// <param name="create">Makes an object from the values that a document gave.</param>
	/// <param name="isNewtype">Whether the payload of a tag is the value of the only member.</param>
	/// <param name="baseTags">The tags under which the registries of the base types hold the type.</param>
	/// <returns>The metadata.</returns>
	public static LodeTypeInfo<T> CreateObject<T>(IReadOnlyList<LodeMember<T>> members, Func<LodeMemberValues, T> create, bool isNewtype = false, params IReadOnlyList<LodeTag> baseTags)
		where T : notnull
	{
		ArgumentNullException.ThrowIfNull(members);
		ArgumentNullException.ThrowIfNull(create);
		ArgumentNullException.ThrowIfNull(baseTags);
		return new ObjectTypeInfo<T>(members, create, isNewtype, baseTags);
	}

	/// <summary>Makes the metadata of an enum, which is written as the name of a member.</summary>
	/// <typeparam name="T">The enum.</typeparam>
	/// <param name="members">The names and values, in the order of declaration.</param>
	/// <returns>The metadata.</returns>
	public static LodeTypeInfo<T> CreateEnum<T>(params IReadOnlyList<KeyValuePair<string, T>> members)
		where T : struct, Enum
	{
		ArgumentNullException.ThrowIfNull(members);
		Dictionary<string, T> values = new(StringComparer.Ordinal);
		Dictionary<T, string> names = [];
		foreach ((string name, T value) in members)
		{
			values.Add(name, value);
			// The name declared first is written.
			_ = names.TryAdd(value, name);
		}

		return new ScalarTypeInfo<T>(
			(LodeNode node, [MaybeNullWhen(false)] out T value) =>
			{
				value = default;
				return node is LodeString text && values.TryGetValue(text.Value, out value);
			},
			value => names.TryGetValue(value, out string? name)
				? new LodeString(name)
				: throw new InvalidOperationException("The enum value has no declared name."));
	}

	/// <summary>Makes the metadata of a nullable value type.</summary>
	/// <typeparam name="T">The value type.</typeparam>
	/// <param name="value">Gets the metadata of the value type.</param>
	/// <returns>The metadata.</returns>
	public static LodeTypeInfo<T?> CreateNullable<T>(Func<LodeTypeInfo<T>> value)
		where T : struct
	{
		ArgumentNullException.ThrowIfNull(value);
		return new NullableTypeInfo<T>(value);
	}

	/// <summary>Makes the metadata of an array or list type.</summary>
	/// <typeparam name="TCollection">The type.</typeparam>
	/// <typeparam name="TElement">The type of the elements.</typeparam>
	/// <param name="element">Gets the metadata of the elements.</param>
	/// <param name="create">Makes the collection from its elements.</param>
	/// <param name="elementsNullable">Whether an element may be null.</param>
	/// <returns>The metadata.</returns>
	public static LodeTypeInfo<TCollection> CreateList<TCollection, TElement>(Func<LodeTypeInfo<TElement>> element, Func<List<TElement>, TCollection> create, bool elementsNullable = false)
		where TCollection : IEnumerable<TElement>
	{
		ArgumentNullException.ThrowIfNull(element);
		ArgumentNullException.ThrowIfNull(create);
		return new ListTypeInfo<TCollection, TElement>(element, create, elementsNullable);
	}

	/// <summary>Makes the metadata of a set type, which is written as a list.</summary>
	/// <typeparam name="TSet">The type.</typeparam>
	/// <typeparam name="TElement">The type of the elements.</typeparam>
	/// <param name="element">Gets the metadata of the elements.</param>
	/// <param name="create">Makes the set from its elements, which are distinct by the default comparer.</param>
	/// <param name="elementsNullable">Whether an element may be null.</param>
	/// <returns>The metadata.</returns>
	public static LodeTypeInfo<TSet> CreateSet<TSet, TElement>(Func<LodeTypeInfo<TElement>> element, Func<List<TElement>, TSet> create, bool elementsNullable = false)
		where TSet : IEnumerable<TElement>
	{
		ArgumentNullException.ThrowIfNull(element);
		ArgumentNullException.ThrowIfNull(create);
		return new ListTypeInfo<TSet, TElement>(element, create, elementsNullable, distinct: true);
	}

	/// <summary>Makes the metadata of a dictionary with string keys.</summary>
	/// <typeparam name="TDictionary">The type.</typeparam>
	/// <typeparam name="TValue">The type of the values.</typeparam>
	/// <param name="value">Gets the metadata of the values.</param>
	/// <param name="create">Makes the dictionary from a filled one.</param>
	/// <param name="valuesNullable">Whether a value may be null.</param>
	/// <returns>The metadata.</returns>
	public static LodeTypeInfo<TDictionary> CreateMap<TDictionary, TValue>(Func<LodeTypeInfo<TValue>> value, Func<Dictionary<string, TValue>, TDictionary> create, bool valuesNullable = false)
		where TDictionary : IEnumerable<KeyValuePair<string, TValue>>
		=> CreateMap<TDictionary, string, TValue>(_stringKeys, value, create, valuesNullable);

	/// <summary>Makes the metadata of a dictionary with keys of another type.</summary>
	/// <typeparam name="TDictionary">The type.</typeparam>
	/// <typeparam name="TKey">The type of the keys.</typeparam>
	/// <typeparam name="TValue">The type of the values.</typeparam>
	/// <param name="keys">The text form of the keys.</param>
	/// <param name="value">Gets the metadata of the values.</param>
	/// <param name="create">Makes the dictionary from a filled one.</param>
	/// <param name="valuesNullable">Whether a value may be null.</param>
	/// <returns>The metadata.</returns>
	public static LodeTypeInfo<TDictionary> CreateMap<TDictionary, TKey, TValue>(LodeKeyInfo<TKey> keys, Func<LodeTypeInfo<TValue>> value, Func<Dictionary<TKey, TValue>, TDictionary> create, bool valuesNullable = false)
		where TDictionary : IEnumerable<KeyValuePair<TKey, TValue>>
		where TKey : notnull
	{
		ArgumentNullException.ThrowIfNull(keys);
		ArgumentNullException.ThrowIfNull(value);
		ArgumentNullException.ThrowIfNull(create);
		return new DictionaryTypeInfo<TDictionary, TKey, TValue>(keys, value, create, valuesNullable);
	}

	/// <summary>Gets the comparer of the sets and dictionaries that are bound from a document.</summary>
	/// <typeparam name="T">The type of the elements or keys.</typeparam>
	/// <returns>The default equality, with hash codes that a sender cannot predict for numbers, characters and identifiers.</returns>
	public static IEqualityComparer<T> HashComparer<T>()
		=> SeededComparer<T>.Instance;

	/// <summary>Makes the key form of an enum, the name of a member.</summary>
	/// <typeparam name="T">The enum.</typeparam>
	/// <param name="members">The names and values, in the order of declaration.</param>
	/// <returns>The key form.</returns>
	public static LodeKeyInfo<T> CreateEnumKey<T>(params IReadOnlyList<KeyValuePair<string, T>> members)
		where T : struct, Enum
	{
		ArgumentNullException.ThrowIfNull(members);
		Dictionary<string, T> values = new(StringComparer.Ordinal);
		Dictionary<T, string> names = [];
		foreach ((string name, T member) in members)
		{
			// The name declared first is the only one a key is written, and read, with.
			if (names.TryAdd(member, name))
			{
				values.Add(name, member);
			}
		}

		return new LodeKeyInfo<T>(
			(string text, out T key) => values.TryGetValue(text, out key),
			key => names.TryGetValue(key, out string? name) ? name : throw new InvalidOperationException("The enum value has no declared name."));
	}

	/// <summary>Makes the metadata of a <c>[Flags]</c> enum, a list of member names.</summary>
	/// <typeparam name="T">The enum.</typeparam>
	/// <param name="toBits">Gives the bits of a value.</param>
	/// <param name="fromBits">Gives the value of bits.</param>
	/// <param name="members">The names and values, in the order of declaration.</param>
	/// <returns>The metadata.</returns>
	public static LodeTypeInfo<T> CreateFlags<T>(Func<T, ulong> toBits, Func<ulong, T> fromBits, params IReadOnlyList<KeyValuePair<string, T>> members)
		where T : struct, Enum
	{
		ArgumentNullException.ThrowIfNull(toBits);
		ArgumentNullException.ThrowIfNull(fromBits);
		ArgumentNullException.ThrowIfNull(members);
		return new FlagsTypeInfo<T>(toBits, fromBits, members);
	}

	/// <summary>Makes the metadata of a tuple, a list with one element for each item.</summary>
	/// <typeparam name="T">The tuple.</typeparam>
	/// <param name="items">The items in order; their names are not used.</param>
	/// <param name="create">Makes the tuple from the item values.</param>
	/// <returns>The metadata.</returns>
	public static LodeTypeInfo<T> CreateTuple<T>(IReadOnlyList<LodeMember<T>> items, Func<LodeMemberValues, T> create)
		where T : notnull
	{
		ArgumentNullException.ThrowIfNull(items);
		ArgumentNullException.ThrowIfNull(create);
		return new TupleTypeInfo<T>(items, create);
	}

	/// <summary>Makes the metadata of a base type with a closed registry.</summary>
	/// <typeparam name="TBase">The base type.</typeparam>
	/// <param name="entries">The entries of the registry.</param>
	/// <param name="tagSwitch">Finds the entry of a tag, read aliases included.</param>
	/// <param name="defaultEntry">The index of the default entry, or -1 without one.</param>
	/// <returns>The metadata.</returns>
	public static LodeTypeInfo<TBase> CreatePolymorphic<TBase>(IReadOnlyList<LodeRegistryEntry> entries, LodeTagSwitch tagSwitch, int defaultEntry = -1)
		where TBase : class
	{
		ArgumentNullException.ThrowIfNull(entries);
		ArgumentNullException.ThrowIfNull(tagSwitch);
		return new PolymorphismRegistry<TBase>(entries, tagSwitch, defaultEntry);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Serialization;

/// <summary>
/// Makes serializer metadata. The source generator calls these methods; a program may call them by hand.
/// </summary>
public static class LodeMetadata
{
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

	/// <summary>Makes the metadata of a dictionary with string keys.</summary>
	/// <typeparam name="TDictionary">The type.</typeparam>
	/// <typeparam name="TValue">The type of the values.</typeparam>
	/// <param name="value">Gets the metadata of the values.</param>
	/// <param name="create">Makes the dictionary from a filled one.</param>
	/// <param name="valuesNullable">Whether a value may be null.</param>
	/// <returns>The metadata.</returns>
	public static LodeTypeInfo<TDictionary> CreateMap<TDictionary, TValue>(Func<LodeTypeInfo<TValue>> value, Func<Dictionary<string, TValue>, TDictionary> create, bool valuesNullable = false)
		where TDictionary : IEnumerable<KeyValuePair<string, TValue>>
	{
		ArgumentNullException.ThrowIfNull(value);
		ArgumentNullException.ThrowIfNull(create);
		return new DictionaryTypeInfo<TDictionary, TValue>(value, create, valuesNullable);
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

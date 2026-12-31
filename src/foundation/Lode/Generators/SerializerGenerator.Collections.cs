// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Lode.Generators;

/// <content>Lists, sets and dictionaries.</content>
internal sealed partial class SerializerGenerator
{
	private const string COLLECTIONS = "global::System.Collections.";
	private const string KEYS = "global::GoldBull.Lode.Serialization.Converters.KeyConverters.";

	private void WriteCollection(int index, CollectionShape shape, Location? at, ISymbol source)
	{
		string name = _infos[index].Type;
		int inner = Require(shape.Element, asObject: false, at, source);
		if (inner < 0)
		{
			return;
		}

		string element = Symbols.Qualified(shape.Element);
		string nullable = shape.Element.NullableAnnotation == NullableAnnotation.Annotated ? "true" : "false";
		string arguments = shape.Key is null ? $"{name}, {element}" : $"{name}, {Symbols.Qualified(shape.Key)}, {element}";
		string keys = shape.Key is null ? string.Empty : KeyForm(shape.Key) + ", ";
		Factory(index, name, $"{METADATA}{shape.Method}<{arguments}>({keys}() => Info{inner}, static items => {shape.Create}, {nullable})");
	}

	// The text form of a key type, or null when a key of the type is not supported.
	private string? KeyForm(ITypeSymbol key)
	{
		if (key.TypeKind == TypeKind.Enum)
		{
			return Symbols.Find(key, "System.FlagsAttribute") is null && IsReachableEnum(key)
				? $"{METADATA}CreateEnumKey<{Symbols.Qualified(key)}>({Members(key)})"
				: null;
		}

		return key.SpecialType switch
		{
			SpecialType.System_Char => KEYS + "Char",
			SpecialType.System_SByte => KEYS + "SByte",
			SpecialType.System_Byte => KEYS + "Byte",
			SpecialType.System_Int16 => KEYS + "Int16",
			SpecialType.System_UInt16 => KEYS + "UInt16",
			SpecialType.System_Int32 => KEYS + "Int32",
			SpecialType.System_UInt32 => KEYS + "UInt32",
			SpecialType.System_Int64 => KEYS + "Int64",
			SpecialType.System_UInt64 => KEYS + "UInt64",
			_ => Symbols.Bare(key) switch
			{
				"global::System.Int128" => KEYS + "Int128",
				"global::System.UInt128" => KEYS + "UInt128",
				"global::System.Numerics.BigInteger" => KEYS + "BigInteger",
				"global::System.Guid" => KEYS + "Guid",
				_ => null,
			},
		};
	}

	private bool TryCollection(ITypeSymbol type, [NotNullWhen(true)] out CollectionShape? shape)
	{
		shape = null;
		if (type is IArrayTypeSymbol { Rank: 1 } array)
		{
			shape = new CollectionShape("CreateList", array.ElementType, "items.ToArray()", null);
		}
		else if (type is INamedTypeSymbol { IsGenericType: true } named)
		{
			shape = named.TypeArguments.Length == 1 ? Sequence(named) : Dictionary(named);
		}

		return shape is not null;
	}

	private static CollectionShape? Sequence(INamedTypeSymbol type)
	{
		ITypeSymbol element = type.TypeArguments[0];
		string e = Symbols.Qualified(element);
		const string generic = COLLECTIONS + "Generic.";
		const string immutable = COLLECTIONS + "Immutable.";
		const string model = COLLECTIONS + "ObjectModel.";
		const string reversed = "global::System.Linq.Enumerable.Reverse(items)";
		string comparer = Comparer(element);
		string hash = HashComparer(element);
		(string Method, string Create)? found = type.OriginalDefinition.ToDisplayString() switch
		{
			"System.Collections.Generic.List<T>"
				or "System.Collections.Generic.IList<T>"
				or "System.Collections.Generic.IReadOnlyList<T>"
				or "System.Collections.Generic.ICollection<T>"
				or "System.Collections.Generic.IReadOnlyCollection<T>"
				or "System.Collections.Generic.IEnumerable<T>" => ("CreateList", "items"),
			"System.Collections.Generic.LinkedList<T>" => ("CreateList", $"new {generic}LinkedList<{e}>(items)"),
			"System.Collections.Generic.Queue<T>" => ("CreateList", $"new {generic}Queue<{e}>(items)"),

			// A stack enumerates from its top, so it is filled from the last element to the first.
			"System.Collections.Generic.Stack<T>" => ("CreateList", $"new {generic}Stack<{e}>({reversed})"),
			"System.Collections.ObjectModel.ReadOnlyCollection<T>" => ("CreateList", $"new {model}ReadOnlyCollection<{e}>(items)"),
			"System.Collections.ObjectModel.ObservableCollection<T>" => ("CreateList", $"new {model}ObservableCollection<{e}>(items)"),
			"System.Collections.ObjectModel.ReadOnlyObservableCollection<T>"
				=> ("CreateList", $"new {model}ReadOnlyObservableCollection<{e}>(new {model}ObservableCollection<{e}>(items))"),
			"System.Collections.Immutable.ImmutableArray<T>" => ("CreateList", $"{immutable}ImmutableArray.CreateRange(items)"),
			"System.Collections.Immutable.ImmutableList<T>"
				or "System.Collections.Immutable.IImmutableList<T>" => ("CreateList", $"{immutable}ImmutableList.CreateRange(items)"),
			"System.Collections.Immutable.ImmutableQueue<T>"
				or "System.Collections.Immutable.IImmutableQueue<T>" => ("CreateList", $"{immutable}ImmutableQueue.CreateRange(items)"),
			"System.Collections.Immutable.ImmutableStack<T>"
				or "System.Collections.Immutable.IImmutableStack<T>" => ("CreateList", $"{immutable}ImmutableStack.CreateRange({reversed})"),
			"System.Collections.Generic.HashSet<T>"
				or "System.Collections.Generic.ISet<T>"
				or "System.Collections.Generic.IReadOnlySet<T>" => ("CreateSet", $"new {generic}HashSet<{e}>(items, {hash})"),
			"System.Collections.Generic.SortedSet<T>" when IsComparable(element) => ("CreateSet", $"new {generic}SortedSet<{e}>(items, {comparer})"),
			"System.Collections.Frozen.FrozenSet<T>" => ("CreateSet", $"{COLLECTIONS}Frozen.FrozenSet.ToFrozenSet(items, {hash})"),
			"System.Collections.ObjectModel.ReadOnlySet<T>" => ("CreateSet", $"new {model}ReadOnlySet<{e}>(new {generic}HashSet<{e}>(items, {hash}))"),
			"System.Collections.Immutable.ImmutableHashSet<T>"
				or "System.Collections.Immutable.IImmutableSet<T>" => ("CreateSet", $"{immutable}ImmutableHashSet.CreateRange({hash}, items)"),
			"System.Collections.Immutable.ImmutableSortedSet<T>" when IsComparable(element) => ("CreateSet", $"{immutable}ImmutableSortedSet.CreateRange({comparer}, items)"),
			_ => null,
		};

		return found is { } kind ? new CollectionShape(kind.Method, element, kind.Create, null) : null;
	}

	private static string HashComparer(ITypeSymbol type)
		=> $"{METADATA}HashComparer<{Symbols.Qualified(type)}>()";

	// A sorted set compares its elements, so their type must say how.
	private static bool IsComparable(ITypeSymbol type)
	{
		ITypeSymbol compared = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
			? nullable.TypeArguments[0]
			: type;
		return compared.SpecialType == SpecialType.System_String
			|| compared.AllInterfaces.Any(i => i.OriginalDefinition.ToDisplayString() is "System.IComparable" or "System.IComparable<T>"
				&& (i.TypeArguments.Length == 0 || SymbolEqualityComparer.Default.Equals(i.TypeArguments[0], compared)));
	}

	// Strings are sorted by their ordinals, whatever the culture of the program.
	private static string Comparer(ITypeSymbol type)
		=> type.SpecialType == SpecialType.System_String
			? "global::System.StringComparer.Ordinal"
			: $"{COLLECTIONS}Generic.Comparer<{Symbols.Qualified(type)}>.Default";

	private CollectionShape? Dictionary(INamedTypeSymbol type)
	{
		if (type.TypeArguments.Length != 2)
		{
			return null;
		}

		ITypeSymbol key = type.TypeArguments[0];
		ITypeSymbol value = type.TypeArguments[1];
		string arguments = $"<{Symbols.Qualified(key)}, {Symbols.Qualified(value)}>";
		const string generic = COLLECTIONS + "Generic.";
		const string immutable = COLLECTIONS + "Immutable.";
		string hash = HashComparer(key);
		string? create = type.OriginalDefinition.ToDisplayString() switch
		{
			"System.Collections.Generic.Dictionary<TKey, TValue>"
				or "System.Collections.Generic.IDictionary<TKey, TValue>"
				or "System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>" => "items",
			"System.Collections.Generic.SortedDictionary<TKey, TValue>" => $"new {generic}SortedDictionary{arguments}(items, {Comparer(key)})",
			"System.Collections.Generic.SortedList<TKey, TValue>" => $"new {generic}SortedList{arguments}(items, {Comparer(key)})",
			"System.Collections.Concurrent.ConcurrentDictionary<TKey, TValue>" => $"new {COLLECTIONS}Concurrent.ConcurrentDictionary{arguments}(items, {hash})",
			"System.Collections.ObjectModel.ReadOnlyDictionary<TKey, TValue>" => $"new {COLLECTIONS}ObjectModel.ReadOnlyDictionary{arguments}(items)",
			"System.Collections.Frozen.FrozenDictionary<TKey, TValue>" => $"{COLLECTIONS}Frozen.FrozenDictionary.ToFrozenDictionary(items, {hash})",
			"System.Collections.Immutable.ImmutableDictionary<TKey, TValue>"
				or "System.Collections.Immutable.IImmutableDictionary<TKey, TValue>" => $"{immutable}ImmutableDictionary.CreateRange({hash}, items)",
			"System.Collections.Immutable.ImmutableSortedDictionary<TKey, TValue>" => $"{immutable}ImmutableSortedDictionary.CreateRange({Comparer(key)}, items)",
			_ => null,
		};

		bool text = key.SpecialType == SpecialType.System_String;
		return create is null || (!text && KeyForm(key) is null) ? null : new CollectionShape("CreateMap", value, create, text ? null : key);
	}
}

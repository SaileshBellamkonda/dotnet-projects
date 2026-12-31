// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Lode.Generators;

/// <content>Converters, enums, pairs and tuples.</content>
internal sealed partial class SerializerGenerator
{
	private static string? Converter(ITypeSymbol type)
	{
		string? name = type.SpecialType switch
		{
			SpecialType.System_Boolean => "Boolean",
			SpecialType.System_SByte => "SByte",
			SpecialType.System_Byte => "Byte",
			SpecialType.System_Int16 => "Int16",
			SpecialType.System_UInt16 => "UInt16",
			SpecialType.System_Int32 => "Int32",
			SpecialType.System_UInt32 => "UInt32",
			SpecialType.System_Int64 => "Int64",
			SpecialType.System_UInt64 => "UInt64",
			SpecialType.System_Decimal => "Decimal",
			SpecialType.System_Double => "Double",
			SpecialType.System_Single => "Single",
			SpecialType.System_String => "String",
			SpecialType.System_Char => "Char",
			SpecialType.System_DateTime => "DateTime",
			_ => null,
		};
		if (name is null)
		{
			name = type is IArrayTypeSymbol { Rank: 1, ElementType.SpecialType: SpecialType.System_Byte }
				? "Bytes"
				: Symbols.Bare(type) switch
				{
					"global::System.Int128" => "Int128",
					"global::System.UInt128" => "UInt128",
					"global::System.Numerics.BigInteger" => "BigInteger",
					"global::System.DateTimeOffset" => "DateTimeOffset",
					"global::System.DateOnly" => "DateOnly",
					"global::System.TimeOnly" => "TimeOnly",
					"global::System.TimeSpan" => "TimeSpan",
					"global::System.Guid" => "Guid",
					"global::System.Net.IPAddress" => "IPAddress",
					"global::System.Uri" => "Uri",
					"global::System.Memory<byte>" => "MemoryBytes",
					"global::System.ReadOnlyMemory<byte>" => "ReadOnlyMemoryBytes",
					"global::System.Collections.Immutable.ImmutableArray<byte>" => "ImmutableBytes",
					"global::System.Version" => "Version",
					"global::System.Net.IPEndPoint" => "IPEndPoint",
					"global::System.Net.IPNetwork" => "IPNetwork",
					"global::System.Text.RegularExpressions.Regex" => "Regex",
					"global::GoldBull.Lode.Model.LodeNode" => "Node",
					_ => null,
				};
		}

		return name is null ? null : CONVERTERS + name;
	}

	private static bool IsPair(ITypeSymbol type)
		=> type is INamedTypeSymbol named && named.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.KeyValuePair<TKey, TValue>";

	// The items of a tuple and the member that reaches each, or null for a type that is no tuple.
	private static List<(ITypeSymbol Type, string Access)>? TupleItems(ITypeSymbol type)
	{
		if (type is not INamedTypeSymbol named)
		{
			return null;
		}

		if (named.IsTupleType)
		{
			return [.. named.TupleElements.Select((element, index) => (element.Type, $"Item{index + 1}"))];
		}

		string definition = named.OriginalDefinition.ToDisplayString();
		if (definition == "System.ValueTuple<T1>")
		{
			return [(named.TypeArguments[0], "Item1")];
		}

		if (!definition.StartsWith("System.Tuple<", StringComparison.Ordinal))
		{
			return null;
		}

		// A tuple of more than seven items keeps the others in a tuple of its own.
		List<(ITypeSymbol, string)> items = [];
		string path = string.Empty;
		for (INamedTypeSymbol? current = named; current is not null;)
		{
			int direct = Math.Min(current.TypeArguments.Length, 7);
			for (int index = 0; index < direct; index++)
			{
				items.Add((current.TypeArguments[index], $"{path}Item{index + 1}"));
			}

			current = current.TypeArguments.Length > 7 ? current.TypeArguments[7] as INamedTypeSymbol : null;
			path += "Rest.";
		}

		return items;
	}

	// The names are written out here, so that nothing asks the enum for them at run time.
	private static string Members(ITypeSymbol type)
	{
		string name = Symbols.Qualified(type);
		return string.Join(", ", type.GetMembers()
			.OfType<IFieldSymbol>()
			.Where(f => f.HasConstantValue)
			.Select(f => $"new global::System.Collections.Generic.KeyValuePair<string, {name}>({PolymorphismGenerator.Literal(f.Name)}, {name}.{Escape(f.Name)})"));
	}

	private bool IsReachableEnum(ITypeSymbol type)
		=> type.TypeKind == TypeKind.Enum && _compilation.IsSymbolAccessibleWithin(type, _context);

	private void WriteEnum(int index, ITypeSymbol type)
	{
		string name = _infos[index].Type;
		// A signed value is widened through the unsigned type of its width, so that its sign bit stays one bit.
		string unsigned = ((INamedTypeSymbol)type).EnumUnderlyingType?.SpecialType switch
		{
			SpecialType.System_SByte => "(byte)",
			SpecialType.System_Int16 => "(ushort)",
			SpecialType.System_Int32 => "(uint)",
			SpecialType.System_Int64 => "(ulong)",
			_ => string.Empty,
		};
		string factory = Symbols.Find(type, "System.FlagsAttribute") is null
			? $"{METADATA}CreateEnum<{name}>({Members(type)})"
			: $"{METADATA}CreateFlags<{name}>(static value => unchecked((ulong){unsigned}value), static bits => unchecked(({name})bits), {Members(type)})";
		Factory(index, name, factory);
	}

	private void WritePair(int index, INamedTypeSymbol type, Location? at, ISymbol source)
	{
		string name = _infos[index].Type;
		List<(ITypeSymbol Type, string Access)> parts = [(type.TypeArguments[0], "Key"), (type.TypeArguments[1], "Value")];
		if (MemberList(name, parts, ["key", "value"], at, source) is not { } members)
		{
			return;
		}

		string arguments = string.Join(", ", parts.Select((p, i) => $"values.Get<{Symbols.Qualified(p.Type)}>({i})!"));
		Factory(index, name,
			$"{METADATA}CreateObject<{name}>(\n\t\t\t{members},\n\t\t\tstatic values => new {name}({arguments}),\n\t\t\tfalse,\n\t\t\tglobal::System.Array.Empty<global::GoldBull.Lode.Serialization.LodeTag>())");
	}

	private void WriteTuple(int index, INamedTypeSymbol type, List<(ITypeSymbol Type, string Access)> items, Location? at, ISymbol source)
	{
		string name = _infos[index].Type;
		if (MemberList(name, items, [.. items.Select((_, i) => $"item{i + 1}")], at, source) is not { } members)
		{
			return;
		}

		List<string> values = [.. items.Select((p, i) => $"values.Get<{Symbols.Qualified(p.Type)}>({i})!")];
		// A tuple of one item has no literal form.
		string construction = type.IsTupleType && values.Count > 1 ? $"({string.Join(", ", values)})" : ConstructTuple(type, values, 0);
		Factory(index, name, $"{METADATA}CreateTuple<{name}>(\n\t\t\t{members},\n\t\t\tstatic values => {construction})");
	}

	private static string ConstructTuple(INamedTypeSymbol type, List<string> values, int first)
	{
		List<string> arguments = [.. values.Skip(first).Take(7)];
		if (type.TypeArguments.Length > 7 && type.TypeArguments[7] is INamedTypeSymbol rest)
		{
			arguments.Add(ConstructTuple(rest, values, first + 7));
		}

		return $"new {Symbols.Qualified(type)}({string.Join(", ", arguments)})";
	}

	// The member list of a pair or tuple, or null when a part has no metadata.
	private string? MemberList(string owner, List<(ITypeSymbol Type, string Access)> parts, IReadOnlyList<string> keys, Location? at, ISymbol source)
	{
		StringBuilder members = new($"new global::GoldBull.Lode.Serialization.LodeMember<{owner}>[]\n\t\t\t{{\n");
		for (int position = 0; position < parts.Count; position++)
		{
			(ITypeSymbol type, string access) = parts[position];
			int inner = Require(type, asObject: false, at, source);
			if (inner < 0)
			{
				return null;
			}

			bool nullable = type.NullableAnnotation == NullableAnnotation.Annotated || type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
			members.Append($"\t\t\t\tnew({PolymorphismGenerator.Literal(keys[position])}, () => Info{inner}, static value => value.{access}, {(nullable ? "true" : "false")}),\n");
		}

		return members.Append("\t\t\t}").ToString();
	}
}

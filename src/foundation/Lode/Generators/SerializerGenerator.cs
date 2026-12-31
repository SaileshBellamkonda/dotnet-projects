// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using Microsoft.CodeAnalysis.CSharp;

namespace GoldBull.Lode.Generators;

/// <summary>
/// Writes the metadata of one context: a metadata object for each listed type and for each type that they reach.
/// </summary>
internal sealed class SerializerGenerator
{
	private const string CONVERTERS = "global::GoldBull.Lode.Serialization.Converters.PrimitiveConverters.";
	private const string METADATA = "global::GoldBull.Lode.Serialization.LodeMetadata.";
	private const string INFO = "global::GoldBull.Lode.Serialization.LodeTypeInfo";

	private readonly Compilation _compilation;
	private readonly INamedTypeSymbol _context;
	private readonly Location? _listedAt;
	private readonly CancellationToken _cancellationToken;
	private readonly List<DiagnosticModel> _diagnostics = [];
	private readonly Dictionary<string, int> _indexes = new(StringComparer.Ordinal);
	private readonly List<(string Type, string? Converter, ITypeSymbol Symbol)> _infos = [];
	private readonly List<(int Index, ITypeSymbol Type, bool AsObject, ISymbol Source)> _pending = [];
	private readonly StringBuilder _factories = new();
	private readonly StringBuilder _accessors = new();
	// Set when no metadata can be written: the context is then a stub, so that only the errors of the generator show.
	private bool _unusable;

	private SerializerGenerator(Compilation compilation, INamedTypeSymbol context, Location? listedAt, CancellationToken cancellationToken)
	{
		_compilation = compilation;
		_context = context;
		_listedAt = listedAt;
		_cancellationToken = cancellationToken;
	}

	public static ContextModel Generate(Compilation compilation, INamedTypeSymbol context, CancellationToken cancellationToken)
	{
		List<AttributeData> listed = [.. Symbols.FindAll(context, Symbols.SERIALIZABLE)];
		SerializerGenerator generator = new(compilation, context, Symbols.LocationOf(listed[0]), cancellationToken);
		List<(string Type, int Index)> lookup = [];
		foreach (AttributeData attribute in listed)
		{
			if (attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Value is ITypeSymbol root)
			{
				int index = generator.Require(root, asObject: false, Symbols.LocationOf(attribute), root);
				if (index >= 0)
				{
					lookup.Add((Symbols.Bare(root.WithNullableAnnotation(NullableAnnotation.NotAnnotated)), index));
				}
			}
		}

		generator.Drain();
		return generator.Build(lookup);
	}

	// Gives the index of the metadata of a type, or -1 when it has none; the factory is written later.
	private int Require(ITypeSymbol type, bool asObject, Location? at, ISymbol source)
	{
		type = type.WithNullableAnnotation(NullableAnnotation.NotAnnotated);
		string key = (asObject ? "object " : string.Empty) + Symbols.Qualified(type);
		if (_indexes.TryGetValue(key, out int existing))
		{
			return existing;
		}

		string? converter = asObject ? null : Converter(type);
		if (converter is null && !IsSupportable(type))
		{
			Unsupported(type, at);
			return -1;
		}

		int index = _infos.Count;
		_indexes.Add(key, index);
		_infos.Add((Symbols.Qualified(type), converter, type));
		if (converter is null)
		{
			_pending.Add((index, type, asObject, source));
		}

		return index;
	}

	// A list, not the call stack, holds the types still to be written, so deep type graphs are no risk.
	private void Drain()
	{
		for (int next = 0; next < _pending.Count; next++)
		{
			_cancellationToken.ThrowIfCancellationRequested();
			(int index, ITypeSymbol type, bool asObject, ISymbol source) = _pending[next];
			Write(index, type, asObject, source);
		}
	}

	private void Write(int index, ITypeSymbol type, bool asObject, ISymbol source)
	{
		Location? at = Where(source);
		string name = _infos[index].Type;
		if (!asObject && type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
		{
			ITypeSymbol value = ((INamedTypeSymbol)type).TypeArguments[0];
			int inner = Require(value, asObject: false, at, source);
			Factory(index, name, $"{METADATA}CreateNullable<{Symbols.Qualified(value)}>(() => Info{inner})");
		}
		else if (!asObject && TryCollection(type, out ITypeSymbol? element, out bool map, out string? create))
		{
			int inner = Require(element, asObject: false, at, source);
			string elementName = Symbols.Qualified(element);
			string nullable = element.NullableAnnotation == NullableAnnotation.Annotated ? "true" : "false";
			string method = map ? "CreateMap" : "CreateList";
			Factory(index, name, $"{METADATA}{method}<{name}, {elementName}>(() => Info{inner}, static items => {create}, {nullable})");
		}
		else if (!asObject && Symbols.Find(type, Symbols.POLYMORPHIC) is not null)
		{
			WritePolymorphic(index, (INamedTypeSymbol)type, at);
		}
		else
		{
			WriteObject(index, type as INamedTypeSymbol, at, source);
		}
	}

	private void WritePolymorphic(int index, INamedTypeSymbol type, Location? at)
	{
		RegistryModel registry = PolymorphismGenerator.Read(type, _compilation);
		if (registry.Diagnostics.Count > 0)
		{
			Refuse(type, registry.Diagnostics);
			return;
		}

		List<int> entries = [];
		foreach (RegistryEntryModel entry in registry.Entries)
		{
			INamedTypeSymbol derived = Symbols.FindAll(type, Symbols.DERIVED)
				.Select(a => a.ConstructorArguments[0].Value)
				.OfType<INamedTypeSymbol>()
				.First(t => Symbols.Bare(t) == entry.TypeName);
			entries.Add(Require(derived, asObject: true, at, derived));
		}

		PolymorphismGenerator.Emit(_factories, index, _infos[index].Type, registry, entries);
	}

	private void WriteObject(int index, INamedTypeSymbol? type, Location? at, ISymbol source)
	{
		ObjectShape? shape = type is null ? null : ObjectShape.Create(type, _compilation, _context);
		if (type is null || shape is null)
		{
			Unsupported(type, at ?? Where(source));
			return;
		}

		List<(string Tag, IReadOnlyList<string> Aliases)> baseTags = [];
		INamedTypeSymbol? wrapping = null;
		foreach (INamedTypeSymbol baseType in Symbols.Bases(type).Where(b => Symbols.Find(b, Symbols.POLYMORPHIC) is not null))
		{
			foreach (AttributeData attribute in Symbols.FindAll(baseType, Symbols.DERIVED))
			{
				if (Symbols.TryEntry(attribute, out INamedTypeSymbol? derived, out string? tag)
					&& SymbolEqualityComparer.Default.Equals(derived, type))
				{
					baseTags.Add((tag, [.. PolymorphismGenerator.Strings(attribute, "ReadAliases")]));
					wrapping = Symbols.IsNewtype(attribute) ? baseType : wrapping;
				}
			}
		}

		if (shape.Members.Count == 0 && baseTags.Count == 0 && Symbols.Find(type, Symbols.POLYMORPHIC) is null)
		{
			Report("GBLD0702", $"the unit type '{type.Name}' is in no registry", _listedAt);
			return;
		}

		bool newtype = wrapping is not null;
		if (wrapping is not null && shape.Members.Count != 1)
		{
			Refuse(wrapping, [DiagnosticModel.Create("GBLD0702", $"the newtype '{type.Name}' has not exactly one member", null)]);
			return;
		}

		string name = _infos[index].Type;
		StringBuilder members = new();
		List<string> arguments = [];
		List<string> initializers = [];
		List<string> assignments = [];
		for (int position = 0; position < shape.Members.Count; position++)
		{
			ShapeMember member = shape.Members[position];
			IPropertySymbol property = member.Property;
			int inner = Require(property.Type, asObject: false, Where(property), property);
			if (inner < 0)
			{
				return;
			}

			string memberType = Symbols.Qualified(property.Type);
			string nullable = member.IsNullable ? "true" : "false";
			string hasDefault = member.HasDefault ? "true" : "false";
			string escaped = Escape(property.Name);
			members.Append($"\t\t\t\tnew({PolymorphismGenerator.Literal(member.Key)}, () => Info{inner}, static value => value.{escaped}, {nullable}, {hasDefault}),\n");

			string get = $"values.Get<{memberType}>({position})!";
			if (position < shape.ParameterCount)
			{
				arguments.Add(member.HasDefault && member.Parameter is { } parameter ? $"values.Has({position}) ? {get} : {Default(parameter)}" : get);
			}
			else if (!member.HasDefault)
			{
				initializers.Add($"{escaped} = {get}");
			}
			else if (property.SetMethod is { IsInitOnly: false })
			{
				assignments.Add($"if (values.Has({position}))\n\t\t\t\t{{\n\t\t\t\t\tresult.{escaped} = {get};\n\t\t\t\t}}");
			}
			else
			{
				// An initializer would override the default, so an init-only property is set through an accessor.
				if (property.ContainingType.IsGenericType)
				{
					Unsupported(type, Where(property));
					return;
				}

				string owner = Symbols.Bare(property.ContainingType);
				string byReference = property.ContainingType.IsValueType ? "ref " : string.Empty;
				string accessor = $"Set{index}_{position}";
				_accessors.Append($"\t[global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Method, Name = \"set_{property.Name}\")]\n");
				_accessors.Append($"\tprivate static extern void {accessor}({byReference}{owner} target, {memberType} value);\n\n");
				assignments.Add($"if (values.Has({position}))\n\t\t\t\t{{\n\t\t\t\t\t{accessor}({byReference}result, {get});\n\t\t\t\t}}");
			}
		}

		string initializer = initializers.Count == 0 ? string.Empty : " { " + string.Join(", ", initializers) + " }";
		string construction = $"new {name}({string.Join(", ", arguments)}){initializer}";
		string body = assignments.Count == 0
			? $"static values => {construction}"
			: $"static values =>\n\t\t\t{{\n\t\t\t\t{name} result = {construction};\n\t\t\t\t{string.Join("\n\t\t\t\t", assignments)}\n\t\t\t\treturn result;\n\t\t\t}}";
		string tags = string.Concat(baseTags.Select(t => $"new({PolymorphismGenerator.Literal(t.Tag)}{string.Concat(t.Aliases.Select(a => ", " + PolymorphismGenerator.Literal(a)))}), "));
		Factory(index, name,
			$"{METADATA}CreateObject<{name}>(\n\t\t\tnew global::GoldBull.Lode.Serialization.LodeMember<{name}>[]\n\t\t\t{{\n{members}\t\t\t}},\n\t\t\t{body},\n\t\t\t{(newtype ? "true" : "false")},\n\t\t\tnew global::GoldBull.Lode.Serialization.LodeTag[] {{ {tags}}})");
	}

	// The registry step reports the faults of a registry in source; it never sees one of a referenced assembly.
	private void Refuse(INamedTypeSymbol registry, IEnumerable<DiagnosticModel> faults)
	{
		_unusable = true;
		if (registry.DeclaringSyntaxReferences.Length == 0)
		{
			foreach (DiagnosticModel fault in faults)
			{
				Report(fault.Id, fault.Argument, _listedAt);
			}
		}
	}

	private void Factory(int index, string name, string expression)
		=> _factories.Append($"\tprivate {INFO}<{name}> Create{index}()\n\t\t=> {expression};\n\n");

	private static string Escape(string identifier)
		=> SyntaxFacts.GetKeywordKind(identifier) != SyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(identifier) != SyntaxKind.None
			? "@" + identifier
			: identifier;

	private static string Default(IParameterSymbol parameter)
	{
		object? value = parameter.ExplicitDefaultValue;
		string type = Symbols.Qualified(parameter.Type);
		switch (value)
		{
			case null:
				return "default!";
			case double number when double.IsNaN(number) || double.IsInfinity(number):
				return $"(double.{Special(number)})";
			case float number when float.IsNaN(number) || float.IsInfinity(number):
				return $"(float.{Special(number)})";
			default:
				return $"({type})({SymbolDisplay.FormatPrimitive(value, quoteStrings: true, useHexadecimalNumbers: false)})";
		}
	}

	private static string Special(double number)
		=> double.IsNaN(number) ? "NaN" : number > 0 ? "PositiveInfinity" : "NegativeInfinity";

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
					"global::GoldBull.Lode.Model.LodeNode" => "Node",
					_ => null,
				};
		}

		return name is null ? null : CONVERTERS + name;
	}

	private static bool TryCollection(ITypeSymbol type, [NotNullWhen(true)] out ITypeSymbol? element, out bool map, [NotNullWhen(true)] out string? create)
	{
		element = null;
		map = false;
		create = null;
		if (type is IArrayTypeSymbol { Rank: 1 } array)
		{
			element = array.ElementType;
			create = "items.ToArray()";
			return true;
		}

		if (type is not INamedTypeSymbol { IsGenericType: true } named)
		{
			return false;
		}

		switch (named.OriginalDefinition.ToDisplayString())
		{
			case "System.Collections.Generic.List<T>":
			case "System.Collections.Generic.IList<T>":
			case "System.Collections.Generic.IReadOnlyList<T>":
			case "System.Collections.Generic.ICollection<T>":
			case "System.Collections.Generic.IReadOnlyCollection<T>":
			case "System.Collections.Generic.IEnumerable<T>":
				element = named.TypeArguments[0];
				create = "items";
				return true;
			case "System.Collections.Generic.Dictionary<TKey, TValue>":
			case "System.Collections.Generic.IDictionary<TKey, TValue>":
			case "System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>":
				element = named.TypeArguments[1];
				create = "items";
				map = true;
				return named.TypeArguments[0].SpecialType == SpecialType.System_String;
			default:
				return false;
		}
	}

	private bool IsSupportable(ITypeSymbol type)
		=> type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
			|| TryCollection(type, out _, out _, out _)
			|| (type is INamedTypeSymbol named && (Symbols.Find(named, Symbols.POLYMORPHIC) is not null
				|| ObjectShape.Create(named, _compilation, _context) is not null));

	private Location? Where(ISymbol? source)
		=> source?.Locations.FirstOrDefault(l => l.IsInSource) ?? _listedAt;

	private void Unsupported(ITypeSymbol? type, Location? at)
		=> Report("GBLD0701", type?.ToDisplayString() ?? "?", at ?? _listedAt);

	private void Report(string id, string argument, Location? at)
	{
		_unusable = true;
		_diagnostics.Add(DiagnosticModel.Create(id, argument, at));
	}

	private ContextModel Build(List<(string Type, int Index)> lookup)
	{
		StringBuilder header = new("// <auto-generated/>\n#nullable enable annotations\n#pragma warning disable CS0612, CS0618, CS1591\n");
		StringBuilder footer = new("}\n");
		if (!_context.ContainingNamespace.IsGlobalNamespace)
		{
			header.Append($"namespace {_context.ContainingNamespace.ToDisplayString()};\n");
		}

		string opening = string.Empty;
		for (INamedTypeSymbol outer = _context.ContainingType; outer is not null; outer = outer.ContainingType)
		{
			opening = $"partial {(outer.IsRecord ? "record " : string.Empty)}{(outer.TypeKind == TypeKind.Struct ? "struct" : outer.IsRecord ? string.Empty : "class")} {outer.Name}\n{{\n" + opening;
			footer.Append("}\n");
		}

		header.Append(opening).Append($"partial class {_context.Name}\n{{\n");

		StringBuilder body = new();
		if (_context.InstanceConstructors.All(c => c.IsImplicitlyDeclared))
		{
			body.Append($"\tpublic static {_context.Name} Default {{ get; }} = new();\n\n");
			body.Append($"\tpublic {_context.Name}()\n\t{{\n\t}}\n\n");
			body.Append($"\tpublic {_context.Name}(global::GoldBull.Lode.Serialization.LodeSerializerOptions? options)\n\t\t: base(options)\n\t{{\n\t}}\n\n");
		}

		if (_unusable)
		{
			body.Append("\tpublic override global::GoldBull.Lode.Serialization.LodeTypeInfo? GetTypeInfo(global::System.Type type)\n\t\t=> null;\n");
		}
		else
		{
			for (int index = 0; index < _infos.Count; index++)
			{
				(string type, string? converter, _) = _infos[index];
				if (converter is not null)
				{
					body.Append($"\tprivate static {INFO}<{type}> Info{index} => {converter};\n\n");
				}
				else
				{
					body.Append($"\tprivate {INFO}<{type}>? _info{index};\n\n\tprivate {INFO}<{type}> Info{index} => _info{index} ??= Create{index}();\n\n");
				}
			}

			body.Append(_factories).Append(_accessors);
			body.Append($"\tpublic override global::GoldBull.Lode.Serialization.LodeTypeInfo? GetTypeInfo(global::System.Type type)\n\t{{\n");

			// The listed types come first, so that they win over a reached type that differs only in reference nullability.
			IEnumerable<(string Type, int Index)> reached = _indexes
				.Where(p => !p.Key.StartsWith("object ", StringComparison.Ordinal))
				.OrderBy(p => p.Value)
				.Select(p => (Symbols.Bare(_infos[p.Value].Symbol), p.Value));
			HashSet<string> seen = new(StringComparer.Ordinal);
			foreach ((string type, int index) in lookup.Concat(reached))
			{
				if (seen.Add(type))
				{
					body.Append($"\t\tif (type == typeof({type}))\n\t\t{{\n\t\t\treturn Info{index};\n\t\t}}\n\n");
				}
			}

			body.Append("\t\treturn null;\n\t}\n");
		}

		return new ContextModel(
			_context.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat).Replace('<', '_').Replace('>', '_') + ".g.cs",
			header.ToString(),
			body.ToString(),
			footer.ToString(),
			new EquatableArray<DiagnosticModel>(_diagnostics.ToImmutableArray()));
	}
}

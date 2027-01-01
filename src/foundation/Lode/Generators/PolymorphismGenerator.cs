// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;
using System.Text;

namespace GoldBull.Lode.Generators;

/// <summary>
/// Reads the registry of a polymorphic base type, checks its rules and writes its metadata.
/// </summary>
internal static class PolymorphismGenerator
{
	private static readonly HashSet<string> _standardTags = new(StringComparer.Ordinal)
	{
		"duration", "datetime", "date", "time", "decimal", "uuid", "ip", "uri", "hex", "b64", "f64",
	};

	/// <summary>Reads and checks the registry of a type.</summary>
	public static RegistryModel Read(INamedTypeSymbol baseType, Compilation compilation)
	{
		List<DiagnosticModel> diagnostics = [];
		List<RegistryEntryModel> entries = [];
		HashSet<ITypeSymbol> types = new(SymbolEqualityComparer.Default);
		HashSet<string> names = new(StringComparer.Ordinal);
		foreach (AttributeData attribute in Symbols.FindAll(baseType, Symbols.DERIVED))
		{
			// An argument of the wrong kind is already a compiler error.
			if (!Symbols.TryEntry(attribute, out INamedTypeSymbol? derived, out string? tag))
			{
				continue;
			}

			string[] aliases = [.. Strings(attribute, "ReadAliases")];
			bool newtype = Symbols.IsNewtype(attribute);
			void Report(string reason)
				=> diagnostics.Add(DiagnosticModel.Create("GBLD0702", reason, Symbols.LocationOf(attribute)));

			// A private type nested beside its base type is bound by a context nested there.
			ObjectShape? shape = ObjectShape.Create(derived, compilation, (ISymbol?)baseType.ContainingType ?? compilation.Assembly);
			if (!Symbols.IsAssignable(derived, baseType))
			{
				Report($"'{derived.Name}' is not assignable to '{baseType.Name}'");
			}
			else if (!types.Add(derived))
			{
				Report($"'{derived.Name}' is in two entries");
			}
			else if (new[] { tag }.Concat(aliases).FirstOrDefault(n => !IsUserTag(n)) is string invalid)
			{
				Report($"'{invalid}' is a standard tag or no tag name");
			}
			else if (new[] { tag }.Concat(aliases).FirstOrDefault(n => !names.Add(n)) is string repeated)
			{
				Report($"the tag '{repeated}' is used twice");
			}
			else if (derived.IsAbstract || derived.IsUnboundGenericType)
			{
				Report($"'{derived.Name}' cannot be constructed");
			}
			else if (shape is null)
			{
				Report($"'{derived.Name}' cannot be bound: it needs one usable constructor and distinct keys");
			}
			else if (newtype && DisagreesAboutNewtype(baseType, derived))
			{
				Report($"another registry holds '{derived.Name}' without IsNewtype");
			}
			else if (newtype && shape.Members.Count != 1)
			{
				Report($"the newtype '{derived.Name}' has not exactly one member");
			}
			else
			{
				string payload = newtype ? "newtype" : shape.Members.Count == 0 ? "unit" : "record";
				entries.Add(new RegistryEntryModel(Symbols.Bare(derived), Symbols.FullName(derived), tag, new EquatableArray<string>(aliases.ToImmutableArray()), payload));
			}
		}

		string? defaultTag = null;
		if (Symbols.Find(baseType, Symbols.DEFAULT) is { } defaults && defaults.ConstructorArguments.Length == 1 && defaults.ConstructorArguments[0].Value is INamedTypeSymbol chosen)
		{
			defaultTag = entries.FirstOrDefault(e => e.TypeName == Symbols.Bare(chosen))?.Tag;
			if (defaultTag is null && diagnostics.Count == 0)
			{
				diagnostics.Add(DiagnosticModel.Create("GBLD0702", $"the default '{chosen.Name}' is not a derived type", Symbols.LocationOf(defaults)));
			}
		}

		return new RegistryModel(
			Symbols.FullName(baseType),
			defaultTag,
			new EquatableArray<RegistryEntryModel>(entries.ToImmutableArray()),
			new EquatableArray<DiagnosticModel>(diagnostics.ToImmutableArray()));
	}

	/// <summary>Writes the creation of the metadata of a polymorphic base type.</summary>
	public static void Emit(StringBuilder code, int index, string baseType, RegistryModel registry, IReadOnlyList<int> entryInfos)
	{
		const string metadata = "global::GoldBull.Lode.Serialization.LodeMetadata";
		int chosen = -1;
		code.Append($"\tprivate global::GoldBull.Lode.Serialization.LodeTypeInfo<{baseType}> Create{index}()\n\t\t=> {metadata}.CreatePolymorphic<{baseType}>(\n");
		code.Append("\t\t\tnew global::GoldBull.Lode.Serialization.LodeRegistryEntry[]\n\t\t\t{\n");
		for (int entry = 0; entry < registry.Entries.Count; entry++)
		{
			RegistryEntryModel model = registry.Entries[entry];
			chosen = model.Tag == registry.DefaultTag ? entry : chosen;
			string aliases = string.Concat(model.Aliases.Select(a => ", " + Literal(a)));
			code.Append($"\t\t\t\tnew({Literal(model.Tag)}, () => Info{entryInfos[entry]}{aliases}),\n");
		}

		code.Append($"\t\t\t}},\n\t\t\tstatic tag => Find{index}(tag),\n\t\t\t{chosen});\n\n");

		// The tags are compared as their UTF-8 bytes.
		code.Append($"\tprivate static int Find{index}(global::System.ReadOnlySpan<byte> tag)\n\t{{\n");
		for (int entry = 0; entry < registry.Entries.Count; entry++)
		{
			RegistryEntryModel model = registry.Entries[entry];
			string condition = string.Join(" || ", new[] { model.Tag }.Concat(model.Aliases)
				.Select(n => $"global::System.MemoryExtensions.SequenceEqual(tag, {Literal(n)}u8)"));
			code.Append($"\t\tif ({condition})\n\t\t{{\n\t\t\treturn {entry};\n\t\t}}\n\n");
		}

		code.Append("\t\treturn -1;\n\t}\n\n");
	}

	public static string Literal(string text)
		=> Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(text, quote: true);

	public static IEnumerable<string> Strings(AttributeData attribute, string name)
		=> attribute.NamedArguments.Where(a => a.Key == name && !a.Value.IsNull).SelectMany(a => a.Value.Values).Select(v => v.Value).OfType<string>();

	// Reported by the registry that says IsNewtype, so that one disagreement gives one error.
	private static bool DisagreesAboutNewtype(INamedTypeSymbol baseType, INamedTypeSymbol derived)
		=> Symbols.Bases(derived)
			.Where(other => !SymbolEqualityComparer.Default.Equals(other, baseType) && Symbols.Find(other, Symbols.POLYMORPHIC) is not null)
			.SelectMany(other => Symbols.FindAll(other, Symbols.DERIVED))
			.Any(attribute => Symbols.TryEntry(attribute, out INamedTypeSymbol? held, out _)
				&& SymbolEqualityComparer.Default.Equals(held, derived)
				&& !Symbols.IsNewtype(attribute));

	private static bool IsUserTag(string name)
		=> !_standardTags.Contains(name)
			&& name.Split('.').All(part => part.Length > 0
				&& (char.IsLetter(part[0]) || part[0] == '_')
				&& part.All(c => char.IsLetterOrDigit(c) || c is '_' or '-'));
}

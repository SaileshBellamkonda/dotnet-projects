// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Lode.Generators;

/// <summary>
/// The names and symbol questions that the steps of the generator share.
/// </summary>
internal static class Symbols
{
	public const string ATTRIBUTES = "GoldBull.Lode.Serialization.Attributes.";
	public const string SERIALIZABLE = ATTRIBUTES + "LodeSerializableAttribute";
	public const string POLYMORPHIC = ATTRIBUTES + "LodePolymorphicAttribute";
	public const string DERIVED = ATTRIBUTES + "LodeDerivedTypeAttribute";
	public const string DEFAULT = ATTRIBUTES + "LodeDefaultTypeAttribute";

	private static readonly SymbolDisplayFormat _fullName = new(
		globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
		typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
		genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters);

	public static string Qualified(ITypeSymbol type)
		=> type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier));

	public static string Bare(ITypeSymbol type)
		=> type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

	public static string FullName(ITypeSymbol type)
		=> type.ToDisplayString(_fullName);

	/// <summary>Reads the derived type and the tag of an entry; an argument of the wrong kind is already a compiler error.</summary>
	public static bool TryEntry(AttributeData attribute, [NotNullWhen(true)] out INamedTypeSymbol? derived, [NotNullWhen(true)] out string? tag)
	{
		bool complete = attribute.ConstructorArguments.Length == 2;
		derived = complete ? attribute.ConstructorArguments[0].Value as INamedTypeSymbol : null;
		tag = complete ? attribute.ConstructorArguments[1].Value as string : null;
		return derived is not null && tag is not null;
	}

	public static AttributeData? Find(ISymbol symbol, string attribute)
		=> symbol.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == attribute);

	public static IEnumerable<AttributeData> FindAll(ISymbol symbol, string attribute)
		=> symbol.GetAttributes().Where(a => a.AttributeClass?.ToDisplayString() == attribute);

	public static bool IsNewtype(AttributeData attribute)
		=> attribute.NamedArguments.Any(a => a.Key == "IsNewtype" && a.Value.Value is true);

	public static Location? LocationOf(AttributeData attribute)
		=> attribute.ApplicationSyntaxReference is { } reference ? Location.Create(reference.SyntaxTree, reference.Span) : null;

	public static bool IsAssignable(ITypeSymbol derived, ITypeSymbol target)
	{
		for (ITypeSymbol? current = derived; current is not null; current = current.BaseType)
		{
			if (SymbolEqualityComparer.Default.Equals(current, target))
			{
				return true;
			}
		}

		return derived.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, target));
	}

	// The base classes and interfaces of a type, without the type itself.
	public static IEnumerable<INamedTypeSymbol> Bases(ITypeSymbol type)
	{
		for (INamedTypeSymbol? current = type.BaseType; current is not null; current = current.BaseType)
		{
			yield return current;
		}

		foreach (INamedTypeSymbol implemented in type.AllInterfaces)
		{
			yield return implemented;
		}
	}
}

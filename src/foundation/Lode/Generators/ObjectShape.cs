// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Lode.Generators;

/// <summary>
/// The members and the constructor through which a record or class is bound.
/// </summary>
internal sealed class ObjectShape
{
	/// <summary>Gets the bound members, the constructor parameters first and in their order.</summary>
	public List<ShapeMember> Members { get; } = [];

	/// <summary>Gets how many of the members are constructor parameters.</summary>
	public int ParameterCount { get; private set; }

	/// <summary>Reads the shape of a type.</summary>
	/// <param name="type">The type.</param>
	/// <param name="compilation">The compilation, which judges accessibility.</param>
	/// <param name="within">The place that has to reach the type, its constructor and its setters.</param>
	/// <returns>The shape, or <see langword="null"/> when the type cannot be bound.</returns>
	public static ObjectShape? Create(INamedTypeSymbol type, Compilation compilation, ISymbol within)
	{
		if (type.TypeKind is not (TypeKind.Class or TypeKind.Struct) || type.IsAbstract || type.IsStatic || type.IsRefLikeType
			|| type.SpecialType != SpecialType.None || IsFrameworkType(type) || !compilation.IsSymbolAccessibleWithin(type, within))
		{
			return null;
		}

		IMethodSymbol? constructor = ChooseConstructor(type, compilation, within);
		if (constructor is null)
		{
			return null;
		}

		List<IPropertySymbol> properties = Properties(type);
		ObjectShape shape = new() { ParameterCount = constructor.Parameters.Length };
		foreach (IParameterSymbol parameter in constructor.Parameters)
		{
			IPropertySymbol? property = properties.FirstOrDefault(p => string.Equals(p.Name, parameter.Name, StringComparison.OrdinalIgnoreCase));
			if (property is null || !SymbolEqualityComparer.Default.Equals(property.Type, parameter.Type))
			{
				return null;
			}

			properties.Remove(property);
			shape.Members.Add(new ShapeMember(property, parameter, parameter.HasExplicitDefaultValue));
		}

		foreach (IPropertySymbol property in properties)
		{
			if (property.SetMethod is null || !compilation.IsSymbolAccessibleWithin(property.SetMethod, within))
			{
				continue;
			}

			bool initialized = property.DeclaringSyntaxReferences.Any(r => r.GetSyntax() is PropertyDeclarationSyntax { Initializer: not null });
			shape.Members.Add(new ShapeMember(property, null, initialized && !property.IsRequired));
		}

		HashSet<string> keys = new(StringComparer.Ordinal);
		foreach (ShapeMember member in shape.Members)
		{
			if (!keys.Add(member.Key))
			{
				return null;
			}
		}

		return shape;
	}

	private static bool IsFrameworkType(INamedTypeSymbol type)
	{
		string name = type.ContainingNamespace?.ToDisplayString() ?? string.Empty;
		return name == "System" || name.StartsWith("System.", StringComparison.Ordinal);
	}

	private static IMethodSymbol? ChooseConstructor(INamedTypeSymbol type, Compilation compilation, ISymbol within)
	{
		List<IMethodSymbol> constructors =
		[
			.. type.InstanceConstructors.Where(c => compilation.IsSymbolAccessibleWithin(c, within)
				&& !(c.IsImplicitlyDeclared && type.TypeKind == TypeKind.Struct)
				&& !(c.Parameters.Length == 1 && SymbolEqualityComparer.Default.Equals(c.Parameters[0].Type, type))),
		];
		if (constructors.Count == 0 && type.TypeKind == TypeKind.Struct)
		{
			return type.InstanceConstructors.FirstOrDefault(c => c.Parameters.Length == 0);
		}

		return constructors.Count == 1 ? constructors[0] : constructors.FirstOrDefault(c => c.Parameters.Length == 0);
	}

	private static List<IPropertySymbol> Properties(INamedTypeSymbol type)
	{
		List<INamedTypeSymbol> chain = [];
		for (INamedTypeSymbol? current = type; current is { SpecialType: SpecialType.None }; current = current.BaseType)
		{
			chain.Add(current);
		}

		// Base members first, in the order of declaration; a member that hides or overrides one takes its place.
		List<IPropertySymbol> properties = [];
		for (int index = chain.Count - 1; index >= 0; index--)
		{
			foreach (IPropertySymbol property in chain[index].GetMembers().OfType<IPropertySymbol>())
			{
				if (property is { IsStatic: false, IsIndexer: false, DeclaredAccessibility: Accessibility.Public, GetMethod.DeclaredAccessibility: Accessibility.Public })
				{
					int existing = properties.FindIndex(p => p.Name == property.Name);
					if (existing < 0)
					{
						properties.Add(property);
					}
					else
					{
						properties[existing] = property;
					}
				}
			}
		}

		return properties;
	}
}

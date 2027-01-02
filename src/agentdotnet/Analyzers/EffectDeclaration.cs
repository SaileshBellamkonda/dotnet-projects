// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// The declaration that governs a piece of code: the effects it lists and the member or type it is written on.
/// </summary>
/// <param name="Effects">The declared effects.</param>
/// <param name="Symbol">The member or type that carries the attribute.</param>
/// <param name="Attribute">The attribute itself.</param>
internal readonly record struct EffectDeclaration(DeclaredEffects Effects, ISymbol Symbol, AttributeData Attribute)
{
	private const string NAMESPACE = "GoldBull.AgentDotNet.Annotations";

	private const string ATTRIBUTE = "EffectsAttribute";

	/// <summary>
	/// Gets the name a message calls the declaring member or type by.
	/// </summary>
	/// <value>The type name, or the type and member name; an accessor is named after its property.</value>
	public string Subject => Symbol switch
	{
		INamedTypeSymbol type => type.Name,
		IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor } => "new " + Symbol.ContainingType.Name,
		IMethodSymbol { AssociatedSymbol: { } associated } => Symbol.ContainingType.Name + "." + associated.Name,
		_ => Symbol.ContainingType.Name + "." + Symbol.Name,
	};

	/// <summary>
	/// Finds the nearest declaration of a member: its own, that of the property of an accessor, then those of the types
	/// around it. A declaration is not inherited from an overridden or implemented member.
	/// </summary>
	/// <param name="member">The member the code is in. Lambdas and local functions belong to their member.</param>
	/// <returns>The declaration, or <see langword="null"/> when none governs the code.</returns>
	public static EffectDeclaration? Find(ISymbol member)
	{
		for (ISymbol? symbol = member; symbol is not null and not INamespaceSymbol; symbol = Enclosing(symbol))
		{
			if (symbol is IMethodSymbol { MethodKind: MethodKind.LocalFunction or MethodKind.AnonymousFunction })
			{
				continue;
			}

			foreach (AttributeData attribute in symbol.GetAttributes())
			{
				if (TypeNames.Is(attribute.AttributeClass, NAMESPACE, ATTRIBUTE)
					&& attribute.ConstructorArguments.Length == 1
					&& attribute.ConstructorArguments[0].Value is int effects)
				{
					return new EffectDeclaration((DeclaredEffects)effects, symbol, attribute);
				}
			}
		}

		return null;
	}

	private static ISymbol? Enclosing(ISymbol symbol)
		=> symbol is IMethodSymbol { AssociatedSymbol: { } associated } ? associated : symbol.ContainingSymbol;
}

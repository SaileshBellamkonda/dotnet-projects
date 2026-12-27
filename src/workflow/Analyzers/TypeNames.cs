// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Analyzers;

/// <summary>
/// Matches types by namespace and name, so a rule works on any target framework of the analyzed project.
/// </summary>
internal static class TypeNames
{
	/// <summary>
	/// Says whether a type is the named one.
	/// </summary>
	/// <param name="type">The type.</param>
	/// <param name="namespaceName">The namespace of the named type.</param>
	/// <param name="typeName">The name of the named type, without type parameters.</param>
	/// <returns><see langword="true"/> when the type is the named one.</returns>
	public static bool Is(ITypeSymbol? type, string namespaceName, string typeName)
		=> type is not null && type.Name == typeName && type.ContainingNamespace?.ToDisplayString() == namespaceName;

	/// <summary>
	/// Says whether a type is the named one or derives from it.
	/// </summary>
	/// <param name="type">The type.</param>
	/// <param name="namespaceName">The namespace of the named type.</param>
	/// <param name="typeName">The name of the named type, without type parameters.</param>
	/// <returns><see langword="true"/> when the type is the named one or derives from it.</returns>
	public static bool DerivesFrom(ITypeSymbol? type, string namespaceName, string typeName)
	{
		for (ITypeSymbol? current = type; current is not null; current = current.BaseType)
		{
			if (Is(current, namespaceName, typeName))
			{
				return true;
			}
		}

		return false;
	}
}

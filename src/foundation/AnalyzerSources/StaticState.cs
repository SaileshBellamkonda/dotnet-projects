// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AnalyzerSources;

/// <summary>
/// The uses of static state: writing it, and reading it when it can change. Constants and read-only members of a type
/// that cannot change are not state.
/// <para>
/// A type of a referenced assembly is judged by what its assembly shows: an editor also has the source of a referenced
/// project, a command line build does not, and both have to report the same.
/// </para>
/// </summary>
internal static class StaticState
{
	/// <summary>
	/// How many types of the compilation one question looks into. A generic type that holds a larger construction of itself
	/// has no last type.
	/// </summary>
	private const int MAXIMUM_TYPES = 64;

	/// <summary>
	/// Finds the static state an operation touches in a way that counts.
	/// </summary>
	/// <param name="operation">The operation.</param>
	/// <param name="containingSymbol">The member the operation is declared in.</param>
	/// <param name="compilation">The compilation being analyzed.</param>
	/// <returns>The name of the state for the message, or <see langword="null"/> when the operation touches no state that counts.</returns>
	public static string? Find(IOperation operation, ISymbol containingSymbol, Compilation compilation)
	{
		ISymbol? member = operation switch
		{
			IFieldReferenceOperation { Field: { IsStatic: true, IsConst: false } field } => field,
			IPropertyReferenceOperation { Property.IsStatic: true } reference => reference.Property,
			IEventReferenceOperation { Event.IsStatic: true, Parent: IEventAssignmentOperation } reference => reference.Event,
			_ => null,
		};

		if (member is null)
		{
			return null;
		}

		bool reported = member is IEventSymbol
			|| (IsWritten(operation) ? !IsInitialization(containingSymbol) : CanChange(member, compilation));

		return reported ? member.ContainingType.Name + "." + member.Name : null;
	}

	private static bool IsInitialization(ISymbol containingSymbol)
		=> containingSymbol is IMethodSymbol { MethodKind: MethodKind.StaticConstructor } or IFieldSymbol { IsStatic: true } or IPropertySymbol { IsStatic: true };

	private static bool IsWritten(IOperation reference)
	{
		IOperation target = reference;

		// A deconstruction assigns the elements of a tuple.
		while (target.Parent is ITupleOperation tuple)
		{
			target = tuple;
		}

		return target.Parent switch
		{
			IAssignmentOperation assignment => assignment.Target == target,
			IIncrementOrDecrementOperation => true,
			IArgumentOperation { Parameter.RefKind: RefKind.Ref or RefKind.Out } => true,
			_ => false,
		};
	}

	private static bool CanChange(ISymbol member, Compilation compilation) => member switch
	{
		IFieldSymbol field => !field.IsReadOnly || IsMutable(field.Type, compilation, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default)),
		IPropertySymbol property => CanBeSet(property, compilation)
			|| (IsStored(property, compilation) && IsMutable(property.Type, compilation, new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default))),
		_ => false,
	};

	private static bool IsDeclaredHere(ISymbol symbol, Compilation compilation)
		=> SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, compilation.Assembly);

	// A setter of another assembly counts only when this one can call it, which is what every build sees.
	private static bool CanBeSet(IPropertySymbol property, Compilation compilation)
		=> property.SetMethod is { } setter && (IsDeclaredHere(property, compilation) || compilation.IsSymbolAccessibleWithin(setter, compilation.Assembly));

	// A get-only auto property holds a value; a computed one is a method. Only source tells them apart.
	private static bool IsStored(IPropertySymbol property, Compilation compilation)
		=> IsDeclaredHere(property, compilation)
		&& property.ContainingType.GetMembers().OfType<IFieldSymbol>().Any(field => SymbolEqualityComparer.Default.Equals(field.AssociatedSymbol, property));

	// Arrays and collections can change. A type declared here can when one of its fields can; a type from a reference is
	// taken as immutable unless it is a collection or one of the named types.
	private static bool IsMutable(ITypeSymbol type, Compilation compilation, HashSet<ITypeSymbol> visited)
	{
		if (type is IArrayTypeSymbol)
		{
			return true;
		}

		if (type.SpecialType != SpecialType.None || type.TypeKind is TypeKind.Enum or TypeKind.Delegate)
		{
			return false;
		}

		string namespaceName = type.ContainingNamespace?.ToDisplayString() ?? string.Empty;

		if (namespaceName is "System.Collections.Immutable" or "System.Collections.Frozen" || type.Name.StartsWith("ReadOnly", StringComparison.Ordinal))
		{
			return false;
		}

		if (namespaceName == "System.Collections.Concurrent" || IsCollection(type))
		{
			return true;
		}

		if (TypeNames.Is(type, "System.Text", "StringBuilder") || TypeNames.DerivesFrom(type, "System", "Random"))
		{
			return true;
		}

		// A serializer context fills its type information on first use, which no caller can observe.
		if (!IsDeclaredHere(type, compilation) || TypeNames.DerivesFrom(type, "System.Text.Json.Serialization", "JsonSerializerContext"))
		{
			return false;
		}

		if (visited.Count >= MAXIMUM_TYPES || !visited.Add(type))
		{
			return false;
		}

		for (ITypeSymbol? current = type; current is not null; current = current.BaseType)
		{
			bool here = IsDeclaredHere(current, compilation);

			if (current.GetMembers().OfType<IFieldSymbol>().Any(field => !field.IsStatic && !field.IsConst
				&& (here || field.DeclaredAccessibility == Accessibility.Public)
				&& (!field.IsReadOnly || IsMutable(field.Type, compilation, visited))))
			{
				return true;
			}
		}

		return false;
	}

	private static bool IsCollection(ITypeSymbol type)
		=> IsCollectionInterface(type) || type.AllInterfaces.Any(IsCollectionInterface);

	private static bool IsCollectionInterface(ITypeSymbol type)
		=> type.TypeKind == TypeKind.Interface
		&& (TypeNames.Is(type, "System.Collections.Generic", "ICollection") || TypeNames.Is(type, "System.Collections", "ICollection"));
}

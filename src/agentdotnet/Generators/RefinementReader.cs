// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Generators;

/// <summary>
/// Reads a marked type into a <see cref="RefinementResult"/>.
/// </summary>
internal static class RefinementReader
{
	private static readonly SymbolDisplayFormat _valueFormat = SymbolDisplayFormat.FullyQualifiedFormat
		.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

	/// <summary>
	/// Reads the marked type.
	/// </summary>
	/// <param name="type">The type that carries the attribute.</param>
	/// <param name="attribute">The attribute.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while reading.</param>
	/// <returns>The model, or the reason why nothing can be generated.</returns>
	public static RefinementResult Read(INamedTypeSymbol type, AttributeData attribute, CancellationToken cancellationToken)
	{
		string? predicate = attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as string : null;
		List<IMethodSymbol> methods = predicate is null
			? []
			: [.. type.GetMembers(predicate).OfType<IMethodSymbol>().Where(IsPredicate)];

		string? problem = ShapeProblem(type, cancellationToken)
			?? (methods.Count == 1
				? null
				: $"it needs exactly one static method '{predicate}' that takes the value and returns bool");
		problem ??= MemberProblem(type, methods[0].Parameters[0].Type);

		if (problem is not null)
		{
			Location location = type.Locations[0];
			Position position = new(location.SourceTree?.FilePath ?? string.Empty, location.SourceSpan, location.GetLineSpan().Span);

			return new RefinementResult(null, type.Name, problem, position);
		}

		ITypeSymbol value = methods[0].Parameters[0].Type;
		List<string> containers = [];
		string hintName = type.MetadataName;

		for (INamedTypeSymbol? container = type.ContainingType; container is not null; container = container.ContainingType)
		{
			containers.Insert(0, Declare(container));
			hintName = container.MetadataName + "." + hintName;
		}

		string space = type.ContainingNamespace.IsGlobalNamespace
			? string.Empty
			: type.ContainingNamespace.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat).Substring("global::".Length);

		if (space.Length > 0)
		{
			hintName = space + "." + hintName;
		}

		RefinementModel model = new(
			hintName.Replace('`', '_').Replace("@", string.Empty) + ".Refinement.g.cs",
			space,
			string.Join("\n", containers),
			Declare(type),
			Escape(type.Name),
			Escape(type.Name) + TypeParameters(type),
			value.ToDisplayString(_valueFormat),
			Escape(methods[0].Name),
			ValueGenerator(type, value));

		return new RefinementResult(model, type.Name, null, null);
	}

	private static bool IsPredicate(IMethodSymbol method) =>
		method is { IsStatic: true, IsGenericMethod: false, ReturnType.SpecialType: SpecialType.System_Boolean, Parameters.Length: 1 }
		&& method.Parameters[0].RefKind == RefKind.None;

	private static string? ShapeProblem(INamedTypeSymbol type, CancellationToken cancellationToken)
	{
		if (type.IsStatic || type.IsAbstract || type.IsRefLikeType)
		{
			return "a static, abstract or ref struct type cannot be a refinement";
		}

		for (INamedTypeSymbol? current = type; current is not null; current = current.ContainingType)
		{
			foreach (SyntaxReference reference in current.DeclaringSyntaxReferences)
			{
				if (reference.GetSyntax(cancellationToken) is not TypeDeclarationSyntax declaration)
				{
					continue;
				}

				if (!declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
				{
					return "the type and the types that contain it must be partial";
				}

				if (declaration.Modifiers.Any(SyntaxKind.FileKeyword))
				{
					return "a file-local type cannot be completed from a generated file";
				}
			}
		}

		return null;
	}

	private static string? MemberProblem(INamedTypeSymbol type, ITypeSymbol value)
	{
		if (value.IsRefLikeType || value.TypeKind is TypeKind.Pointer or TypeKind.FunctionPointer)
		{
			return "a ref struct or pointer value cannot be stored";
		}

		if (type.Name == "Value" || type.GetMembers("Value").Length > 0)
		{
			return "the name 'Value' is taken, and the generated property needs it";
		}

		foreach (IMethodSymbol constructor in type.InstanceConstructors)
		{
			if (constructor.IsImplicitlyDeclared)
			{
				continue;
			}

			if (constructor.DeclaringSyntaxReferences.Any(static reference => reference.GetSyntax() is TypeDeclarationSyntax))
			{
				return "a primary constructor would not validate the value";
			}

			if (constructor.Parameters.Length == 1 && SymbolEqualityComparer.Default.Equals(constructor.Parameters[0].Type, value))
			{
				return "it already declares the constructor that the generator writes";
			}
		}

		return null;
	}

	private static string Declare(INamedTypeSymbol type)
	{
		string keyword = type.TypeKind switch
		{
			TypeKind.Interface => "interface",
			TypeKind.Struct => type.IsRecord ? "record struct" : "struct",
			_ => type.IsRecord ? "record" : "class",
		};

		return $"partial {keyword} {Escape(type.Name)}{TypeParameters(type)}";
	}

	private static string TypeParameters(INamedTypeSymbol type) =>
		type.TypeParameters.Length == 0
			? string.Empty
			: "<" + string.Join(", ", type.TypeParameters.Select(static parameter => Escape(parameter.Name))) + ">";

	private static string Escape(string name) =>
		SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : "@" + name;

	private static string? ValueGenerator(INamedTypeSymbol type, ITypeSymbol value)
	{
		if (type.GetMembers("Generator").Length > 0 || type.Name == "Generator")
		{
			return null;
		}

		string? member = value.SpecialType switch
		{
			SpecialType.System_Boolean => "Bool",
			SpecialType.System_SByte => "SByte",
			SpecialType.System_Byte => "Byte",
			SpecialType.System_Int16 => "Short",
			SpecialType.System_UInt16 => "UShort",
			SpecialType.System_Int32 => "Int",
			SpecialType.System_UInt32 => "UInt",
			SpecialType.System_Int64 => "Long",
			SpecialType.System_UInt64 => "ULong",
			SpecialType.System_Single => "Float",
			SpecialType.System_Double => "Double",
			SpecialType.System_Decimal => "Decimal",
			SpecialType.System_Char => "Char",
			SpecialType.System_String => "String",
			SpecialType.System_DateTime => "DateTime",
			_ => value.ToDisplayString() switch
			{
				"System.Int128" => "Int128",
				"System.UInt128" => "UInt128",
				"System.DateOnly" => "DateOnly",
				"System.TimeOnly" => "TimeOnly",
				"System.TimeSpan" => "TimeSpan",
				"System.DateTimeOffset" => "DateTimeOffset",
				"System.Guid" => "Guid",
				_ => null,
			},
		};

		return member is null ? null : "global::CsCheck.Gen." + member;
	}
}

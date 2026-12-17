// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.CodeTools.Logging;

internal sealed partial class LogMethodParser
{
	private string? ResolveLogger(IMethodSymbol method, ContainerSpec container, List<LogParameterSpec> parameters, Location location, out bool isParameter)
	{
		LogParameterSpec? parameter = parameters.FirstOrDefault(candidate => candidate.Kind == ParameterKind.Logger);

		if (parameter is not null)
		{
			isParameter = true;
			return parameter.CodeName;
		}

		isParameter = false;

		if (method.IsStatic)
		{
			Report(DiagnosticDescriptors.MissingLogger, location, method.Name);
			return null;
		}

		List<string> members = FindMembers(method, location, _symbols.IsLogger);

		if (members.Count == 0)
		{
			Report(DiagnosticDescriptors.MissingLogger, location, method.Name);
			return null;
		}

		if (members.Count > 1)
		{
			Report(DiagnosticDescriptors.MultipleLoggers, location, method.Name, container.DisplayName);
			return null;
		}

		return members[0];
	}

	/// <summary>
	/// Finds the redactor provider the classified parameters are redacted with. A provider that is needed and cannot be chosen
	/// is reported, and <paramref name="failed"/> is set, because the method cannot be written without one.
	/// </summary>
	/// <param name="method">The logging method.</param>
	/// <param name="container">The declaring type, for messages.</param>
	/// <param name="parameters">The parameters of the method.</param>
	/// <param name="location">Where to report.</param>
	/// <param name="failed"><see langword="true"/> when a provider is needed and none could be chosen.</param>
	/// <returns>The expression that reads the provider, or <see langword="null"/> when none is needed or none could be chosen.</returns>
	private string? ResolveProvider(IMethodSymbol method, ContainerSpec container, List<LogParameterSpec> parameters, Location location, out bool failed)
	{
		failed = false;

		if (!parameters.Any(parameter => parameter.Classification is not null))
		{
			return null;
		}

		LogParameterSpec? parameter = parameters.FirstOrDefault(candidate => candidate.Kind == ParameterKind.RedactorProvider);

		if (parameter is not null)
		{
			return parameter.CodeName;
		}

		string firstClassified = parameters.First(candidate => candidate.Classification is not null).Name;

		failed = true;

		if (method.IsStatic)
		{
			Report(DiagnosticDescriptors.MissingRedactorProvider, location, method.Name, firstClassified);
			return null;
		}

		List<string> members = FindMembers(method, location, _symbols.IsRedactorProvider);

		if (members.Count == 0)
		{
			Report(DiagnosticDescriptors.MissingRedactorProvider, location, method.Name, firstClassified);
			return null;
		}

		if (members.Count > 1)
		{
			Report(DiagnosticDescriptors.MultipleRedactorProviders, location, method.Name, container.DisplayName);
			return null;
		}

		failed = false;

		return members[0];
	}

	/// <summary>
	/// Finds the instance fields, and the parameters of the primary constructor, whose type matches. Fields win over
	/// primary-constructor parameters; base classes contribute only fields that are not private. A primary constructor parameter
	/// that a member of another type, or a parameter of the logging method, hides is left out and reported, because the name would
	/// bind to the hiding one in the generated method.
	/// </summary>
	private List<string> FindMembers(IMethodSymbol method, Location location, Func<ITypeSymbol, bool> matches)
	{
		INamedTypeSymbol type = method.ContainingType;
		List<string> fields = [];

		for (INamedTypeSymbol? current = type; current is not null && current.SpecialType != SpecialType.System_Object; current = current.BaseType)
		{
			foreach (IFieldSymbol field in current.GetMembers().OfType<IFieldSymbol>())
			{
				if (field.IsStatic || field.IsImplicitlyDeclared || !matches(field.Type))
				{
					continue;
				}

				if (SymbolEqualityComparer.Default.Equals(current, type) || field.DeclaredAccessibility != Accessibility.Private)
				{
					fields.Add("this." + field.Name);
				}
			}
		}

		if (fields.Count > 0)
		{
			return fields;
		}

		// A primary constructor has no ConstructorDeclarationSyntax: its declaring syntax is the type declaration itself.
		IMethodSymbol? primary = type.InstanceConstructors.FirstOrDefault(constructor => constructor.DeclaringSyntaxReferences.Any(reference => reference.GetSyntax() is TypeDeclarationSyntax));

		List<string> usable = [];

		foreach (IParameterSymbol parameter in primary?.Parameters.Where(candidate => matches(candidate.Type)) ?? [])
		{
			if (IsHidden(method, parameter.Name, matches))
			{
				Report(DiagnosticDescriptors.PrimaryConstructorParameterHidden, location, method.Name, parameter.Name);
			}
			else
			{
				usable.Add(parameter.Name);
			}
		}

		return usable;
	}

	/// <summary>
	/// Reports whether a name that reads a primary constructor parameter would bind to something else inside the logging method: a
	/// parameter of the method, or a member of the type (or a non-private member of a base type) whose type does not match. A
	/// member of a matching type is no obstacle: it is what a record's positional parameter turns into, and it reads the same logger.
	/// </summary>
	private static bool IsHidden(IMethodSymbol method, string name, Func<ITypeSymbol, bool> matches)
	{
		if (method.Parameters.Any(parameter => string.Equals(parameter.Name, name, StringComparison.Ordinal)))
		{
			return true;
		}

		for (INamedTypeSymbol? current = method.ContainingType; current is not null && current.SpecialType != SpecialType.System_Object; current = current.BaseType)
		{
			foreach (ISymbol member in current.GetMembers(name))
			{
				if (member.IsImplicitlyDeclared
					|| (!SymbolEqualityComparer.Default.Equals(current, method.ContainingType) && member.DeclaredAccessibility == Accessibility.Private))
				{
					continue;
				}

				ITypeSymbol? memberType = member switch
				{
					IFieldSymbol field => field.Type,
					IPropertySymbol property => property.Type,
					_ => null,
				};

				if (memberType is null || !matches(memberType))
				{
					return true;
				}
			}
		}

		return false;
	}
}

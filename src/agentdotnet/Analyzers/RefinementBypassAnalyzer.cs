// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;

using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Reports ways to obtain a value of a refinement type that its predicate never checked.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class RefinementBypassAnalyzer : DiagnosticAnalyzer
{
	/// <summary>
	/// Gets the diagnostics this analyzer can report.
	/// </summary>
	/// <value>The descriptors of <c>GBAG202</c> to <c>GBAG205</c>.</value>
	public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
		DiagnosticDescriptors.UnvalidatedDefault,
		DiagnosticDescriptors.UnvalidatedArray,
		DiagnosticDescriptors.SkippedConstructor,
		DiagnosticDescriptors.UnvalidatingConstructor);

	/// <summary>
	/// Registers the actions of the analyzer.
	/// </summary>
	/// <param name="context">The registration context.</param>
	public override void Initialize(AnalysisContext context)
	{
		if (context is null)
		{
			throw new ArgumentNullException(nameof(context));
		}

		context.EnableConcurrentExecution();
		context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
		context.RegisterOperationAction(AnalyzeDefault, OperationKind.DefaultValue);
		context.RegisterOperationAction(AnalyzeCreation, OperationKind.ObjectCreation);
		context.RegisterOperationAction(AnalyzeArray, OperationKind.ArrayCreation);
		context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
		context.RegisterOperationAction(AnalyzeAssignment, OperationKind.SimpleAssignment);
		context.RegisterSymbolAction(AnalyzeConstructor, SymbolKind.Method);
	}

	private static bool IsRefinement(ITypeSymbol? type) =>
		type is INamedTypeSymbol named
		&& named.OriginalDefinition.GetAttributes().Any(static attribute =>
			attribute.AttributeClass is { Name: "RefinementAttribute" } marker
			&& marker.ContainingNamespace.ToDisplayString() == "GoldBull.AgentDotNet.Annotations");

	private static bool IsRefinementStruct(ITypeSymbol? type) => type is { IsValueType: true } && IsRefinement(type);

	private static void Report(OperationAnalysisContext context, DiagnosticDescriptor rule, ITypeSymbol type) =>
		context.ReportDiagnostic(Diagnostic.Create(rule, context.Operation.Syntax.GetLocation(), type.Name));

	private static void AnalyzeDefault(OperationAnalysisContext context)
	{
		// An omitted optional argument is reported where the parameter declares its default, not at each call.
		if (!context.Operation.IsImplicit && IsRefinementStruct(context.Operation.Type))
		{
			Report(context, DiagnosticDescriptors.UnvalidatedDefault, context.Operation.Type!);
		}
	}

	private static void AnalyzeCreation(OperationAnalysisContext context)
	{
		IObjectCreationOperation creation = (IObjectCreationOperation)context.Operation;

		if (creation.Arguments.Length == 0 && creation.Constructor is null or { IsImplicitlyDeclared: true } && IsRefinementStruct(creation.Type))
		{
			Report(context, DiagnosticDescriptors.UnvalidatedDefault, creation.Type!);
		}
	}

	private static void AnalyzeArray(OperationAnalysisContext context)
	{
		IArrayCreationOperation creation = (IArrayCreationOperation)context.Operation;

		if (creation.Initializer is null
			&& creation.Type is IArrayTypeSymbol array
			&& IsRefinementStruct(array.ElementType)
			&& !creation.DimensionSizes.Any(static size => size.ConstantValue is { HasValue: true, Value: 0 }))
		{
			Report(context, DiagnosticDescriptors.UnvalidatedArray, array.ElementType);
		}
	}

	private static void AnalyzeInvocation(OperationAnalysisContext context)
	{
		IInvocationOperation invocation = (IInvocationOperation)context.Operation;
		IMethodSymbol method = invocation.TargetMethod;
		string owner = method.ContainingType?.ToDisplayString() ?? string.Empty;
		ITypeSymbol? generic = method.TypeArguments.Length > 0 ? method.TypeArguments[method.TypeArguments.Length - 1] : null;
		ITypeSymbol? named = invocation.Arguments.Length > 0 && invocation.Arguments[0].Value is ITypeOfOperation typeOf
			? typeOf.TypeOperand
			: null;

		switch (owner, method.Name)
		{
			case ("System.Runtime.CompilerServices.RuntimeHelpers", "GetUninitializedObject"):
			case ("System.Runtime.Serialization.FormatterServices", "GetUninitializedObject" or "GetSafeUninitializedObject"):
				if (IsRefinement(named))
				{
					Report(context, DiagnosticDescriptors.SkippedConstructor, named!);
				}

				break;
			case ("System.Runtime.CompilerServices.Unsafe", "SkipInit" or "As"):
				if (IsRefinement(generic))
				{
					Report(context, DiagnosticDescriptors.SkippedConstructor, generic!);
				}

				break;
			case ("System.Activator", "CreateInstance"):
				// Only a struct has a constructor to fall back on; for a class the call throws.
				ITypeSymbol? created = generic ?? named;

				if (invocation.Arguments.Length == (generic is null ? 1 : 0) && IsRefinementStruct(created))
				{
					Report(context, DiagnosticDescriptors.UnvalidatedDefault, created!);
				}

				break;
			case ("System.GC", "AllocateArray" or "AllocateUninitializedArray"):
			case ("System.Array", "Resize"):
				if (IsRefinementStruct(generic))
				{
					Report(context, DiagnosticDescriptors.UnvalidatedArray, generic!);
				}

				break;
			case ("System.Array", "CreateInstance"):
				if (IsRefinementStruct(named))
				{
					Report(context, DiagnosticDescriptors.UnvalidatedArray, named!);
				}

				break;
		}
	}

	private static void AnalyzeAssignment(OperationAnalysisContext context)
	{
		// The value property has no setter, so only a constructor of the type can assign it.
		if (((ISimpleAssignmentOperation)context.Operation).Target is IPropertyReferenceOperation { Property: { Name: "Value", SetMethod: null } property }
			&& context.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor
			&& IsRefinement(property.ContainingType)
			&& !IsGenerated(constructor))
		{
			Report(context, DiagnosticDescriptors.UnvalidatingConstructor, property.ContainingType);
		}
	}

	private static void AnalyzeConstructor(SymbolAnalysisContext context)
	{
		if (context.Symbol is not IMethodSymbol { MethodKind: MethodKind.Constructor, IsImplicitlyDeclared: false } constructor
			|| !IsRefinement(constructor.ContainingType)
			|| IsGenerated(constructor))
		{
			return;
		}

		foreach (SyntaxReference reference in constructor.DeclaringSyntaxReferences)
		{
			// A primary constructor has no such syntax; the generator reports it.
			if (reference.GetSyntax(context.CancellationToken) is ConstructorDeclarationSyntax declaration
				&& declaration.Initializer is not { ThisOrBaseKeyword.ValueText: "this", ArgumentList.Arguments.Count: > 0 })
			{
				context.ReportDiagnostic(Diagnostic.Create(
					DiagnosticDescriptors.UnvalidatingConstructor,
					declaration.Identifier.GetLocation(),
					constructor.ContainingType.Name));
			}
		}
	}

	private static bool IsGenerated(IMethodSymbol constructor) =>
		constructor.GetAttributes().Any(static attribute => attribute.AttributeClass?.Name == "GeneratedCodeAttribute");
}

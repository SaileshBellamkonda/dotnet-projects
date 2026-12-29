// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Analyzers;

/// <summary>
/// Says whether an operation is part of a workflow, the code that has to do the same on every replay.
/// </summary>
internal sealed class WorkflowScope
{
	private readonly INamedTypeSymbol _definition;
	private readonly INamedTypeSymbol _context;
	private readonly INamedTypeSymbol? _stepAttribute;

	private WorkflowScope(INamedTypeSymbol definition, INamedTypeSymbol context, INamedTypeSymbol? stepAttribute)
	{
		_definition = definition;
		_context = context;
		_stepAttribute = stepAttribute;
	}

	/// <summary>
	/// Creates the scope of a compilation.
	/// </summary>
	/// <param name="compilation">The compilation.</param>
	/// <returns>The scope, or <see langword="null"/> when the compilation does not reference GoldBull.Workflow.</returns>
	public static WorkflowScope? TryCreate(Compilation compilation)
	{
		INamedTypeSymbol? definition = compilation.GetTypeByMetadataName("GoldBull.Workflow.Engine.WorkflowDefinition");
		INamedTypeSymbol? context = compilation.GetTypeByMetadataName("GoldBull.Workflow.Engine.WorkflowRunContext");

		return definition is null || context is null
			? null
			: new WorkflowScope(definition, context, compilation.GetTypeByMetadataName("GoldBull.Workflow.Attributes.StepAttribute"));
	}

	/// <summary>
	/// Says whether an operation is workflow code.
	/// </summary>
	/// <param name="operation">The operation.</param>
	/// <param name="containingSymbol">The member the operation is declared in.</param>
	/// <returns><see langword="true"/> when the operation is workflow code.</returns>
	public bool Contains(IOperation operation, ISymbol containingSymbol)
	{
		// A method marked as a step stays one, also inside a workflow class.
		if (IsStep(containingSymbol))
		{
			return false;
		}

		for (IOperation? current = operation; current is not null; current = current.Parent)
		{
			IMethodSymbol? function = current switch
			{
				ILocalFunctionOperation local => local.Symbol,
				IAnonymousFunctionOperation lambda => lambda.Symbol,
				_ => null,
			};

			if (function is not null && TakesContext(function))
			{
				return true;
			}
		}

		return (containingSymbol is IMethodSymbol method && TakesContext(method))
			|| DerivesFrom(containingSymbol.ContainingType?.BaseType, _definition)
			|| IsHelperOfAWorkflow(containingSymbol.ContainingType);
	}

	private static bool DerivesFrom(ITypeSymbol? type, INamedTypeSymbol baseType)
	{
		for (ITypeSymbol? current = type; current is not null; current = current.BaseType)
		{
			if (SymbolEqualityComparer.Default.Equals(current, baseType))
			{
				return true;
			}
		}

		return false;
	}

	// A type nested in a workflow that keeps the context, and the types nested in it, do the work of the workflow.
	private bool IsHelperOfAWorkflow(INamedTypeSymbol? type)
	{
		bool keepsTheContext = false;

		for (INamedTypeSymbol? current = type; current is not null; current = current.ContainingType)
		{
			if (DerivesFrom(current.BaseType, _definition))
			{
				return keepsTheContext;
			}

			if (IsStep(current))
			{
				return false;
			}

			keepsTheContext |= KeepsContext(current);
		}

		return false;
	}

	// A field or property of its own or of a base type, or a constructor that takes the context.
	private bool KeepsContext(INamedTypeSymbol type)
	{
		if (type.InstanceConstructors.Any(TakesContext))
		{
			return true;
		}

		for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
		{
			if (current.GetMembers().Any(member => member switch
			{
				IFieldSymbol field => DerivesFrom(field.Type, _context),
				IPropertySymbol property => DerivesFrom(property.Type, _context),
				_ => false,
			}))
			{
				return true;
			}
		}

		return false;
	}

	private bool IsStep(ISymbol symbol)
		=> symbol.GetAttributes().Any(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, _stepAttribute));

	private bool TakesContext(IMethodSymbol method) => method.Parameters.Any(parameter => DerivesFrom(parameter.Type, _context));
}

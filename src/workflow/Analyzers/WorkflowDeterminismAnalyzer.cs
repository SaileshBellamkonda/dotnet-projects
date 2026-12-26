// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;

namespace GoldBull.Workflow.Analyzers;

/// <summary>
/// Reports code in a workflow that gives a different result when the workflow is replayed. Workflow code is every method
/// of a type that derives from <c>WorkflowDefinition</c>, every method with a <c>WorkflowRunContext</c> parameter, and the
/// lambdas and local functions inside them.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class WorkflowDeterminismAnalyzer : DiagnosticAnalyzer
{
	/// <summary>
	/// Gets the diagnostics this analyzer can report.
	/// </summary>
	/// <value>The descriptors of the <c>GBWF</c> rules.</value>
	public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
		DiagnosticDescriptors.CurrentTime,
		DiagnosticDescriptors.NewIdentifier,
		DiagnosticDescriptors.RandomValue,
		DiagnosticDescriptors.OtherScheduler,
		DiagnosticDescriptors.LeavesContext,
		DiagnosticDescriptors.BlockingWait,
		DiagnosticDescriptors.OutsideAccess,
		DiagnosticDescriptors.StaticState,
		DiagnosticDescriptors.ProcessValue);

	/// <summary>
	/// Registers the actions of the analyzer. A compilation that does not reference GoldBull.Workflow gets none.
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
		context.RegisterCompilationStartAction(static start =>
		{
			if (WorkflowScope.TryCreate(start.Compilation) is { } scope)
			{
				start.RegisterOperationAction(
					operation => Analyze(operation, scope),
					OperationKind.Invocation,
					OperationKind.MethodReference,
					OperationKind.PropertyReference,
					OperationKind.FieldReference,
					OperationKind.EventReference,
					OperationKind.ObjectCreation);
			}
		});
	}

	// A use is reported under one rule: what a member does wins over its being static state.
	private static void Analyze(OperationAnalysisContext context, WorkflowScope scope)
	{
		if (MemberUse.From(context.Operation) is { } use
			&& (ClockAndRandomRules.Match(use) ?? ConcurrencyRules.Match(use) ?? ProcessValueRules.Match(use) ?? OutsideAccessRules.Match(use)) is { } rule)
		{
			Report(context, scope, rule, use.Subject);
		}
		else if (StaticStateRules.Match(context.Operation, context.ContainingSymbol, context.Compilation) is { } state)
		{
			Report(context, scope, DiagnosticDescriptors.StaticState, state);
		}
	}

	private static void Report(OperationAnalysisContext context, WorkflowScope scope, DiagnosticDescriptor rule, string subject)
	{
		if (!IsOnlyNamed(context.Operation) && scope.Contains(context.Operation, context.ContainingSymbol))
		{
			context.ReportDiagnostic(Diagnostic.Create(rule, context.Operation.Syntax.GetLocation(), subject));
		}
	}

	// nameof mentions a member without using it.
	private static bool IsOnlyNamed(IOperation operation)
	{
		for (IOperation? current = operation.Parent; current is not null; current = current.Parent)
		{
			if (current.Kind == OperationKind.NameOf)
			{
				return true;
			}
		}

		return false;
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Reports a task scope that can be used after its block: one that is stored or returned, or captured by a delegate that
/// is.
/// </summary>
/// <remarks>
/// A scope passed to a method is not followed, and neither is a delegate kept in a local first. A delegate inside a task
/// of a scope may capture it: the scope awaits that task. So may a delegate of a <c>Task.Run</c> that is awaited where it
/// is called, unless the run hands out a scope, a delegate or an <see cref="object"/>.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class ScopeEscapeAnalyzer : DiagnosticAnalyzer
{
	/// <summary>
	/// Gets the diagnostics this analyzer can report.
	/// </summary>
	/// <value>The descriptor of <c>GBAG102</c>.</value>
	public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(DiagnosticDescriptors.ScopeEscape);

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
		context.RegisterOperationAction(AnalyzeReference, OperationKind.LocalReference, OperationKind.ParameterReference);
		context.RegisterOperationAction(AnalyzeDelegate, OperationKind.DelegateCreation);
	}

	private static void AnalyzeReference(OperationAnalysisContext context)
	{
		IOperation reference = context.Operation;

		if (!TaskScopes.IsScope(reference.Type) || FindUse(reference) is not { } use || !Escapes(use.Parent, use.Value))
		{
			return;
		}

		// A delegate that returns a captured scope is reported where the delegate itself escapes.
		if (use.Parent is IReturnOperation && IsCaptured(reference, FindFunction(reference)))
		{
			return;
		}

		Report(context, reference, reference);
	}

	private static void AnalyzeDelegate(OperationAnalysisContext context)
	{
		IDelegateCreationOperation creation = (IDelegateCreationOperation)context.Operation;

		if (FindUse(creation) is not { } use
			|| !Escapes(use.Parent, use.Value)
			|| FindCapturedScope(creation.Target) is not { } scope
			|| IsInTaskOfScope(creation))
		{
			return;
		}

		Report(context, creation, scope);
	}

	private static void Report(OperationAnalysisContext context, IOperation at, IOperation scope)
		=> context.ReportDiagnostic(Diagnostic.Create(DiagnosticDescriptors.ScopeEscape, at.Syntax.GetLocation(), FindSymbol(scope)!.Name));

	// Climbs from a value to the operation that receives it.
	private static (IOperation Parent, IOperation Value)? FindUse(IOperation value)
	{
		IOperation current = value;

		while (current.Parent is IConversionOperation or ICoalesceOperation
			|| (current.Parent is IConditionalOperation conditional && conditional.Condition != current))
		{
			current = current.Parent;
		}

		return current.Parent is { } parent ? (parent, current) : null;
	}

	private static bool Escapes(IOperation parent, IOperation value) => parent switch
	{
		ISimpleAssignmentOperation assignment => assignment.Value == value && IsStorage(assignment.Target),
		ICoalesceAssignmentOperation assignment => assignment.Value == value && IsStorage(assignment.Target),
		IEventAssignmentOperation assignment => assignment.HandlerValue == value && assignment.Adds,
		IFieldInitializerOperation or IPropertyInitializerOperation or IArrayInitializerOperation or IReturnOperation => true,
		IArgumentOperation { Parent: IInvocationOperation { TargetMethod: { Name: "Run", ContainingType: var type } } run }
			=> TypeNames.Is(type, "System.Threading.Tasks", "Task") && !EndsWhereItRuns(run),
		_ => false,
	};

	// An awaited run is over before the caller goes on, so only its result can take the scope further.
	private static bool EndsWhereItRuns(IInvocationOperation run)
	{
		IOperation current = run;

		if (current.Parent is IInvocationOperation { TargetMethod.Name: "ConfigureAwait" } configured && configured.Instance == current)
		{
			current = configured;
		}

		return current.Parent is IAwaitOperation
			&& !run.TargetMethod.TypeArguments.Any(static type =>
				TaskScopes.IsScope(type) || type.TypeKind == TypeKind.Delegate || type.SpecialType == SpecialType.System_Object);
	}

	private static bool IsStorage(IOperation target)
		=> target is IFieldReferenceOperation or IPropertyReferenceOperation or IArrayElementReferenceOperation;

	// The scope a delegate holds on to: its receiver, or a scope its body takes from outside.
	private static IOperation? FindCapturedScope(IOperation target)
	{
		if (target is IMethodReferenceOperation method)
		{
			if (method.Instance is { } instance && TaskScopes.IsScope(instance.Type))
			{
				return FindSymbol(instance) is null ? null : instance;
			}

			if (method.Method.MethodKind != MethodKind.LocalFunction)
			{
				return null;
			}

			IOperation root = method;

			while (root.Parent is { } parent)
			{
				root = parent;
			}

			target = root.Descendants()
				.OfType<ILocalFunctionOperation>()
				.FirstOrDefault(function => SymbolEqualityComparer.Default.Equals(function.Symbol, method.Method.OriginalDefinition)) ?? target;
		}

		return target.Descendants().FirstOrDefault(operation => TaskScopes.IsScope(operation.Type) && IsCaptured(operation, target));
	}

	private static ISymbol? FindSymbol(IOperation operation) => operation switch
	{
		ILocalReferenceOperation local => local.Local,
		IParameterReferenceOperation parameter => parameter.Parameter,
		_ => null,
	};

	// Says whether a reference in a function is to a local or parameter declared outside it.
	private static bool IsCaptured(IOperation reference, IOperation? function)
		=> function is not null
			&& FindSymbol(reference)?.DeclaringSyntaxReferences.FirstOrDefault() is { } declaration
			&& !function.Syntax.Span.Contains(declaration.Span);

	private static IOperation? FindFunction(IOperation operation)
	{
		IOperation? current = operation.Parent;

		while (current is not null and not IAnonymousFunctionOperation and not ILocalFunctionOperation)
		{
			current = current.Parent;
		}

		return current;
	}

	private static bool IsInTaskOfScope(IOperation operation)
	{
		for (IOperation? current = operation.Parent; current is not null; current = current.Parent)
		{
			if (current is IDelegateCreationOperation { Parent: IArgumentOperation argument } && TaskScopes.IsStart(argument.Parent))
			{
				return true;
			}
		}

		return false;
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Collections.Immutable;

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Reports a <c>Task</c> or <c>ValueTask</c> that is dropped: discarded, left as a statement, or kept in a local that is
/// never read.
/// </summary>
/// <remarks>
/// A statement the compiler already reports with CS4014 is left to the compiler, and a task of <c>TaskScope.Start</c> to
/// its scope. A local that is read anywhere counts as handed on; the order of reads and writes is not followed.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class FireAndForgetAnalyzer : DiagnosticAnalyzer
{
	private const string TASKS = "System.Threading.Tasks";

	/// <summary>
	/// Gets the diagnostics this analyzer can report.
	/// </summary>
	/// <value>The descriptor of <c>GBAG101</c>.</value>
	public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(DiagnosticDescriptors.FireAndForget);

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
		context.RegisterOperationAction(AnalyzeDiscard, OperationKind.SimpleAssignment);
		context.RegisterOperationAction(AnalyzeStatement, OperationKind.ExpressionStatement);
		context.RegisterOperationBlockStartAction(AnalyzeLocals);
	}

	private static void AnalyzeDiscard(OperationAnalysisContext context)
	{
		ISimpleAssignmentOperation assignment = (ISimpleAssignmentOperation)context.Operation;

		// A discard that is itself used, as the body of a lambda that returns it, hands the task on.
		if (assignment.Target is not IDiscardOperation || assignment.Parent is not IExpressionStatementOperation)
		{
			return;
		}

		IOperation value = Unwrap(assignment.Value);

		if (value is not IAwaitOperation && IsTask(value.Type) && !IsOfScope(value))
		{
			Report(context.ReportDiagnostic, assignment.Value);
		}
	}

	private static void AnalyzeStatement(OperationAnalysisContext context)
	{
		IOperation statement = ((IExpressionStatementOperation)context.Operation).Operation;

		if (IsNewTask(statement) && !IsReportedByTheCompiler(context.Operation, statement, context.ContainingSymbol))
		{
			Report(context.ReportDiagnostic, statement);
		}
	}

	private static void AnalyzeLocals(OperationBlockStartAnalysisContext context)
	{
		ConcurrentDictionary<ILocalSymbol, bool> read = new(SymbolEqualityComparer.Default);
		ConcurrentQueue<(ILocalSymbol Local, IOperation Value)> written = new();

		context.RegisterOperationAction(
			operation =>
			{
				ILocalReferenceOperation reference = (ILocalReferenceOperation)operation.Operation;

				if (!IsWriteOnly(reference))
				{
					read[reference.Local] = true;
				}
			},
			OperationKind.LocalReference);

		context.RegisterOperationAction(
			operation =>
			{
				IVariableDeclaratorOperation declarator = (IVariableDeclaratorOperation)operation.Operation;

				if (declarator.GetVariableInitializer() is { Value: var value } && !declarator.Symbol.IsRef && IsNewTask(value))
				{
					written.Enqueue((declarator.Symbol, value));
				}
			},
			OperationKind.VariableDeclarator);

		context.RegisterOperationAction(
			operation =>
			{
				ISimpleAssignmentOperation assignment = (ISimpleAssignmentOperation)operation.Operation;

				if (assignment is { Target: ILocalReferenceOperation { Local.IsRef: false } target, Parent: IExpressionStatementOperation }
					&& IsNewTask(assignment.Value))
				{
					written.Enqueue((target.Local, assignment.Value));
				}
			},
			OperationKind.SimpleAssignment);

		context.RegisterOperationBlockEndAction(end =>
		{
			foreach ((ILocalSymbol local, IOperation value) in written)
			{
				if (!read.ContainsKey(local))
				{
					Report(end.ReportDiagnostic, value);
				}
			}
		});
	}

	private static void Report(Action<Diagnostic> report, IOperation value)
		=> report(Diagnostic.Create(DiagnosticDescriptors.FireAndForget, value.Syntax.GetLocation()));

	// Says whether an expression produces a task that only its own code can observe.
	private static bool IsNewTask(IOperation value)
	{
		IOperation produced = Unwrap(value);

		return produced is IInvocationOperation or IObjectCreationOperation && IsTask(produced.Type) && !IsOfScope(produced);
	}

	// Looks through conversions and conditional access to the operation that produces the value.
	private static IOperation Unwrap(IOperation operation) => operation switch
	{
		IConversionOperation conversion => Unwrap(conversion.Operand),
		IConditionalAccessOperation access => Unwrap(access.WhenNotNull),
		_ => operation,
	};

	private static bool IsTask(ITypeSymbol? type)
		=> TypeNames.DerivesFrom(type, TASKS, "Task") || TypeNames.Is(type, TASKS, "ValueTask");

	private static bool IsOfScope(IOperation value)
		=> value is IInvocationOperation { TargetMethod: { Name: "Start", ContainingType: var type } }
			&& TypeNames.Is(type, "GoldBull.AgentDotNet.Concurrency", "TaskScope");

	// CS4014: a call, not behind a conditional access, whose method is async or whose statement is in async code.
	private static bool IsReportedByTheCompiler(IOperation statement, IOperation expression, ISymbol containingSymbol)
	{
		if (expression is not IInvocationOperation call)
		{
			return false;
		}

		if (call.TargetMethod.IsAsync)
		{
			return true;
		}

		for (IOperation? parent = statement.Parent; parent is not null; parent = parent.Parent)
		{
			if (parent is IAnonymousFunctionOperation lambda)
			{
				return lambda.Symbol.IsAsync;
			}

			if (parent is ILocalFunctionOperation localFunction)
			{
				return localFunction.Symbol.IsAsync;
			}
		}

		return containingSymbol is IMethodSymbol { IsAsync: true };
	}

	private static bool IsWriteOnly(ILocalReferenceOperation reference) => reference.Parent switch
	{
		ISimpleAssignmentOperation assignment => assignment.Target == reference && assignment.Parent is IExpressionStatementOperation,
		IArgumentOperation argument => argument.Parameter?.RefKind == RefKind.Out,
		_ => false,
	};
}

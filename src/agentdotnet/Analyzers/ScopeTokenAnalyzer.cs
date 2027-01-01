// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Reports a lambda given to <c>TaskScope.Start</c> that uses neither its cancellation token nor the token of that scope,
/// so cancelling the scope does not reach the task.
/// </summary>
/// <remarks>
/// A method group is not checked. A local that is given the token of the scope anywhere counts as that token.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class ScopeTokenAnalyzer : DiagnosticAnalyzer
{
	/// <summary>
	/// Gets the diagnostics this analyzer can report.
	/// </summary>
	/// <value>The descriptor of <c>GBAG104</c>.</value>
	public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(DiagnosticDescriptors.IgnoredScopeToken);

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
		context.RegisterOperationAction(Analyze, OperationKind.Invocation);
	}

	private static void Analyze(OperationAnalysisContext context)
	{
		IInvocationOperation start = (IInvocationOperation)context.Operation;

		if (!TaskScopes.IsStart(start)
			|| start.Arguments.Length != 1
			|| start.Arguments[0].Value is not IDelegateCreationOperation { Target: IAnonymousFunctionOperation lambda }
			|| UsesToken(lambda, start.Instance))
		{
			return;
		}

		context.ReportDiagnostic(Diagnostic.Create(DiagnosticDescriptors.IgnoredScopeToken, start.Arguments[0].Value.Syntax.GetLocation()));
	}

	private static bool UsesToken(IAnonymousFunctionOperation lambda, IOperation? scope) => lambda.Descendants().Any(operation => operation switch
	{
		IParameterReferenceOperation reference => lambda.Symbol.Parameters.Contains(reference.Parameter, SymbolEqualityComparer.Default),
		ILocalReferenceOperation reference => HoldsScopeToken(lambda, reference.Local, scope),
		_ => IsScopeToken(operation, scope),
	});

	private static bool HoldsScopeToken(IOperation lambda, ILocalSymbol local, IOperation? scope)
	{
		IOperation root = lambda;

		while (root.Parent is { } parent)
		{
			root = parent;
		}

		return root.Descendants().Any(operation => operation switch
		{
			IVariableDeclaratorOperation declarator => SymbolEqualityComparer.Default.Equals(declarator.Symbol, local)
				&& declarator.GetVariableInitializer() is { Value: var value }
				&& IsScopeToken(value, scope),
			ISimpleAssignmentOperation { Target: ILocalReferenceOperation target } assignment => SymbolEqualityComparer.Default.Equals(target.Local, local)
				&& IsScopeToken(assignment.Value, scope),
			_ => false,
		});
	}

	private static bool IsScopeToken(IOperation operation, IOperation? scope)
		=> operation is IPropertyReferenceOperation { Property.Name: "CancellationToken", Instance: { } instance } && IsSame(instance, scope);

	private static bool IsSame(IOperation first, IOperation? second) => (first, second) switch
	{
		(IParameterReferenceOperation a, IParameterReferenceOperation b) => SymbolEqualityComparer.Default.Equals(a.Parameter, b.Parameter),
		(ILocalReferenceOperation a, ILocalReferenceOperation b) => SymbolEqualityComparer.Default.Equals(a.Local, b.Local),
		_ => false,
	};
}

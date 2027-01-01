// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Reports declared ownership that is dropped: a <c>[TakesOwnership]</c> parameter, or the result of a method with
/// <c>[return: TransfersOwnership]</c>, that is not disposed, stored, returned or passed to a <c>[TakesOwnership]</c>
/// parameter.
/// </summary>
/// <remarks>
/// One such use anywhere is enough; paths are not followed. A value given to a constructor or added to a collection
/// counts as stored. A result that CA2000 reports is left to CA2000.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class OwnershipAnalyzer : DiagnosticAnalyzer
{
	private const string ANNOTATIONS = "GoldBull.AgentDotNet.Annotations";

	/// <summary>
	/// Gets the diagnostics this analyzer can report.
	/// </summary>
	/// <value>The descriptor of <c>GBAG103</c>.</value>
	public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(DiagnosticDescriptors.DroppedOwnership);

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
		context.RegisterOperationBlockAction(AnalyzeMethod);
		context.RegisterOperationAction(AnalyzeLocalFunction, OperationKind.LocalFunction);
		context.RegisterOperationAction(AnalyzeCall, OperationKind.Invocation);
	}

	private static void AnalyzeMethod(OperationBlockAnalysisContext context)
	{
		if (context.OwningSymbol is IMethodSymbol method)
		{
			ReportParameters(method, context.OperationBlocks, context.ReportDiagnostic);
		}
	}

	private static void AnalyzeLocalFunction(OperationAnalysisContext context)
	{
		ILocalFunctionOperation function = (ILocalFunctionOperation)context.Operation;

		if (function.Body is { } body)
		{
			ReportParameters(function.Symbol, ImmutableArray.Create<IOperation>(body), context.ReportDiagnostic);
		}
	}

	private static void ReportParameters(IMethodSymbol method, ImmutableArray<IOperation> blocks, Action<Diagnostic> report)
	{
		foreach (IParameterSymbol parameter in method.Parameters)
		{
			// The parameters of a primary constructor are used throughout the type, which these blocks do not show.
			if (parameter.RefKind != RefKind.None
				|| !Has(parameter.GetAttributes(), "TakesOwnershipAttribute")
				|| method.DeclaringSyntaxReferences.Any(static reference => reference.GetSyntax() is Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax))
			{
				continue;
			}

			bool isKept = blocks
				.SelectMany(static block => block.Descendants())
				.Any(operation => operation is IParameterReferenceOperation reference
					&& SymbolEqualityComparer.Default.Equals(reference.Parameter, parameter)
					&& IsKept(reference));

			if (!isKept)
			{
				Report(report, parameter.Locations[0], "'" + parameter.Name + "'");
			}
		}
	}

	private static void AnalyzeCall(OperationAnalysisContext context)
	{
		IInvocationOperation call = (IInvocationOperation)context.Operation;

		if (!Has(call.TargetMethod.OriginalDefinition.GetReturnTypeAttributes(), "TransfersOwnershipAttribute"))
		{
			return;
		}

		if (!IsKept(call) && !IsReportedByCa2000(call, context.Compilation))
		{
			Report(context.ReportDiagnostic, call.Syntax.GetLocation(), "the result of '" + call.TargetMethod.Name + "'");
		}
	}

	// A value put in a local is followed to the uses of that local; one use that keeps it is enough.
	private static bool IsKept(IOperation value)
	{
		(bool isKept, ILocalSymbol? local) = Follow(value);

		if (local is null)
		{
			return isKept;
		}

		IOperation root = value;

		while (root.Parent is { } parent)
		{
			root = parent;
		}

		return root.Descendants().Any(operation => operation is ILocalReferenceOperation reference
			&& SymbolEqualityComparer.Default.Equals(reference.Local, local)
			&& Follow(reference) is var use
			&& (use.Kept || use.Local is not null));
	}

	private static void Report(Action<Diagnostic> report, Location location, string subject)
		=> report(Diagnostic.Create(DiagnosticDescriptors.DroppedOwnership, location, subject));

	private static bool Has(ImmutableArray<AttributeData> attributes, string name)
		=> attributes.Any(attribute => TypeNames.Is(attribute.AttributeClass, ANNOTATIONS, name));

	// Follows a value to what receives it: kept, moved into a local, or neither, which drops it.
	private static (bool Kept, ILocalSymbol? Local) Follow(IOperation value)
	{
		IOperation current = value;

		while (current.Parent is { } next && IsSameValue(next, current))
		{
			current = next;
		}

		return current.Parent switch
		{
			null or IExpressionStatementOperation or IBinaryOperation or IInterpolationOperation => (false, null),
			IIsPatternOperation { Pattern: IConstantPatternOperation or INegatedPatternOperation } => (false, null),
			ISimpleAssignmentOperation assignment => FollowAssignment(assignment, current),
			IVariableInitializerOperation { Parent: IVariableDeclaratorOperation declarator } =>
				IsUsing(declarator) ? (true, null) : (false, declarator.Symbol),
			IInvocationOperation invocation when invocation.Instance == current => (IsDisposal(invocation.TargetMethod), null),
			IMethodReferenceOperation method => (IsDisposal(method.Method), null),
			IMemberReferenceOperation member when member.Instance == current => (false, null),
			IConditionalAccessOperation access when access.Operation == current => (IsKeptByAccess(access.WhenNotNull), null),
			IArgumentOperation argument => (Takes(argument), null),
			_ => (true, null),
		};
	}

	// Operations whose result is the value they are given.
	private static bool IsSameValue(IOperation parent, IOperation child) => parent switch
	{
		IConversionOperation or ICoalesceOperation or IAwaitOperation => true,
		IConditionalOperation conditional => conditional.Condition != child,
		IConditionalAccessOperation access => access.WhenNotNull == child,
		IInvocationOperation { TargetMethod.Name: "ConfigureAwait" } invocation
			=> invocation.Instance == child || (child is IArgumentOperation argument && IsConfiguredSource(argument)),
		IArgumentOperation argument => IsConfiguredSource(argument),
		_ => false,
	};

	// On an IAsyncDisposable, ConfigureAwait is an extension method, which takes the value as its first argument.
	private static bool IsConfiguredSource(IArgumentOperation argument)
		=> argument is { Parameter.Ordinal: 0, Parent: IInvocationOperation { TargetMethod: { Name: "ConfigureAwait", ContainingType: var type } } }
			&& TypeNames.Is(type, "System.Threading.Tasks", "TaskAsyncEnumerableExtensions");

	private static (bool Kept, ILocalSymbol? Local) FollowAssignment(ISimpleAssignmentOperation assignment, IOperation value)
	{
		if (assignment.Value != value)
		{
			return (false, null);
		}

		return assignment.Target switch
		{
			IDiscardOperation => (assignment.Parent is not IExpressionStatementOperation, null),
			ILocalReferenceOperation local when assignment.Parent is IExpressionStatementOperation => (false, local.Local),
			_ => (true, null),
		};
	}

	private static bool IsUsing(IOperation declarator)
	{
		for (IOperation? current = declarator.Parent; current is IVariableDeclarationOperation or IVariableDeclarationGroupOperation or IUsingDeclarationOperation or IUsingOperation; current = current.Parent)
		{
			if (current is IUsingDeclarationOperation or IUsingOperation)
			{
				return true;
			}
		}

		return false;
	}

	private static bool IsDisposal(IMethodSymbol method) => method.Name is "Dispose" or "DisposeAsync" or "Close";

	private static bool IsKeptByAccess(IOperation whenNotNull)
		=> whenNotNull is IInvocationOperation invocation
			&& (IsDisposal(invocation.TargetMethod)
				|| invocation.Arguments.Any(static argument => argument.Value is IConditionalAccessInstanceOperation && Takes(argument)));

	// A constructor or a collection holds on to what it is given.
	private static bool Takes(IArgumentOperation argument)
		=> argument.Parent is IObjectCreationOperation
			|| argument.Parameter is not { RefKind: RefKind.None } parameter
			|| Has(parameter.OriginalDefinition.GetAttributes(), "TakesOwnershipAttribute")
			|| argument.Parent is IInvocationOperation
			{
				TargetMethod: { MethodKind: MethodKind.Constructor } or { Name: "Add" or "TryAdd" or "Enqueue" or "Push" or "Insert" },
			};

	// What CA2000 was seen to report: the result of a call to a method named like a factory that it can see through.
	private static bool IsReportedByCa2000(IInvocationOperation call, Compilation compilation)
	{
		IMethodSymbol method = call.TargetMethod;

		if ((method.Name.IndexOf("Create", StringComparison.OrdinalIgnoreCase) < 0 && method.Name.IndexOf("Open", StringComparison.OrdinalIgnoreCase) < 0)
			|| method.IsVirtual || method.IsAbstract || method.IsOverride || method.ContainingType.TypeKind == TypeKind.Interface
			|| TypeNames.Is(method.ReturnType, "System.Threading.Tasks", "ValueTask")
			|| (TypeNames.Is(method.ReturnType, "System.Threading.Tasks", "Task")
				&& !SymbolEqualityComparer.Default.Equals(method.ContainingAssembly, compilation.Assembly)))
		{
			return false;
		}

		ITypeSymbol result = method.ReturnType is INamedTypeSymbol { Name: "Task", TypeArguments.Length: 1 } task ? task.TypeArguments[0] : method.ReturnType;

		// CA2000 passes over these two, which hold nothing to release.
		if (TypeNames.Is(result, "System.IO", "MemoryStream") || TypeNames.Is(result, "System.IO", "StringReader"))
		{
			return false;
		}

		for (IOperation? current = call.Parent; current is not null; current = current.Parent)
		{
			if (current is IAnonymousFunctionOperation or ILocalFunctionOperation)
			{
				return false;
			}
		}

		return true;
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Reports a direct use of an effect that the governing declaration does not list. Code without a declaration is not
/// checked, and calls are not followed.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class EffectAnalyzer : DiagnosticAnalyzer
{
	/// <summary>
	/// Gets the diagnostics this analyzer can report.
	/// </summary>
	/// <value>The descriptor of <c>GBAG001</c>.</value>
	public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(DiagnosticDescriptors.UndeclaredEffect);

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
		context.RegisterOperationAction(
			Analyze,
			OperationKind.Invocation,
			OperationKind.MethodReference,
			OperationKind.PropertyReference,
			OperationKind.FieldReference,
			OperationKind.EventReference,
			OperationKind.ObjectCreation);
	}

	private static void Analyze(OperationAnalysisContext context)
	{
		if (EffectCatalog.Match(context.Operation, context.ContainingSymbol, context.Compilation) is not var (effects, subject)
			|| Mentions.IsOnlyNamed(context.Operation)
			|| EffectDeclaration.Find(context.ContainingSymbol) is not { } declaration
			|| (declaration.Effects & DeclaredEffects.Unknown) != 0)
		{
			return;
		}

		DeclaredEffects undeclared = effects & ~declaration.Effects;

		if (undeclared != DeclaredEffects.None)
		{
			context.ReportDiagnostic(Diagnostic.Create(
				DiagnosticDescriptors.UndeclaredEffect,
				context.Operation.Syntax.GetLocation(),
				subject,
				undeclared,
				declaration.Subject));
		}
	}
}

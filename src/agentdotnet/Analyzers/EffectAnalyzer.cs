// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;
using System.Globalization;

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Reports a use of an effect that the governing declaration does not list: a direct use, or a use of a member that
/// declares the effect or that the consumer's catalogue lists. Code without a declaration is not checked.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
internal sealed class EffectAnalyzer : DiagnosticAnalyzer
{
	/// <summary>
	/// The property of a <c>GBAG001</c> diagnostic that holds the number of the kinds the declaration lacks.
	/// </summary>
	public const string MISSING_PROPERTY = "MissingEffects";

	/// <summary>
	/// Gets the diagnostics this analyzer can report.
	/// </summary>
	/// <value>The descriptors of <c>GBAG001</c> and <c>GBAG002</c>.</value>
	public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
		ImmutableArray.Create(DiagnosticDescriptors.UndeclaredEffect, DiagnosticDescriptors.MalformedCatalogEntry);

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
		context.RegisterCompilationStartAction(Start);
	}

	private static void Start(CompilationStartAnalysisContext context)
	{
		ConsumerCatalog catalog = ConsumerCatalog.Read(context.Options.AdditionalFiles, context.CancellationToken);

		context.RegisterAdditionalFileAction(file =>
		{
			foreach (Diagnostic problem in catalog.ProblemsOf(file.AdditionalFile.Path))
			{
				file.ReportDiagnostic(problem);
			}
		});
		context.RegisterOperationAction(
			operation => Analyze(operation, catalog),
			OperationKind.Invocation,
			OperationKind.MethodReference,
			OperationKind.PropertyReference,
			OperationKind.FieldReference,
			OperationKind.EventReference,
			OperationKind.ObjectCreation);
	}

	private static void Analyze(OperationAnalysisContext context, ConsumerCatalog catalog)
	{
		if (EffectDeclaration.Find(context.ContainingSymbol) is not { } declaration
			|| (declaration.Effects & DeclaredEffects.Unknown) != 0
			|| Mentions.IsOnlyNamed(context.Operation))
		{
			return;
		}

		(DeclaredEffects Effects, string Subject)? direct = EffectCatalog.Match(context.Operation, context.ContainingSymbol, context.Compilation);
		(DeclaredEffects Effects, string Subject)? called = CalleeEffects.Match(context.Operation, catalog);
		DeclaredEffects undeclared = ((direct?.Effects ?? DeclaredEffects.None) | (called?.Effects ?? DeclaredEffects.None)) & ~declaration.Effects;

		if (undeclared == DeclaredEffects.None)
		{
			return;
		}

		Location[] attribute = declaration.Attribute.ApplicationSyntaxReference is { } reference
			? [reference.GetSyntax(context.CancellationToken).GetLocation()]
			: [];

		context.ReportDiagnostic(Diagnostic.Create(
			DiagnosticDescriptors.UndeclaredEffect,
			context.Operation.Syntax.GetLocation(),
			attribute,
			ImmutableDictionary<string, string?>.Empty.Add(MISSING_PROPERTY, ((int)undeclared).ToString(CultureInfo.InvariantCulture)),
			(direct ?? called).GetValueOrDefault().Subject,
			undeclared,
			declaration.Subject));
	}
}

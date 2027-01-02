// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using Microsoft.CodeAnalysis.Text;

namespace GoldBull.AgentDotNet.Generators;

/// <summary>
/// Completes each type marked with <c>RefinementAttribute</c> with a constructor that validates the value with the named
/// predicate, and with a CsCheck generator when the compilation references CsCheck.
/// </summary>
[Generator(LanguageNames.CSharp)]
internal sealed class RefinementGenerator : IIncrementalGenerator
{
	/// <summary>
	/// The name of the pipeline step that reads the marked types.
	/// </summary>
	public const string MODEL_STEP = "Refinement";

	private const string ATTRIBUTE = "GoldBull.AgentDotNet.Annotations.RefinementAttribute";

	/// <summary>
	/// Builds the pipeline.
	/// </summary>
	/// <param name="context">The initialization context.</param>
	public void Initialize(IncrementalGeneratorInitializationContext context)
	{
		IncrementalValuesProvider<RefinementResult> results = context.SyntaxProvider
			.ForAttributeWithMetadataName(
				ATTRIBUTE,
				static (node, _) => node is TypeDeclarationSyntax,
				static (marked, cancellationToken) => RefinementReader.Read((INamedTypeSymbol)marked.TargetSymbol, marked.Attributes[0], cancellationToken))
			.WithTrackingName(MODEL_STEP);

		IncrementalValueProvider<(bool Json, bool CsCheck)> libraries = context.CompilationProvider.Select(static (compilation, _) => (
			compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonConstructorAttribute") is not null,
			compilation.GetTypeByMetadataName("CsCheck.Gen") is not null));

		context.RegisterSourceOutput(results.Combine(libraries), static (output, input) => Produce(output, input.Left, input.Right.Json, input.Right.CsCheck));
	}

	private static void Produce(SourceProductionContext context, RefinementResult result, bool hasJsonConstructor, bool hasCsCheck)
	{
		if (result.Model is { } model)
		{
			context.AddSource(model.HintName, SourceText.From(RefinementWriter.Write(model, hasJsonConstructor, hasCsCheck), Encoding.UTF8));

			return;
		}

		Location location = result.Position is { } position ? Location.Create(position.Path, position.Span, position.Lines) : Location.None;
		context.ReportDiagnostic(Diagnostic.Create(DiagnosticDescriptors.CannotGenerate, location, result.TypeName, result.Problem));
	}
}

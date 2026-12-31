// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;

namespace GoldBull.Lode.Generators;

/// <summary>
/// Source generator of Lode serializer metadata.
/// </summary>
/// <remarks>
/// <para>
/// It writes the metadata of every partial context that lists types, reports registries that break a rule, and, in a
/// project that references <c>GoldBull.Lode</c>, writes the listing of the registries.
/// </para>
/// </remarks>
[Generator]
internal sealed class LodeSerializerGenerator : IIncrementalGenerator
{
	/// <inheritdoc/>
	public void Initialize(IncrementalGeneratorInitializationContext context)
	{
		IncrementalValuesProvider<RegistryModel> registries = context.SyntaxProvider.ForAttributeWithMetadataName(
			Symbols.POLYMORPHIC,
			static (_, _) => true,
			static (attributed, _) => PolymorphismGenerator.Read((INamedTypeSymbol)attributed.TargetSymbol, attributed.SemanticModel.Compilation));

		context.RegisterSourceOutput(registries.Where(static r => r.Diagnostics.Count > 0).Combine(context.CompilationProvider), static (output, pair) =>
		{
			foreach (DiagnosticModel diagnostic in pair.Left.Diagnostics)
			{
				output.ReportDiagnostic(diagnostic.ToDiagnostic(pair.Right));
			}
		});

		IncrementalValueProvider<ImmutableArray<RegistryModel>> all = registries.Collect();
		IncrementalValueProvider<bool> referencesLode = context.CompilationProvider.Select(static (compilation, _) => compilation.GetTypeByMetadataName(Symbols.SERIALIZABLE) is not null);
		context.RegisterSourceOutput(all.Combine(referencesLode), static (output, pair) =>
		{
			// The file is written without registries too, so that the build never compares a stale listing.
			if (pair.Right)
			{
				output.AddSource(RegistryFileGenerator.FILE_NAME, RegistryFileGenerator.Emit(pair.Left.Where(r => r.Diagnostics.Count == 0).ToImmutableArray()));
			}
		});

		IncrementalValuesProvider<ContextModel> contexts = context.SyntaxProvider.ForAttributeWithMetadataName(
			Symbols.SERIALIZABLE,
			static (_, _) => true,
			static (attributed, cancellationToken) => SerializerGenerator.Generate(attributed.SemanticModel.Compilation, (INamedTypeSymbol)attributed.TargetSymbol, cancellationToken));

		IncrementalValueProvider<EquatableArray<string>> tags = all.Select(static (models, _) => new EquatableArray<string>(
			models.SelectMany(r => r.Entries).SelectMany(e => new[] { e.Tag }.Concat(e.Aliases)).Distinct(StringComparer.Ordinal).OrderBy(t => t, StringComparer.Ordinal).ToImmutableArray()));

		// Only a model with errors is joined with the compilation, which changes with every edit, so the rest stays cached.
		context.RegisterSourceOutput(contexts.Where(static c => c.Diagnostics.Count > 0).Combine(context.CompilationProvider), static (output, pair) =>
		{
			foreach (DiagnosticModel diagnostic in pair.Left.Diagnostics)
			{
				output.ReportDiagnostic(diagnostic.ToDiagnostic(pair.Right));
			}
		});

		context.RegisterSourceOutput(contexts.Combine(tags), static (output, pair) =>
		{
			ContextModel model = pair.Left;
			string known = pair.Right.Count == 0
				? string.Empty
				: "\n\tprotected override bool IsRegisteredTag(string tag)\n\t\t=> tag is " + string.Join(" or ", pair.Right.Select(PolymorphismGenerator.Literal)) + ";\n";
			output.AddSource(model.HintName, model.Header + model.Body + known + model.Footer);
		});
	}
}

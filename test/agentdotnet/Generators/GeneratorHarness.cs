// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;

using Microsoft.CodeAnalysis.CSharp;

namespace GoldBull.AgentDotNet.Generators;

/// <summary>
/// Compiles source text with the references of this test project and runs the generator over it.
/// </summary>
internal static class GeneratorHarness
{
	private static readonly Lazy<ImmutableArray<MetadataReference>> _references = new(static () =>
	[
		.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
			.Split(Path.PathSeparator)
			.Select(static path => (MetadataReference)MetadataReference.CreateFromFile(path)),
	]);

	/// <summary>
	/// Creates the compilation of a source file.
	/// </summary>
	/// <param name="source">The C# source.</param>
	/// <param name="withCsCheck">Whether the compilation references CsCheck.</param>
	/// <returns>The compilation.</returns>
	public static CSharpCompilation Compile(string source, bool withCsCheck = false) =>
		CSharpCompilation.Create(
			"GeneratorTests",
			[Parse("using GoldBull.AgentDotNet.Annotations;\n" + source)],
			_references.Value.Where(reference => withCsCheck || !reference.Display!.EndsWith("CsCheck.dll", StringComparison.Ordinal)),
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

	/// <summary>
	/// Parses a source file as the generator driver parses generated files.
	/// </summary>
	/// <param name="source">The C# source.</param>
	/// <returns>The syntax tree.</returns>
	public static SyntaxTree Parse(string source) => CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest));

	/// <summary>
	/// Creates a driver of the generator that records the steps it ran.
	/// </summary>
	/// <returns>The driver.</returns>
	public static GeneratorDriver CreateDriver() =>
		CSharpGeneratorDriver.Create(
			[new RefinementGenerator().AsSourceGenerator()],
			parseOptions: new CSharpParseOptions(LanguageVersion.Latest),
			driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

	/// <summary>
	/// Runs the generator and returns what it produced.
	/// </summary>
	/// <param name="source">The C# source.</param>
	/// <param name="withCsCheck">Whether the compilation references CsCheck.</param>
	/// <returns>The generated texts, the generator's diagnostics and the errors of the completed compilation.</returns>
	public static (IReadOnlyList<string> Sources, IReadOnlyList<Diagnostic> Diagnostics, IReadOnlyList<Diagnostic> Errors) Run(string source, bool withCsCheck = false)
	{
		GeneratorDriver driver = CreateDriver().RunGeneratorsAndUpdateCompilation(Compile(source, withCsCheck), out Compilation completed, out ImmutableArray<Diagnostic> diagnostics);

		return (
			[.. driver.GetRunResult().Results.Single().GeneratedSources.Select(static generated => generated.SourceText.ToString())],
			diagnostics,
			[.. completed.GetDiagnostics().Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)]);
	}
}

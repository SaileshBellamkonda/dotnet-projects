// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;

using GoldBull.CodeTools.Logging;

using Microsoft.CodeAnalysis.CSharp;

namespace GoldBull.CodeTools;

/// <summary>
/// Runs the <c>LocalizedLoggerMessage</c> generator in-process over source text with the same references a test project has.
/// </summary>
internal static class GeneratorHarness
{
	private static readonly Lazy<ImmutableArray<MetadataReference>> _references = new(LoadReferences);

	/// <summary>
	/// Runs the generator over one source file.
	/// </summary>
	/// <param name="source">The C# source.</param>
	/// <param name="translations">Translation files as (path, content) pairs.</param>
	/// <returns>The outcome of the run.</returns>
	public static GeneratorRun Run(string source, params (string Path, string Text)[] translations)
		=> Run([source], translations);

	/// <summary>
	/// Runs the generator over several source files, which become separate syntax trees.
	/// </summary>
	/// <param name="sources">The C# sources, in order.</param>
	/// <param name="translations">Translation files as (path, content) pairs.</param>
	/// <returns>The outcome of the run.</returns>
	public static GeneratorRun Run(IReadOnlyList<string> sources, params (string Path, string Text)[] translations)
	{
		GeneratorDriver driver = CreateDriver(translations);
		Compilation compilation = CreateCompilation(sources);

		driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out ImmutableArray<Diagnostic> diagnostics);

		return new GeneratorRun(driver, compilation, output, diagnostics);
	}

	/// <summary>
	/// Runs the generator over source files that have explicit paths, so a test can change the order of the files without
	/// changing their names, and can change the references the compilation has.
	/// </summary>
	/// <param name="sources">The C# sources as (path, content) pairs, in order.</param>
	/// <param name="translations">Translation files as (path, content) pairs, in order.</param>
	/// <param name="includeReference">Decides, by file name, which of the references of this project the compilation keeps; <see langword="null"/> keeps all.</param>
	/// <param name="languageVersion">The C# language version the sources and the generated code are parsed with.</param>
	/// <param name="extraReferences">References to add to the ones of this project.</param>
	/// <param name="documentationMode">Whether XML comments are only parsed or also checked; checking them reports every malformed comment, and the missing ones are left out of it.</param>
	/// <returns>The outcome of the run.</returns>
	public static GeneratorRun RunFiles(
		IReadOnlyList<(string Path, string Text)> sources,
		IReadOnlyList<(string Path, string Text)> translations,
		Func<string, bool>? includeReference = null,
		LanguageVersion languageVersion = LanguageVersion.Latest,
		IReadOnlyList<MetadataReference>? extraReferences = null,
		DocumentationMode documentationMode = DocumentationMode.Parse)
	{
		GeneratorDriver driver = CreateDriver([.. translations.Select(file => (AdditionalText)new InMemoryAdditionalText(file.Path, file.Text))], languageVersion, documentationMode);
		Compilation compilation = CreateCompilation(sources, includeReference, languageVersion, extraReferences, documentationMode);

		driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out ImmutableArray<Diagnostic> diagnostics);

		return new GeneratorRun(driver, compilation, output, diagnostics);
	}

	/// <summary>
	/// Runs an existing driver over a compilation, as the compiler does for the next edit of the same project.
	/// </summary>
	/// <param name="driver">The driver of the previous run.</param>
	/// <param name="compilation">The edited compilation.</param>
	/// <returns>The outcome of the run, which carries the driver for the run after it.</returns>
	public static GeneratorRun Advance(GeneratorDriver driver, Compilation compilation)
	{
		ArgumentNullException.ThrowIfNull(driver);
		ArgumentNullException.ThrowIfNull(compilation);

		GeneratorDriver next = driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out ImmutableArray<Diagnostic> diagnostics);

		return new GeneratorRun(next, compilation, output, diagnostics);
	}

	/// <summary>
	/// Creates a driver that tracks incremental steps, for tests that edit the input and run again.
	/// </summary>
	/// <param name="translations">Translation files as (path, content) pairs.</param>
	/// <returns>A driver that has not run yet.</returns>
	public static GeneratorDriver CreateDriver(params (string Path, string Text)[] translations)
	{
		CSharpParseOptions parseOptions = new(LanguageVersion.Latest);
		ImmutableArray<AdditionalText> additionalTexts = [.. translations.Select(file => (AdditionalText)new InMemoryAdditionalText(file.Path, file.Text))];

		return CSharpGeneratorDriver.Create(
			generators: [new LocalizedLoggerMessageGenerator().AsSourceGenerator()],
			additionalTexts: additionalTexts,
			parseOptions: parseOptions,
			optionsProvider: null,
			driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
	}

	/// <summary>
	/// Creates a driver over translation files the caller keeps hold of, so a later run can remove or replace them.
	/// </summary>
	/// <param name="additionalTexts">The translation files.</param>
	/// <returns>A driver that has not run yet.</returns>
	public static GeneratorDriver CreateDriver(IReadOnlyList<AdditionalText> additionalTexts)
		=> CreateDriver(additionalTexts, LanguageVersion.Latest);

	/// <summary>
	/// Creates a driver over translation files the caller keeps hold of, that parses generated code with a given language version.
	/// </summary>
	/// <param name="additionalTexts">The translation files.</param>
	/// <param name="languageVersion">The C# language version.</param>
	/// <returns>A driver that has not run yet.</returns>
	/// <param name="documentationMode">Whether generated XML comments are only parsed or also checked.</param>
	public static GeneratorDriver CreateDriver(IReadOnlyList<AdditionalText> additionalTexts, LanguageVersion languageVersion, DocumentationMode documentationMode = DocumentationMode.Parse)
	{
		ArgumentNullException.ThrowIfNull(additionalTexts);

		return CSharpGeneratorDriver.Create(
			generators: [new LocalizedLoggerMessageGenerator().AsSourceGenerator()],
			additionalTexts: [.. additionalTexts],
			parseOptions: new CSharpParseOptions(languageVersion, documentationMode),
			optionsProvider: null,
			driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
	}

	/// <summary>
	/// Parses a source file with the language version the harness compiles with.
	/// </summary>
	/// <param name="path">The path the tree reports.</param>
	/// <param name="text">The C# source.</param>
	/// <returns>The syntax tree.</returns>
	public static SyntaxTree ParseTree(string path, string text)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(text);

		return CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Latest), path: path);
	}

	/// <summary>
	/// Creates a compilation of the given sources with the references of this test project.
	/// </summary>
	/// <param name="sources">The C# sources.</param>
	/// <returns>The compilation.</returns>
	public static CSharpCompilation CreateCompilation(IReadOnlyList<string> sources)
		=> CreateCompilation([.. sources.Select((text, index) => ($"/src/File{index}.cs", text))]);

	/// <summary>
	/// Creates a compilation of source files that have explicit paths.
	/// </summary>
	/// <param name="sources">The C# sources as (path, content) pairs.</param>
	/// <param name="includeReference">Decides, by file name, which of the references of this project the compilation keeps; <see langword="null"/> keeps all.</param>
	/// <returns>The compilation.</returns>
	/// <param name="languageVersion">The C# language version the sources are parsed with.</param>
	/// <param name="extraReferences">References to add to the ones of this project.</param>
	/// <param name="documentationMode">Whether XML comments are only parsed or also checked; the warning about a missing comment is suppressed.</param>
	public static CSharpCompilation CreateCompilation(
		IReadOnlyList<(string Path, string Text)> sources,
		Func<string, bool>? includeReference = null,
		LanguageVersion languageVersion = LanguageVersion.Latest,
		IReadOnlyList<MetadataReference>? extraReferences = null,
		DocumentationMode documentationMode = DocumentationMode.Parse)
	{
		CSharpParseOptions parseOptions = new(languageVersion, documentationMode);
		IEnumerable<SyntaxTree> trees = sources.Select(file => CSharpSyntaxTree.ParseText(file.Text, parseOptions, path: file.Path));
		IEnumerable<MetadataReference> references = _references.Value
			.Where(reference => includeReference is null || reference is not PortableExecutableReference { FilePath: string filePath } || includeReference(System.IO.Path.GetFileName(filePath)))
			.Concat(extraReferences ?? []);

		return CSharpCompilation.Create(
			"GeneratorTests",
			trees,
			references,
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable)
				.WithSpecificDiagnosticOptions([new KeyValuePair<string, ReportDiagnostic>("CS1591", ReportDiagnostic.Suppress)]));
	}

	/// <summary>
	/// Compiles a library from source and returns it as a reference, so a test can give the compilation a second assembly that declares
	/// a type the references already declare.
	/// </summary>
	/// <param name="assemblyName">The name of the assembly.</param>
	/// <param name="source">The C# source of the library.</param>
	/// <returns>A reference to the compiled library.</returns>
	public static MetadataReference CompileReference(string assemblyName, string source)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(assemblyName);
		ArgumentNullException.ThrowIfNull(source);

		CSharpCompilation library = CSharpCompilation.Create(
			assemblyName,
			[CSharpSyntaxTree.ParseText(source)],
			_references.Value,
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		using MemoryStream stream = new();
		Microsoft.CodeAnalysis.Emit.EmitResult result = library.Emit(stream);

		if (!result.Success)
		{
			throw new InvalidOperationException("The library does not compile: " + string.Join("; ", result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)));
		}

		return MetadataReference.CreateFromImage(stream.ToArray());
	}

	private static ImmutableArray<MetadataReference> LoadReferences()
	{
		string trusted = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;

		return [.. trusted.Split(System.IO.Path.PathSeparator).Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))];
	}
}

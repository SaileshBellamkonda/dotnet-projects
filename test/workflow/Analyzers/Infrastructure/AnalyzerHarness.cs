// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace GoldBull.Workflow.Analyzers;

/// <summary>
/// Compiles source text with the references of this test project, which include the real GoldBull.Workflow, and runs
/// the determinism analyzer over it.
/// </summary>
internal static class AnalyzerHarness
{
	/// <summary>
	/// The using directives every test source starts with.
	/// </summary>
	public const string USINGS = """
		using System;
		using System.Collections.Generic;
		using System.Linq;
		using System.Threading;
		using System.Threading.Tasks;
		using GoldBull.Workflow;
		using GoldBull.Workflow.Attributes;
		using GoldBull.Workflow.Engine;

		""";

	/// <summary>
	/// The input and result types test sources use, declared after the source so the source keeps its own positions.
	/// </summary>
	private const string TYPES = """


		public sealed record Payload : BaseInput;

		public sealed record Answer : BaseResult;
		""";

	private static readonly Lazy<ImmutableArray<MetadataReference>> _references = new(LoadReferences);

	/// <summary>
	/// Compiles a source file and returns the diagnostics of the analyzer.
	/// </summary>
	/// <param name="source">The C# source without using directives.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns one finding per diagnostic, in source order.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the source does not compile.</exception>
	public static async Task<IReadOnlyList<Finding>> AnalyzeAsync(string source, CancellationToken cancellationToken = default)
		=> await AnalyzeAsync(CreateSourceCompilation(source, cancellationToken), cancellationToken).ConfigureAwait(false);

	/// <summary>
	/// Puts statements into the body of a workflow.
	/// </summary>
	/// <param name="statements">The statements, which can use <c>context</c> and <c>input</c>.</param>
	/// <param name="members">Further members of the workflow class.</param>
	/// <returns>The source of the workflow class.</returns>
	public static string InWorkflow(string statements, string members = "") => $$"""
		public sealed class Order : WorkflowBase<Payload, Answer>
		{
			{{members}}

			protected override async Task<Answer> ExecuteAsync(WorkflowRunContext context, Payload input)
			{
				{{statements}}
				await context.CreateTimer(context.CurrentUtcDateTime, 0).ConfigureAwait(true);
				return new Answer();
			}
		}
		""";

	/// <summary>
	/// Runs the analyzer over a compilation.
	/// </summary>
	/// <param name="compilation">The compilation, which must compile without errors.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns one finding per diagnostic, in source order.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the compilation has errors or the analyzer throws.</exception>
	public static async Task<IReadOnlyList<Finding>> AnalyzeAsync(CSharpCompilation compilation, CancellationToken cancellationToken = default)
	{
		EnsureCompiles(compilation, cancellationToken);

		List<Exception> failures = [];
		CompilationWithAnalyzersOptions options = new(
			new AnalyzerOptions([]),
			onAnalyzerException: (exception, _, _) => failures.Add(exception),
			concurrentAnalysis: true,
			logAnalyzerExecutionTime: false);
		ImmutableArray<Diagnostic> diagnostics = await compilation
			.WithAnalyzers([new WorkflowDeterminismAnalyzer()], options)
			.GetAnalyzerDiagnosticsAsync(cancellationToken)
			.ConfigureAwait(false);

		if (failures.Count > 0)
		{
			throw new InvalidOperationException("The analyzer threw: " + failures[0]);
		}

		return
		[
			.. diagnostics
				.OrderBy(static diagnostic => diagnostic.Location.SourceSpan.Start)
				.Select(static diagnostic => new Finding(
					diagnostic.Id,
					diagnostic.Location.SourceTree!.GetText().ToString(diagnostic.Location.SourceSpan),
					diagnostic.GetMessage(CultureInfo.InvariantCulture))),
		];
	}

	/// <summary>
	/// Creates a compilation of a source file without using directives, adding them and the input and result types.
	/// </summary>
	/// <param name="source">The C# source.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while compiling.</param>
	/// <returns>The compilation.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the source does not compile.</exception>
	public static CSharpCompilation CreateSourceCompilation(string source, CancellationToken cancellationToken)
	{
		CSharpCompilation compilation = CreateCompilation(USINGS + source + TYPES);
		EnsureCompiles(compilation, cancellationToken);

		return compilation;
	}

	/// <summary>
	/// Creates a compilation of one source file.
	/// </summary>
	/// <param name="source">The complete C# source.</param>
	/// <param name="includeReference">Decides, by file name, which of the references of this project the compilation keeps; <see langword="null"/> keeps all.</param>
	/// <param name="assemblyName">The name of the assembly.</param>
	/// <returns>The compilation.</returns>
	public static CSharpCompilation CreateCompilation(string source, Func<string, bool>? includeReference = null, string assemblyName = "AnalyzerTests")
	{
		IEnumerable<MetadataReference> references = _references.Value
			.Where(reference => includeReference is null || reference is not PortableExecutableReference { FilePath: string filePath } || includeReference(System.IO.Path.GetFileName(filePath)));

		return CSharpCompilation.Create(
			assemblyName,
			[CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest), path: "/src/File.cs")],
			references,
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Enable));
	}

	/// <summary>
	/// Compiles a library that a test source can reference.
	/// </summary>
	/// <param name="source">The C# source without using directives.</param>
	/// <param name="asFile">
	/// <see langword="true"/> for a reference to the built assembly, as a command line build has it;
	/// <see langword="false"/> for a reference to the compilation, as an editor has a project reference.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while compiling.</param>
	/// <returns>The reference.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the library does not compile.</exception>
	public static MetadataReference CreateLibrary(string source, bool asFile, CancellationToken cancellationToken)
	{
		CSharpCompilation library = CreateCompilation(USINGS + source, assemblyName: "Library");
		EnsureCompiles(library, cancellationToken);

		if (!asFile)
		{
			return library.ToMetadataReference();
		}

		using MemoryStream image = new();
		return library.Emit(image, cancellationToken: cancellationToken).Success
			? MetadataReference.CreateFromImage(image.ToArray())
			: throw new InvalidOperationException("The library cannot be emitted.");
	}

	private static void EnsureCompiles(CSharpCompilation compilation, CancellationToken cancellationToken)
	{
		List<Diagnostic> errors = [.. compilation.GetDiagnostics(cancellationToken).Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)];

		if (errors.Count > 0)
		{
			throw new InvalidOperationException("The source does not compile: " + string.Join("; ", errors));
		}
	}

	private static ImmutableArray<MetadataReference> LoadReferences()
	{
		string trusted = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;

		return [.. trusted.Split(System.IO.Path.PathSeparator).Select(static path => (MetadataReference)MetadataReference.CreateFromFile(path))];
	}
}

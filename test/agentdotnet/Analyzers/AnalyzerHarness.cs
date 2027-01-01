// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace GoldBull.AgentDotNet.Analyzers;

/// <summary>
/// Compiles source text with the references of this test project, which include the real annotations, and runs an
/// analyzer over it.
/// </summary>
internal static class AnalyzerHarness
{
	/// <summary>
	/// The using directives every test source starts with.
	/// </summary>
	private const string USINGS = """
		using System;
		using System.Collections.Generic;
		using System.Data;
		using System.Data.Common;
		using System.Diagnostics;
		using System.IO;
		using System.Linq;
		using System.Net;
		using System.Net.Http;
		using System.Net.Sockets;
		using System.Security.Cryptography;
		using System.Threading.Tasks;
		using GoldBull.AgentDotNet.Annotations;
		using GoldBull.AgentDotNet.Concurrency;

		""";

	private static readonly Lazy<ImmutableArray<MetadataReference>> _references = new(LoadReferences);

	/// <summary>
	/// Compiles a source file and returns the diagnostics of the analyzer.
	/// </summary>
	/// <param name="analyzer">The analyzer to run.</param>
	/// <param name="source">The C# source without using directives.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns one finding per diagnostic, in source order.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the source does not compile or the analyzer throws.</exception>
	public static Task<IReadOnlyList<Finding>> AnalyzeAsync(DiagnosticAnalyzer analyzer, string source, CancellationToken cancellationToken = default) =>
		RunAsync(analyzer, source, includeUnawaitedCallWarnings: false, cancellationToken);

	/// <summary>
	/// Compiles a source file and returns the diagnostics of the analyzer together with the compiler's CS4014 warnings.
	/// </summary>
	/// <param name="analyzer">The analyzer to run.</param>
	/// <param name="source">The C# source without using directives.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns one finding per diagnostic, in source order.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the source does not compile or the analyzer throws.</exception>
	public static Task<IReadOnlyList<Finding>> AnalyzeWithUnawaitedCallWarningsAsync(DiagnosticAnalyzer analyzer, string source, CancellationToken cancellationToken = default) =>
		RunAsync(analyzer, source, includeUnawaitedCallWarnings: true, cancellationToken);

	private static async Task<IReadOnlyList<Finding>> RunAsync(DiagnosticAnalyzer analyzer, string source, bool includeUnawaitedCallWarnings, CancellationToken cancellationToken)
	{
		CSharpCompilation compilation = CSharpCompilation.Create(
			"AnalyzerTests",
			[CSharpSyntaxTree.ParseText(USINGS + source, new CSharpParseOptions(LanguageVersion.Latest), path: "/src/File.cs", cancellationToken: cancellationToken)],
			_references.Value,
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

		List<Diagnostic> errors = [.. compilation.GetDiagnostics(cancellationToken).Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)];

		if (errors.Count > 0)
		{
			throw new InvalidOperationException("The source does not compile: " + string.Join("; ", errors));
		}

		List<Exception> failures = [];
		CompilationWithAnalyzersOptions options = new(
			new AnalyzerOptions([]),
			onAnalyzerException: (exception, _, _) => failures.Add(exception),
			concurrentAnalysis: true,
			logAnalyzerExecutionTime: false);
		ImmutableArray<Diagnostic> diagnostics = await compilation
			.WithAnalyzers([analyzer], options)
			.GetAnalyzerDiagnosticsAsync(cancellationToken)
			.ConfigureAwait(false);

		if (failures.Count > 0)
		{
			throw new InvalidOperationException("The analyzer threw: " + failures[0]);
		}

		if (includeUnawaitedCallWarnings)
		{
			diagnostics = diagnostics.AddRange(compilation.GetDiagnostics(cancellationToken).Where(static diagnostic => diagnostic.Id == "CS4014"));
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

	private static ImmutableArray<MetadataReference> LoadReferences()
	{
		string trusted = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;

		return [.. trusted.Split(System.IO.Path.PathSeparator).Select(static path => (MetadataReference)MetadataReference.CreateFromFile(path))];
	}
}

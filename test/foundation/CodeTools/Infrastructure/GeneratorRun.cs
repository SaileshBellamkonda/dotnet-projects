// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Immutable;

namespace GoldBull.CodeTools;

/// <summary>
/// The outcome of running the <c>LocalizedLoggerMessage</c> generator over a piece of source.
/// </summary>
/// <param name="Driver">The driver after the run, for further incremental runs.</param>
/// <param name="InputCompilation">The compilation the generator ran over.</param>
/// <param name="OutputCompilation">The compilation including the generated source.</param>
/// <param name="GeneratorDiagnostics">The diagnostics the generator reported.</param>
internal sealed record GeneratorRun(
	GeneratorDriver Driver,
	Compilation InputCompilation,
	Compilation OutputCompilation,
	ImmutableArray<Diagnostic> GeneratorDiagnostics)
{
	/// <summary>
	/// Gets the generated sources by hint name.
	/// </summary>
	public IReadOnlyDictionary<string, string> GeneratedSources
		=> Driver.GetRunResult().Results.SelectMany(result => result.GeneratedSources).ToDictionary(source => source.HintName, source => source.SourceText.ToString(), StringComparer.Ordinal);

	/// <summary>
	/// Gets all generated source as one string, for assertions that do not care which type it belongs to.
	/// </summary>
	public string AllGeneratedSource => string.Join("\n", GeneratedSources.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Value));

	/// <summary>
	/// Gets the ids of the diagnostics the generator reported.
	/// </summary>
	public IReadOnlyList<string> GeneratorDiagnosticIds => [.. GeneratorDiagnostics.Select(diagnostic => diagnostic.Id)];

	/// <summary>
	/// Gets the errors and warnings the compiler reports for the output compilation, which must be empty for valid input.
	/// </summary>
	public IReadOnlyList<Diagnostic> CompilationProblems
		=> [.. OutputCompilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning)];
}

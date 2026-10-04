// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools;

/// <summary>
/// Assertions over a <see cref="GeneratorRun"/> that explain themselves when they fail.
/// </summary>
internal static class RunAssert
{
	/// <summary>
	/// Asserts that the generator reported nothing and that the output compiles without warnings or errors.
	/// </summary>
	/// <param name="run">The run.</param>
	public static void Clean(GeneratorRun run)
	{
		ArgumentNullException.ThrowIfNull(run);

		Assert.True(run.GeneratorDiagnostics.IsEmpty, "The generator reported: " + string.Join("; ", run.GeneratorDiagnostics.Select(diagnostic => diagnostic.ToString())));
		Assert.True(run.CompilationProblems.Count == 0, "The output does not compile cleanly: " + string.Join("; ", run.CompilationProblems.Select(diagnostic => diagnostic.ToString())) + "\n" + run.AllGeneratedSource);
	}

	/// <summary>
	/// Asserts that the output compiles without warnings or errors, whatever the generator reported.
	/// </summary>
	/// <param name="run">The run.</param>
	public static void Compiles(GeneratorRun run)
	{
		ArgumentNullException.ThrowIfNull(run);

		Assert.True(run.CompilationProblems.Count == 0, "The output does not compile cleanly: " + string.Join("; ", run.CompilationProblems.Select(diagnostic => diagnostic.ToString())) + "\n" + run.AllGeneratedSource);
	}

	/// <summary>
	/// Returns the generated source of a run that generated exactly one file.
	/// </summary>
	/// <param name="run">The run.</param>
	/// <returns>The text of the file.</returns>
	public static string OnlySource(GeneratorRun run)
	{
		ArgumentNullException.ThrowIfNull(run);

		KeyValuePair<string, string> only = Assert.Single(run.GeneratedSources);

		return only.Value;
	}
}

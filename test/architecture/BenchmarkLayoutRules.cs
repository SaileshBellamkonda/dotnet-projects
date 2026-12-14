// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The layout of <c>benchmark/</c>: it mirrors <c>test/</c>, and every benchmark project is in the solution, so that CI compiles it.
/// </summary>
internal static class BenchmarkLayoutRules
{
	private const string ROOT = "benchmark/";

	private const string SUFFIX = ".Benchmarks.csproj";

	/// <summary>
	/// Judges the benchmark projects against the solution and the test tree.
	/// </summary>
	/// <param name="onDisk">The repository-relative paths of the project files below <c>benchmark/</c>.</param>
	/// <param name="registered">The repository-relative paths of the projects of the solution.</param>
	/// <param name="exists">Tells whether a repository-relative file exists.</param>
	/// <returns>One line per violation.</returns>
	public static IReadOnlyList<string> Check(IReadOnlyCollection<string> onDisk, IReadOnlyCollection<string> registered, Func<string, bool> exists)
	{
		List<string> violations =
		[
			.. onDisk.Except(registered, StringComparer.Ordinal).Select(static path => $"on disk but not in the solution: {path}"),
			.. registered.Where(static path => path.StartsWith(ROOT, StringComparison.Ordinal))
				.Except(onDisk, StringComparer.Ordinal)
				.Select(static path => $"in the solution but not on disk: {path}"),
		];

		foreach (string path in onDisk)
		{
			if (!path.EndsWith(SUFFIX, StringComparison.Ordinal))
			{
				violations.Add($"name does not end .Benchmarks: {path}");
				continue;
			}

			string twin = $"test/{path[ROOT.Length..^SUFFIX.Length]}.Tests.csproj";
			if (!exists(twin))
			{
				violations.Add($"{path} mirrors no test project: {twin} does not exist");
			}
		}

		return violations;
	}
}

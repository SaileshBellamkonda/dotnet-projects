// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces <see cref="BenchmarkLayoutRules"/> on the repository.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class BenchmarkLayoutRuleTests
{
	/// <summary>
	/// Verifies the benchmark projects of the repository.
	/// </summary>
	[Fact]
	public void BenchmarkProjects_ShouldMirrorTheTestTreeAndBeInTheSolution()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<string> onDisk =
		[
			.. Directory.EnumerateFiles(Path.Combine(root, "benchmark"), "*.csproj", SearchOption.AllDirectories)
				.Where(file => !ProjectReferenceGraph.IsInExcludedDirectory(root, file))
				.Select(file => Path.GetRelativePath(root, file).Replace('\\', '/')),
		];
		List<string> registered =
		[
			.. XDocument.Load(Path.Combine(root, ProjectReferenceGraph.SOLUTION_FILE_NAME))
				.Descendants("Project")
				.Select(static element => element.Attribute("Path")!.Value.Replace('\\', '/')),
		];

		// Act
		IReadOnlyList<string> violations = BenchmarkLayoutRules.Check(onDisk, registered, path => File.Exists(Path.Combine(root, path)));

		// Assert
		Assert.NotEmpty(onDisk);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Benchmark projects out of layout", violations));
	}

	/// <summary>
	/// Control: a sound project passes, and each way of breaking the layout is reported.
	/// </summary>
	/// <param name="project">The project on disk.</param>
	/// <param name="registration">The project of the solution.</param>
	/// <param name="findings">The number of violations.</param>
	[Theory]
	[InlineData("benchmark/a/Lib.Benchmarks.csproj", "benchmark/a/Lib.Benchmarks.csproj", 0)]
	[InlineData("benchmark/a/Lib.Benchmarks.csproj", "src/a/Lib.csproj", 1)]
	[InlineData("benchmark/a/Other.Benchmarks.csproj", "benchmark/a/Other.Benchmarks.csproj", 1)]
	[InlineData("benchmark/a/Lib.Perf.csproj", "benchmark/a/Lib.Perf.csproj", 1)]
	[InlineData("benchmark/a/Lib.Benchmarks.csproj", "benchmark/a/Gone.Benchmarks.csproj", 2)]
	public void Check_ShouldReportEachBreach(string project, string registration, int findings)
	{
		// Act
		IReadOnlyList<string> violations = BenchmarkLayoutRules.Check([project], [registration], static path => path == "test/a/Lib.Tests.csproj");

		// Assert
		Assert.Equal(findings, violations.Count);
	}
}

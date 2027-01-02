// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Diagnostics;

namespace GoldBull.AgentDotNet.Execution.Testing;

/// <summary>
/// Represents which affected tests to select and how to run them.
/// </summary>
public sealed record AffectedTestRequest
{
	/// <summary>Gets the folder to start from; its git work tree is the workspace.</summary>
	/// <value>The folder path.</value>
	public required string Directory { get; init; }

	/// <summary>Gets the solution, solution filter or project.</summary>
	/// <value>A path, relative to <see cref="Directory"/> or full, or <see langword="null"/> to take the only solution of the folder or of a folder above it.</value>
	public string? SolutionPath { get; init; }

	/// <summary>Gets the commit, branch or tag to compare with.</summary>
	/// <value>The ref, or <see langword="null"/> for the uncommitted changes only.</value>
	public string? BaseRef { get; init; }

	/// <summary>Gets the command prefix, the parallelism cap, the configuration and the excluded and irrelevant parts.</summary>
	/// <value>The settings.</value>
	public ExecutionSettings Settings { get; init; } = new();

	/// <summary>Gets the size caps of the build errors.</summary>
	/// <value>The caps.</value>
	public AggregationLimits Limits { get; init; } = new();

	/// <summary>Gets a value indicating whether the tests are only selected, not built or run.</summary>
	/// <value><see langword="true"/> to list the selection; the solution is restored for it all the same.</value>
	public bool ListOnly { get; init; }

	/// <summary>Gets a value indicating whether a current coverage map leaves out the test classes it proves unrelated.</summary>
	/// <value><see langword="true"/> by default; without a map the whole project runs either way.</value>
	public bool UseCoverageMap { get; init; } = true;

	/// <summary>Gets the folder of the logs and test results.</summary>
	/// <value>The folder path, or <see langword="null"/> for a folder of the user's application data.</value>
	public string? StateFolder { get; init; }

	/// <summary>Gets the only test project to run, instead of the affected ones.</summary>
	/// <value>The name without extension or the path of a test project of the solution, or <see langword="null"/>.</value>
	public string? ProjectName { get; init; }

	/// <summary>Gets the only test class to run of <see cref="ProjectName"/>; it needs xUnit v3.</summary>
	/// <value>The class with its namespace, such as <c>Namespace.Class</c>, or <see langword="null"/> to run all.</value>
	public string? TestClass { get; init; }

	/// <summary>Gets whether no further project is started after one with a failed test.</summary>
	/// <value><see langword="false"/> by default. Projects that already run are finished.</value>
	public bool StopAtFirstFailure { get; init; }

	/// <summary>Gets the projects that are not run now.</summary>
	/// <value>Names of test projects without extension. A run with such a project is never clean.</value>
	public IReadOnlyList<string> DeferredProjects { get; init; } = [];

	/// <summary>Gets the time above which a project is not run now, judged by how long its last run took.</summary>
	/// <value>The time, or <see langword="null"/> to defer none. A run with a deferred project is never clean.</value>
	public TimeSpan? DeferSlowerThan { get; init; }

	/// <summary>Gets what is told the result of each project as soon as its run ends.</summary>
	/// <value>The receiver, called for one result at a time, or <see langword="null"/>.</value>
	public Action<TestProjectResult>? Progress { get; init; }
}

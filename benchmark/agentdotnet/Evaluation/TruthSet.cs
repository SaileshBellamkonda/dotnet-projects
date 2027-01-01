// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// One test of one project.
/// </summary>
/// <param name="Project">The project path relative to the repository.</param>
/// <param name="Name">The display name of the test.</param>
internal sealed record TestId(string Project, string Name);

/// <summary>
/// What a test run of a solution filter found.
/// </summary>
internal sealed record RunResult
{
	/// <summary>
	/// Gets the tests that failed.
	/// </summary>
	/// <value>The failed tests.</value>
	public required IReadOnlyList<TestId> FailedTests { get; init; }

	/// <summary>
	/// Gets the projects that failed without naming a test, such as by not building.
	/// </summary>
	/// <value>Project paths.</value>
	public required IReadOnlyList<string> BrokenProjects { get; init; }

	/// <summary>
	/// Gets the projects whose run says nothing: no test ran.
	/// </summary>
	/// <value>Project paths.</value>
	public required IReadOnlyList<string> NotRunProjects { get; init; }

	/// <summary>
	/// Gets the tests that were skipped.
	/// </summary>
	/// <value>The skipped tests.</value>
	public required IReadOnlyList<TestId> SkippedTests { get; init; }
}

/// <summary>
/// What one fault broke.
/// </summary>
internal sealed record FaultResult
{
	/// <summary>
	/// Gets the fault id.
	/// </summary>
	/// <value>The id of the fault.</value>
	public required string Id { get; init; }

	/// <summary>
	/// Gets the changed file.
	/// </summary>
	/// <value>The path relative to the repository.</value>
	public required string File { get; init; }

	/// <summary>
	/// Gets what the fault broke, without what was broken before it.
	/// </summary>
	/// <value>The run with the failures of the baseline taken out.</value>
	public required RunResult Result { get; init; }
}

/// <summary>
/// For each fault, the tests a full run fails.
/// </summary>
internal sealed record TruthSet
{
	/// <summary>
	/// Gets the commit the faults were applied to.
	/// </summary>
	/// <value>The commit hash.</value>
	public required string Commit { get; init; }

	/// <summary>
	/// Gets the solution filter that was run.
	/// </summary>
	/// <value>The path relative to the repository.</value>
	public required string Solution { get; init; }

	/// <summary>
	/// Gets the test tiers that were filtered out and so not run.
	/// </summary>
	/// <value>Trait filters such as <c>Category=ContainerLab</c>.</value>
	public required IReadOnlyList<string> ExcludedTraits { get; init; }

	/// <summary>
	/// Gets the run without any fault.
	/// </summary>
	/// <value>What was broken already.</value>
	public required RunResult Baseline { get; init; }

	/// <summary>
	/// Gets the result of each fault.
	/// </summary>
	/// <value>The faults that have been run so far.</value>
	public required IReadOnlyList<FaultResult> Faults { get; init; }
}

/// <summary>
/// What a selection of test projects would have missed for one fault.
/// </summary>
internal sealed record SelectionReport
{
	/// <summary>
	/// Gets the fault id.
	/// </summary>
	/// <value>The id of the fault.</value>
	public required string Fault { get; init; }

	/// <summary>
	/// Gets the failing tests whose project was not selected.
	/// </summary>
	/// <value>The missed tests.</value>
	public required IReadOnlyList<TestId> MissedTests { get; init; }

	/// <summary>
	/// Gets the broken projects that were not selected.
	/// </summary>
	/// <value>Project paths.</value>
	public required IReadOnlyList<string> MissedBrokenProjects { get; init; }

	/// <summary>
	/// Gets the projects not selected about which the truth set says nothing.
	/// </summary>
	/// <value>Project paths.</value>
	public required IReadOnlyList<string> UnknownProjects { get; init; }
}

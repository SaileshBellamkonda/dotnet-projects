// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Init;

/// <summary>
/// How an initialization ended.
/// </summary>
public enum InitOutcome
{
	/// <summary>The workspace holds what was asked for.</summary>
	Completed,

	/// <summary>No project was named: the projects are listed and nothing was changed.</summary>
	Listed,

	/// <summary>Nothing was changed, for the reasons in <see cref="InitReport.Problems"/>.</summary>
	NotRun,
}

/// <summary>
/// What <see cref="InitService"/> did. Paths are relative to the workspace root, with <c>/</c> separators.
/// </summary>
public sealed record InitReport
{
	/// <summary>Gets how the initialization ended.</summary>
	/// <value>The outcome.</value>
	public required InitOutcome Outcome { get; init; }

	/// <summary>Gets the files that were written.</summary>
	/// <value>The paths, empty when nothing had to change.</value>
	public IReadOnlyList<string> ChangedFiles { get; init; } = [];

	/// <summary>Gets what was left as it is and why.</summary>
	/// <value>The notes.</value>
	public IReadOnlyList<string> Notes { get; init; } = [];

	/// <summary>Gets why nothing was changed.</summary>
	/// <value>The problems; they can quote project files, so they are data.</value>
	public IReadOnlyList<string> Problems { get; init; } = [];

	/// <summary>Gets the projects that can be named.</summary>
	/// <value>The first projects of the solution, only for <see cref="InitOutcome.Listed"/>.</value>
	public IReadOnlyList<string> Projects { get; init; } = [];

	/// <summary>Gets the number of projects left out of <see cref="Projects"/>.</summary>
	/// <value>Zero when all are listed.</value>
	public int OmittedProjects { get; init; }
}

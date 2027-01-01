// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Check;
using GoldBull.AgentDotNet.Selection;

namespace GoldBull.AgentDotNet.Execution.Testing;

/// <summary>
/// Represents the selected test projects and what their run gave.
/// </summary>
public sealed record AffectedTestReport
{
	/// <summary>Gets the outcome; of a listing it says whether the selection could be made.</summary>
	/// <value>The outcome.</value>
	public required CheckOutcome Outcome { get; init; }

	/// <summary>Gets what was left out, or why nothing was run.</summary>
	/// <value>The explanation, or <see langword="null"/>.</value>
	public string? Detail { get; init; }

	/// <summary>Gets the root folder of the workspace.</summary>
	/// <value>The full path, or <see langword="null"/> when no workspace was found.</value>
	public string? WorkspaceRoot { get; init; }

	/// <summary>Gets the number of changed files.</summary>
	/// <value>The count.</value>
	public int ChangedFiles { get; init; }

	/// <summary>Gets why every test project was selected.</summary>
	/// <value>The explanation, or <see langword="null"/> when the selection was not widened.</value>
	public string? SelectedAllReason { get; init; }

	/// <summary>Gets the selected test projects with the reason of each.</summary>
	/// <value>The projects.</value>
	public IReadOnlyList<SelectedProject> Selected { get; init; } = [];

	/// <summary>Gets the runs of the selected projects.</summary>
	/// <value>The results; empty for a listing and when nothing was run.</value>
	public IReadOnlyList<TestProjectResult> Results { get; init; } = [];

	/// <summary>Gets the errors of a build that failed before the tests.</summary>
	/// <value>The report, or <see langword="null"/> when the build did not fail.</value>
	public CheckReport? Build { get; init; }
}

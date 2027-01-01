// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Testing;

namespace GoldBull.AgentDotNet.Execution.Verify;

/// <summary>
/// Represents what the verification of one test project established.
/// </summary>
public sealed record VerifyProjectResult
{
	/// <summary>Gets the project.</summary>
	/// <value>The project file path.</value>
	public required string Project { get; init; }

	/// <summary>Gets the outcome of the tests and the concurrency reports together.</summary>
	/// <value>The outcome; an incomplete exploration is never clean.</value>
	public required CheckOutcome Outcome { get; init; }

	/// <summary>Gets what stands behind the outcome.</summary>
	/// <value>The label.</value>
	public required VerifyEvidence Evidence { get; init; }

	/// <summary>Gets what to know about the outcome.</summary>
	/// <value>The explanation, or <see langword="null"/>.</value>
	public string? Detail { get; init; }

	/// <summary>Gets the number of passed tests.</summary>
	/// <value>The count, or <see langword="null"/> when no report gave it.</value>
	public int? Passed { get; init; }

	/// <summary>Gets the number of failed tests.</summary>
	/// <value>The count, or <see langword="null"/> when no report gave it.</value>
	public int? Failed { get; init; }

	/// <summary>Gets the number of skipped tests.</summary>
	/// <value>The count, or <see langword="null"/> when no report gave it.</value>
	public int? Skipped { get; init; }

	/// <summary>Gets the first failed tests.</summary>
	/// <value>The failures.</value>
	public IReadOnlyList<TestFailure> Failures { get; init; } = [];

	/// <summary>Gets the number of failures that <see cref="Failures"/> leaves out.</summary>
	/// <value>The count.</value>
	public int OmittedFailures { get; init; }

	/// <summary>Gets the failures that are CsCheck properties, with their replay.</summary>
	/// <value>The property failures among <see cref="Failures"/>.</value>
	public IReadOnlyList<CsCheckFailure> Properties { get; init; } = [];

	/// <summary>Gets the concurrency reports, the failed ones first.</summary>
	/// <value>The first reports.</value>
	public IReadOnlyList<CoyoteResult> Concurrency { get; init; } = [];

	/// <summary>Gets the number of reports that <see cref="Concurrency"/> leaves out.</summary>
	/// <value>The count.</value>
	public int OmittedConcurrency { get; init; }

	/// <summary>Gets the log of the run.</summary>
	/// <value>The file path, or <see langword="null"/> when the run never started.</value>
	public string? LogPath { get; init; }
}

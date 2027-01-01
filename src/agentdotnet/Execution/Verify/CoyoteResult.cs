// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Verify;

/// <summary>
/// Represents the report of one systematic concurrency test.
/// </summary>
/// <param name="Verdict">What the report establishes.</param>
/// <param name="Detail">The verdict in words, with what to know about the replay. It can hold text of the code under test.</param>
public sealed record CoyoteResult(CoyoteVerdict Verdict, string Detail)
{
	/// <summary>
	/// Gets the name of the test.
	/// </summary>
	/// <value>The name, or <see langword="null"/> when the report cannot be read.</value>
	public string? Test { get; init; }

	/// <summary>
	/// Gets the report file.
	/// </summary>
	/// <value>The path that was read.</value>
	public required string ReportPath { get; init; }

	/// <summary>
	/// Gets the trace of the failure.
	/// </summary>
	/// <value>The resolved path of a file inside the workspace, or <see langword="null"/> when there is none.</value>
	public string? TracePath { get; init; }

	/// <summary>
	/// Gets the number of schedules that were run.
	/// </summary>
	/// <value>The number, or <see langword="null"/> when the report cannot be read.</value>
	public int? Iterations { get; init; }

	/// <summary>
	/// Gets the seed of the schedule generator.
	/// </summary>
	/// <value>The seed, or <see langword="null"/> when the report cannot be read.</value>
	public uint? Seed { get; init; }

	/// <summary>
	/// Gets why the run is incomplete.
	/// </summary>
	/// <value>The reasons; may be empty.</value>
	public IReadOnlyList<string> Reasons { get; init; } = [];

	/// <summary>
	/// Gets the commands that replay the failure.
	/// </summary>
	/// <value>The commands, or <see langword="null"/> when the test did not fail or replay is unavailable.</value>
	public ReplayCommand? Replay { get; init; }

	/// <summary>
	/// Gets what stands behind the result.
	/// </summary>
	/// <value><see cref="VerifyEvidence.Tested"/> for a pass or a failure, otherwise <see cref="VerifyEvidence.Unverified"/>.</value>
	public VerifyEvidence Evidence => Verdict is CoyoteVerdict.Passed or CoyoteVerdict.Failed ? VerifyEvidence.Tested : VerifyEvidence.Unverified;
}

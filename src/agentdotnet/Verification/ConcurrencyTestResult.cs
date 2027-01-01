// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Verification;

/// <summary>
/// The outcome of a systematic concurrency test.
/// </summary>
public sealed record ConcurrencyTestResult
{
	/// <summary>
	/// Gets the full name of the test.
	/// </summary>
	/// <value>The name.</value>
	public required string TestName { get; init; }

	/// <summary>
	/// Gets what the run established.
	/// </summary>
	/// <value>The verdict; only <see cref="ConcurrencyVerdict.Passed"/> is a pass.</value>
	public required ConcurrencyVerdict Verdict { get; init; }

	/// <summary>
	/// Gets the number of schedules that were run.
	/// </summary>
	/// <value>The number of schedules.</value>
	public required int Iterations { get; init; }

	/// <summary>
	/// Gets the seed of the schedule generator.
	/// </summary>
	/// <value>The seed.</value>
	public required uint Seed { get; init; }

	/// <summary>
	/// Gets a value indicating whether a trace was replayed instead of exploring.
	/// </summary>
	/// <value><see langword="true"/> for a replay.</value>
	public required bool Replayed { get; init; }

	/// <summary>
	/// Gets the trace file that replays the failure.
	/// </summary>
	/// <value>The full path, or <see langword="null"/> when there is no trace.</value>
	public string? TracePath { get; init; }

	/// <summary>
	/// Gets the JSON report of this run.
	/// </summary>
	/// <value>The full path, or <see langword="null"/> when no report folder is set.</value>
	public string? ReportPath { get; init; }

	/// <summary>
	/// Gets why the run is incomplete.
	/// </summary>
	/// <value>The reasons as Coyote names them, and <c>ReplayOnly</c> for a replay that found no bug; may be empty.</value>
	public IReadOnlyList<string> Reasons { get; init; } = [];

	/// <summary>
	/// Gets the bugs that were found.
	/// </summary>
	/// <value>The descriptions; they are data of the code under test. Empty unless the verdict is failed.</value>
	public IReadOnlyList<string> Bugs { get; init; } = [];
}

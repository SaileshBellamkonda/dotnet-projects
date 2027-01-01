// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Verification;

/// <summary>
/// Settings of a systematic concurrency test.
/// </summary>
public sealed record ConcurrencyTestOptions
{
	/// <summary>
	/// Gets the number of schedules to run. The run stops at the first bug.
	/// </summary>
	/// <value>The number of schedules; 1000 by default.</value>
	public uint Iterations { get; init; } = 1000;

	/// <summary>
	/// Gets the seed of the schedule generator.
	/// </summary>
	/// <value>The seed, or <see langword="null"/>, the default, for a new random seed on each run.</value>
	public uint? Seed { get; init; }

	/// <summary>
	/// Gets the bound on the scheduling steps of one unfair schedule; a fair schedule may take ten times as many.
	/// A schedule that reaches the bound is cut off and makes the run incomplete.
	/// </summary>
	/// <value>The bound, or <see langword="null"/>, the default, for the bound of Coyote.</value>
	public uint? MaxSchedulingSteps { get; init; }

	/// <summary>
	/// Gets the full name of the test, as the test runner filters by it.
	/// </summary>
	/// <value>
	/// The name, or <see langword="null"/>, the default, for a name read from the scenario: the enclosing method of a
	/// lambda, otherwise the scenario method itself. Set it when the scenario is not a lambda written in the test method.
	/// </value>
	public string? TestName { get; init; }

	/// <summary>
	/// Gets the folder that receives the JSON report and the trace of a failure.
	/// </summary>
	/// <value>
	/// The folder, or <see langword="null"/>, the default, for the folder named by <c>AGENTDOTNET_REPORT_DIR</c>.
	/// Without either, no report is written and a trace goes below the folder of the test assembly.
	/// </value>
	public string? ReportDirectory { get; init; }

	/// <summary>
	/// Gets the trace file to replay instead of exploring.
	/// </summary>
	/// <value>
	/// The file, or <see langword="null"/>, the default, for the file named by <c>AGENTDOTNET_REPLAY_TRACE</c>, which is
	/// replayed only by the test and scenario that wrote it.
	/// </value>
	public string? ReplayTracePath { get; init; }
}

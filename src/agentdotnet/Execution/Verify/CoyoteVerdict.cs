// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Verify;

/// <summary>
/// States what the report of a systematic concurrency test establishes.
/// </summary>
public enum CoyoteVerdict
{
	/// <summary>
	/// The report cannot be read or understood, so nothing is established.
	/// </summary>
	Unknown = 0,

	/// <summary>
	/// No bug was found, but the scenario was not fully controlled or not fully run. This is not a pass.
	/// </summary>
	Incomplete = 1,

	/// <summary>
	/// No bug was found in the schedules that were run. They were tested; nothing is proven.
	/// </summary>
	Passed = 2,

	/// <summary>
	/// A schedule produced a bug.
	/// </summary>
	Failed = 3,
}

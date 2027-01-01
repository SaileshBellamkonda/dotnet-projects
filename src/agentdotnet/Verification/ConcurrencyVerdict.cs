// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Verification;

/// <summary>
/// States what a systematic concurrency test established.
/// </summary>
public enum ConcurrencyVerdict
{
	/// <summary>
	/// No bug was found, but the scenario was not fully controlled or not fully run, so nothing is established. This is not a pass.
	/// </summary>
	Incomplete = 0,

	/// <summary>
	/// No bug was found in the schedules that were run, and Coyote reported no gap in its control of them. It is not a proof.
	/// </summary>
	Passed = 1,

	/// <summary>
	/// A schedule produced a bug.
	/// </summary>
	Failed = 2,
}

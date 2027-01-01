// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Verify;

/// <summary>
/// Says what stands behind a verification result. No result is a proof.
/// </summary>
public enum VerifyEvidence
{
	/// <summary>Nothing conclusive was run.</summary>
	Unverified,

	/// <summary>Tests ran to a conclusion, which holds for the inputs and schedules that were tried.</summary>
	Tested,
}

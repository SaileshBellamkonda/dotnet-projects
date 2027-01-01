// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Diagnostics;

/// <summary>
/// Specifies what a check established.
/// </summary>
public enum CheckOutcome
{
	/// <summary>The diagnostics are complete and current, and hold no finding.</summary>
	Clean,

	/// <summary>There is at least one warning or error.</summary>
	Findings,

	/// <summary>The diagnostics are missing or stale, so nothing can be said.</summary>
	Unknown,

	/// <summary>The build or test could not run.</summary>
	NotRun,
}

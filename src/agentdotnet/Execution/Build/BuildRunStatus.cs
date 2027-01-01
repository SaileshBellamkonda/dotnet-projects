// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Build;

/// <summary>
/// Specifies how a build ended.
/// </summary>
public enum BuildRunStatus
{
	/// <summary>The build succeeded.</summary>
	Succeeded,

	/// <summary>The build ran and failed.</summary>
	Failed,

	/// <summary>The build did not run, so it says nothing about the code.</summary>
	CouldNotRun,
}

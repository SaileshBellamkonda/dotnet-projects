// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// What a run does next about a deadline.
/// </summary>
public enum DeadlineActionV1
{
	/// <summary>Wait until the next wake time.</summary>
	Wait,

	/// <summary>Remind the person who acknowledged.</summary>
	Remind,

	/// <summary>Reopen the alert and escalate again.</summary>
	Restart,

	/// <summary>There is no deadline to watch, so the run ends.</summary>
	Stop,

	/// <summary>The alert holds another run number than the one that asked.</summary>
	Superseded
}

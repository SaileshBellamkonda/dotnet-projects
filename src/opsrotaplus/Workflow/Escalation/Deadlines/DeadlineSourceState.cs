// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Escalation.Deadlines;

/// <summary>
/// How asking the deadline source about the ticket of an alert went.
/// </summary>
internal enum DeadlineSourceState
{
	/// <summary>The host registered no source, or the alert has no ticket reference.</summary>
	NotAsked,

	/// <summary>The source found the ticket.</summary>
	Found,

	/// <summary>The source answered that there is no such ticket.</summary>
	NoSuchTicket,

	/// <summary>The source threw or did not answer in time.</summary>
	Unavailable
}

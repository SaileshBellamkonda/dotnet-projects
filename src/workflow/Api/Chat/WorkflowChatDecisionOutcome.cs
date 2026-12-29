// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Chat;

/// <summary>What became of a decision made in a chat service. Only <see cref="Accepted"/> changes the approval.</summary>
internal enum WorkflowChatDecisionOutcome
{
	/// <summary>The user may not decide this approval, or there is no such approval for them.</summary>
	Refused,

	/// <summary>The chat user is not linked to a signed-in user.</summary>
	NotLinked,

	/// <summary>A Deny came without a reason.</summary>
	ReasonRequired,

	/// <summary>The approval was already decided or closed.</summary>
	AlreadyDecided,

	/// <summary>The approval has expired.</summary>
	Expired,

	/// <summary>The decision was taken and is queued to the workflow.</summary>
	Accepted,
}

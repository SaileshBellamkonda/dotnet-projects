// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// The ids of the parts of a Slack approval card that a click sends back: what the card is built with and what the callback
/// reads.
/// </summary>
/// <remarks>Cards that are already posted keep sending them, so a change leaves those cards without effect.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class WorkflowSlackCardIds
{
	/// <summary>The <c>block_id</c> of the reason input.</summary>
	public const string REASON_BLOCK = "goldbull_reason";

	/// <summary>The <c>action_id</c> of the reason input.</summary>
	public const string REASON_ACTION = "goldbull_reason_text";

	/// <summary>The <c>block_id</c> of the two buttons.</summary>
	public const string DECISION_BLOCK = "goldbull_decision";

	/// <summary>The <c>action_id</c> of the Approve button.</summary>
	public const string APPROVE_ACTION = "goldbull_approve";

	/// <summary>The <c>action_id</c> of the Deny button.</summary>
	public const string DENY_ACTION = "goldbull_deny";
}

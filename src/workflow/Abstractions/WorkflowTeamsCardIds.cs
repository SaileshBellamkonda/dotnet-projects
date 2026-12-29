// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// The names of the parts of a Teams approval card that an action sends back: what the card is built with and what the
/// callback reads.
/// </summary>
/// <remarks>Cards that are already posted keep sending them, so a change leaves those cards without effect.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class WorkflowTeamsCardIds
{
	/// <summary>The id of the reason input, under which its text arrives beside the data of the action.</summary>
	public const string REASON_INPUT = "goldbull_reason";

	/// <summary>The property of the data of an action that holds the card value, the only one the card sets.</summary>
	public const string VALUE_PROPERTY = "goldbull";

	/// <summary>The verb of the Approve action.</summary>
	public const string APPROVE_VERB = "goldbull_approve";

	/// <summary>The verb of the Deny action.</summary>
	public const string DENY_VERB = "goldbull_deny";
}

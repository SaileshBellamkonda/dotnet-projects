// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Api.Chat;

/// <summary>A click on a button of an approval card, as the value of an <c>adaptiveCard/action</c> invoke tells it.</summary>
/// <param name="Card">The value of the button.</param>
/// <param name="Reason">What was typed into the reason input, or <see langword="null"/> for nothing.</param>
internal sealed record TeamsChatClick(WorkflowChatCardValue Card, string? Reason)
{
	/// <summary>Reads the click the value of an invoke holds.</summary>
	/// <param name="value">The <c>value</c> of the activity.</param>
	/// <returns>
	/// The click, or <see langword="null"/> for anything else: a card that refreshes itself, an action that is no button of
	/// an approval card, or a button whose value is no card value or decides another thing than the button.
	/// </returns>
	/// <remarks>The data of the action holds what the card set and, beside it, what was typed into the card.</remarks>
	public static TeamsChatClick? Read(JsonElement? value)
	{
		// No card of this API refreshes itself, so only a person's click decides.
		if (TeamsChatActivity.Member(value, "trigger") is not null && TeamsChatActivity.Text(value, "trigger") is not "manual")
		{
			return null;
		}

		JsonElement? action = TeamsChatActivity.Member(value, "action");
		ApprovalDecision? button = TeamsChatActivity.Text(action, "verb") switch
		{
			WorkflowTeamsCardIds.APPROVE_VERB => ApprovalDecision.Approve,
			WorkflowTeamsCardIds.DENY_VERB => ApprovalDecision.Deny,
			_ => null,
		};
		JsonElement? data = TeamsChatActivity.Member(action, "data");
		if (button is null
			|| TeamsChatActivity.Text(action, "type") is not "Action.Execute"
			|| !WorkflowChatCardValue.TryParse(TeamsChatActivity.Text(data, WorkflowTeamsCardIds.VALUE_PROPERTY), out WorkflowChatCardValue? card)
			|| card.Decision != button)
		{
			return null;
		}

		if (TeamsChatActivity.Member(data, WorkflowTeamsCardIds.REASON_INPUT) is { ValueKind: not JsonValueKind.String })
		{
			return null;
		}

		// An input that was left empty is sent as an empty string.
		string? reason = TeamsChatActivity.Text(data, WorkflowTeamsCardIds.REASON_INPUT);
		return new TeamsChatClick(card, string.IsNullOrWhiteSpace(reason) ? null : reason);
	}
}

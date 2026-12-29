// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Api.Chat;

/// <summary>Builds what is said back to a click.</summary>
/// <remarks>
/// Every text is fixed: nothing of a workflow, an approval or a payload is written into one. A card that is replaced keeps
/// the blocks Slack sent back, without the reason input and the buttons.
/// </remarks>
internal static class SlackChatAnswer
{
	// Slack takes 50 blocks in a message, and one is added
	private const int MAX_KEPT_BLOCKS = 49;

	/// <summary>Builds the answer to a decision.</summary>
	/// <param name="decision">What became of it.</param>
	/// <param name="click">The click.</param>
	/// <returns>A message that replaces the card when the approval needs no decision any more, and a private one otherwise.</returns>
	public static JsonObject For(WorkflowChatDecision decision, SlackChatClick click)
		=> decision.Outcome switch
		{
			WorkflowChatDecisionOutcome.Accepted => Replace(click, click.Card.Decision == ApprovalDecision.Approve
				? "Approved from Slack. The workflow takes the decision on its next step."
				: "Denied from Slack. The workflow takes the decision on its next step."),
			WorkflowChatDecisionOutcome.AlreadyDecided => Replace(click, decision.Approval?.Status switch
			{
				WorkflowApprovalStatus.Approved => "This approval was already approved.",
				WorkflowApprovalStatus.Denied => "This approval was already denied.",
				_ => "This approval no longer waits for a decision.",
			}),
			WorkflowChatDecisionOutcome.Expired => Replace(click, "This approval has expired."),
			WorkflowChatDecisionOutcome.ReasonRequired => Private("To deny, write a reason on the card and press Deny again."),
			WorkflowChatDecisionOutcome.NotLinked => Private("Your Slack account is not linked to a user of this application, so nothing was decided."),
			_ => Private("You cannot decide this approval. Nothing was decided."),
		};

	/// <summary>Builds the answer to a click that could not be worked on.</summary>
	/// <returns>A private message.</returns>
	public static JsonObject Failed()
		=> Private("Something went wrong. Press the button again to see where the approval stands.");

	private static JsonObject Private(string text)
		=> new() { ["response_type"] = "ephemeral", ["replace_original"] = false, ["text"] = text };

	private static JsonObject Replace(SlackChatClick click, string text)
	{
		JsonArray blocks = [];
		if (click.Blocks is { } shown)
		{
			foreach (JsonElement block in shown.EnumerateArray())
			{
				if (blocks.Count < MAX_KEPT_BLOCKS && block.ValueKind == JsonValueKind.Object
					&& !(block.TryGetProperty("type", out JsonElement type) && type.ValueKind == JsonValueKind.String && type.GetString() is "actions" or "input"))
				{
					blocks.Add((JsonNode?)JsonObject.Create(block));
				}
			}
		}

		blocks.Add((JsonNode)new JsonObject { ["type"] = "section", ["text"] = new JsonObject { ["type"] = "plain_text", ["text"] = text } });
		return new() { ["replace_original"] = true, ["text"] = text, ["blocks"] = blocks };
	}
}

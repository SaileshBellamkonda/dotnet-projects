// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace GoldBull.Workflow.Api.Chat;

/// <summary>Builds what an <c>adaptiveCard/action</c> invoke is answered with.</summary>
/// <remarks>
/// <para>
/// The answer has the shape of Microsoft's "Universal Action Model": the HTTP status is <c>200</c> and the body says in
/// <c>statusCode</c>, <c>type</c> and <c>value</c> what became of the action. A card replaces the clicked one for the user
/// who clicked; a message leaves it as it is.
/// </para>
/// <para>Every text is fixed: nothing of a workflow, an approval or a payload is written into one.</para>
/// </remarks>
internal static class TeamsChatAnswer
{
	private const string CARD = "application/vnd.microsoft.card.adaptive";
	private const string MESSAGE = "application/vnd.microsoft.activity.message";
	private const string ERROR = "application/vnd.microsoft.error";

	/// <summary>Builds the answer to a decision.</summary>
	/// <param name="decision">What became of it.</param>
	/// <param name="click">The click.</param>
	/// <returns>A card without buttons when the approval needs no decision any more, and a message otherwise.</returns>
	public static IResult For(WorkflowChatDecision decision, TeamsChatClick click)
		=> decision.Outcome switch
		{
			WorkflowChatDecisionOutcome.Accepted => Replace(click.Card.Decision == ApprovalDecision.Approve
				? "Approved from Teams. The workflow takes the decision on its next step."
				: "Denied from Teams. The workflow takes the decision on its next step."),
			WorkflowChatDecisionOutcome.AlreadyDecided => Replace(decision.Approval?.Status switch
			{
				WorkflowApprovalStatus.Approved => "This approval was already approved.",
				WorkflowApprovalStatus.Denied => "This approval was already denied.",
				_ => "This approval no longer waits for a decision.",
			}),
			WorkflowChatDecisionOutcome.Expired => Replace("This approval has expired."),
			WorkflowChatDecisionOutcome.ReasonRequired => Say("To deny, write a reason on the card and press Deny again."),
			WorkflowChatDecisionOutcome.NotLinked => Say("Your Teams account is not linked to a user of this application, so nothing was decided."),
			_ => Say("You cannot decide this approval. Nothing was decided."),
		};

	/// <summary>Builds the answer to a click that could not be worked on.</summary>
	/// <returns>A message.</returns>
	public static IResult Failed()
		=> Say("Something went wrong. Press the button again to see where the approval stands.");

	/// <summary>Builds the answer to an action that is no button of an approval card.</summary>
	/// <returns>An error.</returns>
	public static IResult Unreadable()
		=> Answer(StatusCodes.Status400BadRequest, ERROR, new JsonObject
		{
			["code"] = "BadRequest",
			["message"] = "This action is not one of an approval card. Nothing was decided.",
		});

	private static ContentHttpResult Say(string text) => Answer(StatusCodes.Status200OK, MESSAGE, JsonValue.Create(text));

	private static ContentHttpResult Replace(string text)
		=> Answer(StatusCodes.Status200OK, CARD, new JsonObject
		{
			["$schema"] = "http://adaptivecards.io/schemas/adaptive-card.json",
			["type"] = "AdaptiveCard",
			["version"] = "1.4",
			["body"] = new JsonArray(new JsonObject { ["type"] = "TextBlock", ["text"] = text, ["wrap"] = true }),
		});

	private static ContentHttpResult Answer(int statusCode, string type, JsonNode value)
		=> TypedResults.Content(
			new JsonObject { ["statusCode"] = statusCode, ["type"] = type, ["value"] = value }.ToJsonString(),
			"application/json");
}

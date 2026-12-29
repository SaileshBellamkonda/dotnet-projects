// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>Builds the Adaptive Cards of an approval.</summary>
/// <remarks>
/// A card of a bot decides: its actions call the bot, which learns who clicked. A card of a webhook cannot tell who clicks, so it only opens the
/// approvals screen. Every text of a workflow or a user is shown as it is.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class TeamsApprovalCard
{
	/// <summary>The id of the reason input, under which its text arrives beside the data of the action.</summary>
	public const string REASON_INPUT = "goldbull_reason";

	/// <summary>The property of the data of an action that holds the card value, the only one the card sets.</summary>
	public const string VALUE_PROPERTY = "goldbull";

	/// <summary>The verb of the Approve action.</summary>
	public const string APPROVE_VERB = "goldbull_approve";

	/// <summary>The verb of the Deny action.</summary>
	public const string DENY_VERB = "goldbull_deny";

	private const string REQUESTED_HEADING = "Approval requested";

	private const int MAX_DESCRIPTION_LENGTH = 3000;

	// Of the group, and of who decided
	private const int MAX_NAME_LENGTH = 500;

	// What is shown of a reason, and what can be typed as one
	private const int MAX_REASON_LENGTH = 2000;

	/// <summary>Builds the card of a bot for an approval that waits for a decision.</summary>
	/// <param name="approval">The approval. Its texts are workflow data.</param>
	/// <param name="taskHub">The task hub of the approval, which the actions send back.</param>
	/// <returns>The card, with a reason input and the Approve and Deny actions.</returns>
	/// <exception cref="ArgumentException">Thrown when the task hub or the approval id is no name an action can carry.</exception>
	public static JsonObject Open(WorkflowApprovalRequest approval, string taskHub)
	{
		ArgumentNullException.ThrowIfNull(approval);
		ArgumentNullException.ThrowIfNull(taskHub);

		JsonArray actions = new(
			Decide("Approve", APPROVE_VERB, "positive", new(WorkflowChatCardValue.CURRENT_VERSION, taskHub, approval.ApprovalId, ApprovalDecision.Approve)),
			Decide("Deny", DENY_VERB, "destructive", new(WorkflowChatCardValue.CURRENT_VERSION, taskHub, approval.ApprovalId, ApprovalDecision.Deny)));

		JsonArray body = Asked(approval);
		body.Add((JsonNode)new JsonObject
		{
			["type"] = "Input.Text",
			["id"] = REASON_INPUT,
			["label"] = "Reason (required to deny)",
			["isMultiline"] = true,
			["maxLength"] = MAX_REASON_LENGTH,
			["spacing"] = TeamsTextCard.APART,
		});

		return TeamsTextCard.Card(body, actions);
	}

	/// <summary>Builds the card of a webhook for an approval that waits for a decision.</summary>
	/// <param name="approval">The approval. Its texts are workflow data.</param>
	/// <param name="taskHub">The task hub of the approval.</param>
	/// <param name="screen">The base address of the approvals screen.</param>
	/// <returns>The card, whose only action opens the approval on the screen.</returns>
	public static JsonObject Link(WorkflowApprovalRequest approval, string taskHub, Uri screen)
	{
		ArgumentNullException.ThrowIfNull(approval);
		ArgumentNullException.ThrowIfNull(taskHub);
		ArgumentNullException.ThrowIfNull(screen);

		string address = $"{screen.AbsoluteUri.TrimEnd('/')}/hubs/{Uri.EscapeDataString(taskHub)}/approvals/{Uri.EscapeDataString(approval.ApprovalId)}";
		JsonArray actions = new(new JsonObject { ["type"] = "Action.OpenUrl", ["title"] = "Open approval", ["url"] = address });

		return TeamsTextCard.Card(Asked(approval), actions);
	}

	/// <summary>Builds the card of a bot for an approval that no longer needs a decision.</summary>
	/// <param name="approval">The approval with what became of it. Its texts are workflow and user data.</param>
	/// <returns>The card, which has nothing to click or to fill in.</returns>
	public static JsonObject Closed(WorkflowApproval approval)
	{
		ArgumentNullException.ThrowIfNull(approval);

		string heading = approval.Status switch
		{
			WorkflowApprovalStatus.Approved => "Approval approved",
			WorkflowApprovalStatus.Denied => "Approval denied",
			WorkflowApprovalStatus.TimedOut => "Approval expired",
			_ => "Approval closed",
		};

		JsonArray body = Shown(heading, approval.Request);
		if (approval.CompletedAt is { } completedAt)
		{
			body.Add((JsonNode)TeamsTextCard.Block("Completed: " + Time(completedAt), TeamsTextCard.CLOSE));
		}

		if (!string.IsNullOrEmpty(approval.DecidedBy))
		{
			body.Add((JsonNode)TeamsTextCard.Block("Decided by: " + Data(approval.DecidedBy, MAX_NAME_LENGTH, singleLine: true), TeamsTextCard.CLOSE));
		}

		if (!string.IsNullOrEmpty(approval.Reason))
		{
			TeamsTextCard.AddLines(body, "Reason: " + Data(approval.Reason, MAX_REASON_LENGTH, singleLine: false), TeamsTextCard.APART);
		}

		return TeamsTextCard.Card(body);
	}

	// The heading, the description and the group, which both the open and the closed card show
	private static JsonArray Shown(string heading, WorkflowApprovalRequest approval)
	{
		JsonArray body = new(TeamsTextCard.Block(heading, TeamsTextCard.CLOSE, heading: true));
		TeamsTextCard.AddLines(body, Data(approval.Description, MAX_DESCRIPTION_LENGTH, singleLine: false), TeamsTextCard.APART);
		body.Add((JsonNode)TeamsTextCard.Block("Group: " + Data(approval.GroupName, MAX_NAME_LENGTH, singleLine: true), TeamsTextCard.APART));
		return body;
	}

	private static JsonArray Asked(WorkflowApprovalRequest approval)
	{
		JsonArray body = Shown(REQUESTED_HEADING, approval);
		body.Add((JsonNode)TeamsTextCard.Block("Expires: " + Time(approval.ExpiresAt), TeamsTextCard.CLOSE));
		return body;
	}

	private static string Data(string value, int maxLength, bool singleLine)
	{
		string shown = TeamsText.Plain(value, maxLength, singleLine);
		return string.IsNullOrWhiteSpace(shown) ? "(none)" : shown;
	}

	// The bot gets the inputs of the card in the same object as this data, so the value stays under one property
	private static JsonObject Decide(string title, string verb, string style, WorkflowChatCardValue value) => new()
	{
		["type"] = "Action.Execute",
		["title"] = title,
		["verb"] = verb,
		["style"] = style,
		["data"] = new JsonObject { [VALUE_PROPERTY] = value.Serialize() },
	};

	private static string Time(DateTime utc) => utc.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
}

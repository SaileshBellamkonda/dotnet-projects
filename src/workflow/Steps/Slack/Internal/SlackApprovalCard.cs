// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>Builds the message that shows an approval.</summary>
/// <remarks>
/// Every text of the card is a <c>plain_text</c> object, which Slack neither formats nor reads for mentions and links, and what comes from a
/// workflow or a user is escaped and cleaned besides. Only the card itself adds blocks, so no data can draw a button.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class SlackApprovalCard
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

	// The limits of Block Kit for the text of a section and of one of its fields, and for what a reader types
	private const int MAX_SECTION_LENGTH = 3000;

	private const int MAX_FIELD_LENGTH = 2000;

	private const int MAX_REASON_LENGTH = 3000;

	private const string REQUESTED_HEADING = "Approval requested";

	/// <summary>Builds the card of an approval that waits for a decision.</summary>
	/// <param name="approval">The approval. Its texts are workflow data.</param>
	/// <param name="taskHub">The task hub of the approval, which the buttons send back.</param>
	/// <returns>The card, with a reason input and the Approve and Deny buttons.</returns>
	/// <exception cref="ArgumentException">Thrown when the task hub or the approval id is no name a button can carry.</exception>
	public static SlackCard Open(WorkflowApprovalRequest approval, string taskHub)
	{
		ArgumentNullException.ThrowIfNull(approval);
		ArgumentNullException.ThrowIfNull(taskHub);

		JsonObject actions = new()
		{
			["type"] = "actions",
			["block_id"] = DECISION_BLOCK,
			["elements"] = new JsonArray(
				Button("Approve", APPROVE_ACTION, "primary", new(WorkflowChatCardValue.CURRENT_VERSION, taskHub, approval.ApprovalId, ApprovalDecision.Approve)),
				Button("Deny", DENY_ACTION, "danger", new(WorkflowChatCardValue.CURRENT_VERSION, taskHub, approval.ApprovalId, ApprovalDecision.Deny))),
		};

		return new SlackCard(REQUESTED_HEADING, new JsonArray(
			Header(REQUESTED_HEADING),
			Section(Data(string.Empty, approval.Description, MAX_SECTION_LENGTH, singleLine: false)),
			Fields(
				Data("Group: ", approval.GroupName, MAX_FIELD_LENGTH, singleLine: true),
				PlainText("Expires: " + Time(approval.ExpiresAt))),
			ReasonInput(),
			actions));
	}

	/// <summary>Builds the card of an approval that no longer needs a decision.</summary>
	/// <param name="approval">The approval with what became of it. Its texts are workflow and user data.</param>
	/// <returns>The card, which has nothing to click or to fill in.</returns>
	public static SlackCard Closed(WorkflowApproval approval)
	{
		ArgumentNullException.ThrowIfNull(approval);

		string heading = approval.Status switch
		{
			WorkflowApprovalStatus.Approved => "Approval approved",
			WorkflowApprovalStatus.Denied => "Approval denied",
			WorkflowApprovalStatus.TimedOut => "Approval expired",
			_ => "Approval closed",
		};

		List<JsonNode> fields = [Data("Group: ", approval.Request.GroupName, MAX_FIELD_LENGTH, singleLine: true)];
		if (approval.CompletedAt is { } completedAt)
		{
			fields.Add(PlainText("Completed: " + Time(completedAt)));
		}

		if (!string.IsNullOrEmpty(approval.DecidedBy))
		{
			fields.Add(Data("Decided by: ", approval.DecidedBy, MAX_FIELD_LENGTH, singleLine: true));
		}

		JsonArray blocks = new(
			Header(heading),
			Section(Data(string.Empty, approval.Request.Description, MAX_SECTION_LENGTH, singleLine: false)),
			Fields([.. fields]));
		if (!string.IsNullOrEmpty(approval.Reason))
		{
			blocks.Add((JsonNode)Section(Data("Reason: ", approval.Reason, MAX_SECTION_LENGTH, singleLine: false)));
		}

		return new SlackCard(heading, blocks);
	}

	// A label of the card with a text of a workflow or a user, which together stay within the limit
	private static JsonObject Data(string label, string value, int maxLength, bool singleLine)
	{
		string shown = SlackText.Plain(value, maxLength - label.Length, singleLine);

		// Slack refuses a text object without text
		return PlainText(label + (string.IsNullOrWhiteSpace(shown) ? "(none)" : shown));
	}

	private static JsonObject PlainText(string text) => new() { ["type"] = "plain_text", ["text"] = text };

	private static JsonObject Header(string text) => new() { ["type"] = "header", ["text"] = PlainText(text) };

	private static JsonObject Section(JsonObject text) => new() { ["type"] = "section", ["text"] = text };

	private static JsonObject Fields(params JsonNode[] fields) => new() { ["type"] = "section", ["fields"] = new JsonArray(fields) };

	private static JsonObject ReasonInput() => new()
	{
		["type"] = "input",
		["block_id"] = REASON_BLOCK,

		// Approve needs no reason, so the callback asks for it when a Deny comes without one
		["optional"] = true,
		["label"] = PlainText("Reason (required to deny)"),
		["element"] = new JsonObject
		{
			["type"] = "plain_text_input",
			["action_id"] = REASON_ACTION,
			["multiline"] = true,
			["max_length"] = MAX_REASON_LENGTH,
		},
	};

	private static JsonObject Button(string label, string action, string style, WorkflowChatCardValue value) => new()
	{
		["type"] = "button",
		["action_id"] = action,
		["text"] = PlainText(label),
		["style"] = style,
		["value"] = value.Serialize(),
	};

	private static string Time(DateTime utc) => utc.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
}

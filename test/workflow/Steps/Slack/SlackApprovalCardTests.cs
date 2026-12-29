// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Slack.Internal;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>
/// Covers the approval card: that its buttons carry the card value, and that no text of a workflow or a user can mention, link, format, add to the
/// card or reorder what an approver reads. The limits are those of the Block Kit reference: 3000 characters for the text of a section, 2000 for a
/// field of a section and 150 for a header.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SlackApprovalCardTests
{
	private const string TASK_HUB = "default";

	private const string APPROVAL_ID = "approval-42";

	private static readonly DateTime REQUESTED = new(2026, 3, 4, 9, 0, 0, DateTimeKind.Utc);

	[Fact]
	public void TheOpenCard_ShowsTheApprovalWithAReasonInputAndTwoButtons()
	{
		SlackCard card = SlackApprovalCard.Open(Request("Release version 3 to production"), TASK_HUB);

		Assert.Equal("Approval requested", card.Text);
		Assert.Equal(["header", "section", "section", "input", "actions"], card.Blocks.Select(static block => Value(block, "type")));
		Assert.Equal("Approval requested", Value(card.Blocks[0]!["text"], "text"));
		Assert.Equal("Release version 3 to production", Description(card));
		Assert.Equal(["Group: finance", "Expires: 2026-03-05 09:00 UTC"], Fields(card));

		JsonNode input = card.Blocks[3]!;
		Assert.Equal(WorkflowSlackCardIds.REASON_BLOCK, Value(input, "block_id"));
		Assert.Equal("plain_text_input", Value(input["element"], "type"));
		Assert.Equal(WorkflowSlackCardIds.REASON_ACTION, Value(input["element"], "action_id"));

		// Approve needs no reason, so Slack must not demand one before it sends the click.
		Assert.True(input["optional"]?.GetValue<bool>());
	}

	[Theory]
	[InlineData(0, WorkflowSlackCardIds.APPROVE_ACTION, "Approve", "primary", ApprovalDecision.Approve)]
	[InlineData(1, WorkflowSlackCardIds.DENY_ACTION, "Deny", "danger", ApprovalDecision.Deny)]
	public void EachButton_CarriesTheCardValue(int index, string action, string label, string style, ApprovalDecision decision)
	{
		SlackCard card = SlackApprovalCard.Open(Request("text"), TASK_HUB);

		JsonNode actions = card.Blocks[4]!;
		Assert.Equal(WorkflowSlackCardIds.DECISION_BLOCK, Value(actions, "block_id"));
		Assert.Equal(2, actions["elements"]!.AsArray().Count);
		JsonNode button = actions["elements"]![index]!;
		Assert.Equal("button", Value(button, "type"));
		Assert.Equal(action, Value(button, "action_id"));
		Assert.Equal(label, Value(button["text"], "text"));
		Assert.Equal(style, Value(button, "style"));
		Assert.True(WorkflowChatCardValue.TryParse(Value(button, "value"), out WorkflowChatCardValue? value));
		Assert.Equal(new WorkflowChatCardValue(WorkflowChatCardValue.CURRENT_VERSION, TASK_HUB, APPROVAL_ID, decision), value);
	}

	// The forms that Slack's formatting guide gives for mentions and links.
	[Theory]
	[InlineData("<!channel> <!here> <!everyone>", "&lt;!channel&gt; &lt;!here&gt; &lt;!everyone&gt;")]
	[InlineData("<@U012AB3CD> <#C123ABC456> <!subteam^SAZ94GDB8>", "&lt;@U012AB3CD&gt; &lt;#C123ABC456&gt; &lt;!subteam^SAZ94GDB8&gt;")]
	[InlineData("<https://example.com|Approve here>", "&lt;https://example.com|Approve here&gt;")]
	[InlineData("Fish & chips &lt;b&gt;", "Fish &amp; chips &amp;lt;b&amp;gt;")]
	public void MentionsAndLinks_AreEscaped(string description, string expected)
	{
		SlackCard card = SlackApprovalCard.Open(Request(description), TASK_HUB);

		Assert.Equal(expected, Description(card));
	}

	[Fact]
	public void EveryText_IsPlainTextAndHoldsNoMarkup()
	{
		const string HOSTILE = "<!channel> *bold* <https://example.com|here>";

		SlackCard open = SlackApprovalCard.Open(Request(HOSTILE, group: HOSTILE), TASK_HUB);
		SlackCard closed = SlackApprovalCard.Closed(Approval(WorkflowApprovalStatus.Denied, HOSTILE, decidedBy: HOSTILE, reason: HOSTILE, group: HOSTILE));

		foreach (SlackCard card in (SlackCard[])[open, closed])
		{
			foreach (JsonObject text in TextObjects(card.Blocks))
			{
				Assert.Equal("plain_text", Value(text, "type"));
				Assert.DoesNotContain('<', Value(text, "text"));
				Assert.DoesNotContain('>', Value(text, "text"));
			}

			Assert.DoesNotContain('<', card.Text);
		}
	}

	// A right-to-left override shows "exe.txt" for what reads "txt.exe"; an approver must see what is there.
	[Fact]
	public void ControlAndDirectionCharacters_AreTakenOut()
	{
		SlackCard card = SlackApprovalCard.Open(Request("a\u0000b\u0007c\u001b[1m\td\r\ne\u2028f\u202Egpj.exe\u202C\u2066g\u2069\u200Fh"), TASK_HUB);

		Assert.Equal("a b c [1m d\ne\nfgpj.exegh", Description(card));
	}

	// A field is one line, so that data cannot look like a further field.
	[Fact]
	public void AFieldOfSeveralLines_IsOneLine()
	{
		SlackCard card = SlackApprovalCard.Open(Request("text", group: "finance\r\nExpires: never"), TASK_HUB);

		Assert.Equal("Group: finance Expires: never", Fields(card)[0]);
	}

	[Fact]
	public void ADescriptionAtTheLimit_IsNotCut()
	{
		string description = new('a', 3000);

		Assert.Equal(description, Description(SlackApprovalCard.Open(Request(description), TASK_HUB)));
	}

	// The cut falls inside an entity or a surrogate pair, neither of which may be split.
	[Theory]
	[InlineData("a", "a")]
	[InlineData("&", "&amp;")]
	[InlineData("<", "&lt;")]
	[InlineData("\U0001F600", "\U0001F600")]
	public void ALongDescription_IsCutToTheLimitAndSaysSo(string character, string written)
	{
		ArgumentNullException.ThrowIfNull(written);
		string description = string.Concat(Enumerable.Repeat(character, 10_000));

		string shown = Description(SlackApprovalCard.Open(Request(description), TASK_HUB));

		Assert.InRange(shown.Length, 2990, 3000);
		Assert.EndsWith(" [cut]", shown, StringComparison.Ordinal);
		string kept = shown[..^" [cut]".Length];
		Assert.Equal(string.Concat(Enumerable.Repeat(written, kept.Length / written.Length)), kept);
	}

	[Fact]
	public void LongFieldsAndReasons_StayWithinTheirLimits()
	{
		string text = new('&', 10_000);

		SlackCard open = SlackApprovalCard.Open(Request(text, group: text), TASK_HUB);
		SlackCard closed = SlackApprovalCard.Closed(Approval(WorkflowApprovalStatus.Denied, text, decidedBy: text, reason: text, group: text));

		foreach (SlackCard card in (SlackCard[])[open, closed])
		{
			Assert.All(card.Blocks[2]!["fields"]!.AsArray(), static field => Assert.InRange(Value(field, "text").Length, 1, 2000));
			Assert.All(TextObjects(card.Blocks), static value => Assert.InRange(Value(value, "text").Length, 1, 3000));
		}
	}

	// Slack refuses a text object without text, and a refused card would be posted again and again.
	[Theory]
	[InlineData("")]
	[InlineData(" \u0000\u202E\r\n ")]
	public void DataWithNothingToShow_LeavesNoEmptyText(string data)
	{
		SlackCard card = SlackApprovalCard.Open(Request(data, group: data), TASK_HUB);

		Assert.Equal("(none)", Description(card));
		Assert.Equal("Group: (none)", Fields(card)[0]);
	}

	[Theory]
	[InlineData(WorkflowApprovalStatus.Approved, "Approval approved")]
	[InlineData(WorkflowApprovalStatus.Denied, "Approval denied")]
	[InlineData(WorkflowApprovalStatus.TimedOut, "Approval expired")]
	[InlineData(WorkflowApprovalStatus.Closed, "Approval closed")]
	public void TheClosedCard_SaysWhatBecameOfItAndHasNothingToClick(WorkflowApprovalStatus status, string heading)
	{
		SlackCard card = SlackApprovalCard.Closed(Approval(status, "Release version 3"));

		Assert.Equal(heading, card.Text);
		Assert.Equal(["header", "section", "section"], card.Blocks.Select(static block => Value(block, "type")));
		Assert.Equal(heading, Value(card.Blocks[0]!["text"], "text"));
		Assert.Equal("Release version 3", Description(card));
		Assert.Equal(["Group: finance", "Completed: 2026-03-04 10:30 UTC"], Fields(card));
	}

	[Fact]
	public void TheClosedCard_ShowsWhoDecidedAndWhy()
	{
		SlackCard card = SlackApprovalCard.Closed(Approval(WorkflowApprovalStatus.Denied, "text", decidedBy: "tenant/user", reason: "Not this week\nTry Monday"));

		Assert.Equal(["Group: finance", "Completed: 2026-03-04 10:30 UTC", "Decided by: tenant/user"], Fields(card));
		Assert.Equal("Reason: Not this week\nTry Monday", Value(card.Blocks[3]!["text"], "text"));
	}

	private static WorkflowApprovalRequest Request(string description, string group = "finance") => new()
	{
		ApprovalId = APPROVAL_ID,
		InstanceId = "release-7",
		ExecutionId = "execution-1",
		TaskScheduledId = 3,
		GroupName = group,
		Description = description,
		RequestedAt = REQUESTED,
		ExpiresAt = REQUESTED.AddDays(1),
	};

	private static WorkflowApproval Approval(
		WorkflowApprovalStatus status, string description, string? decidedBy = null, string? reason = null, string group = "finance") => new()
		{
			Request = Request(description, group),
			Status = status,
			DecidedBy = decidedBy,
			Reason = reason,
			CompletedAt = REQUESTED.AddMinutes(90),
		};

	private static string Value(JsonNode? node, string member) => node![member]!.GetValue<string>();

	private static string Description(SlackCard card) => Value(card.Blocks[1]!["text"], "text");

	private static string[] Fields(SlackCard card) => [.. card.Blocks[2]!["fields"]!.AsArray().Select(static field => Value(field, "text"))];

	// Every object that holds a "text" string, wherever it is in the blocks.
	private static IEnumerable<JsonObject> TextObjects(JsonNode? node) => node switch
	{
		JsonObject members => (members["text"] is JsonValue ? [members] : Enumerable.Empty<JsonObject>())
			.Concat(members.SelectMany(static member => TextObjects(member.Value))),
		JsonArray items => items.SelectMany(TextObjects),
		_ => [],
	};
}

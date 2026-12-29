// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Teams.Internal;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>
/// Covers the approval cards: that a bot card carries the card value in its actions, that a webhook card can only open the approvals screen, and
/// that no text of a workflow or a user can format, link, add to a card or reorder what an approver reads.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TeamsApprovalCardTests
{
	private const string TASK_HUB = "default";

	private const string APPROVAL_ID = "approval-42";

	private static readonly DateTime _requested = new(2026, 3, 4, 9, 0, 0, DateTimeKind.Utc);

	[Fact]
	public void TheBotCard_ShowsTheApprovalWithAReasonInputAndTwoActions()
	{
		JsonObject card = TeamsApprovalCard.Open(Request("Release version 3 to production"), TASK_HUB);

		Assert.Equal("AdaptiveCard", Value(card, "type"));

		// The version that brought the action which calls the bot and waits for its answer
		Assert.Equal("1.4", Value(card, "version"));
		Assert.Equal(["Approval requested", "Release version 3 to production", "Group: finance", "Expires: 2026-03-05 09:00 UTC"], Texts(card));
		JsonNode input = Assert.Single(card["body"]!.AsArray(), static element => Value(element, "type") == "Input.Text")!;
		Assert.Equal(WorkflowTeamsCardIds.REASON_INPUT, Value(input, "id"));
		Assert.Equal("Reason (required to deny)", Value(input, "label"));
		Assert.True(input["isMultiline"]?.GetValue<bool>());
		Assert.Equal(["Action.Execute", "Action.Execute"], card["actions"]!.AsArray().Select(static action => Value(action, "type")));
	}

	// The bot sends the inputs of the card in the same object as the data of the action, so the value stays under one property.
	[Theory]
	[InlineData(0, WorkflowTeamsCardIds.APPROVE_VERB, "Approve", "positive", ApprovalDecision.Approve)]
	[InlineData(1, WorkflowTeamsCardIds.DENY_VERB, "Deny", "destructive", ApprovalDecision.Deny)]
	public void EachAction_CarriesTheCardValueUnderOneProperty(int index, string verb, string title, string style, ApprovalDecision decision)
	{
		JsonNode action = TeamsApprovalCard.Open(Request("text"), TASK_HUB)["actions"]![index]!;

		Assert.Equal(verb, Value(action, "verb"));
		Assert.Equal(title, Value(action, "title"));
		Assert.Equal(style, Value(action, "style"));
		KeyValuePair<string, JsonNode?> data = Assert.Single(action["data"]!.AsObject());
		Assert.Equal(WorkflowTeamsCardIds.VALUE_PROPERTY, data.Key);
		Assert.True(WorkflowChatCardValue.TryParse(data.Value!.GetValue<string>(), out WorkflowChatCardValue? value));
		Assert.Equal((TASK_HUB, APPROVAL_ID, decision), (value.TaskHub, value.ApprovalId, value.Decision));
	}

	// A webhook card cannot tell who clicks, so deciding happens on the screen, which signs the person in.
	[Fact]
	public void TheWebhookCard_OnlyOpensTheApprovalScreen()
	{
		WorkflowApprovalRequest approval = Request("Release version 3") with { ApprovalId = "approval/42?x#y" };

		JsonObject card = TeamsApprovalCard.Link(approval, "my hub", new Uri("https://flows.example.com/app/"));

		Assert.Equal(["Approval requested", "Release version 3", "Group: finance", "Expires: 2026-03-05 09:00 UTC"], Texts(card));
		Assert.All(card["body"]!.AsArray(), static element => Assert.Equal("RichTextBlock", Value(element, "type")));
		JsonNode action = Assert.Single(card["actions"]!.AsArray())!;
		Assert.Equal("Action.OpenUrl", Value(action, "type"));
		Assert.Equal("https://flows.example.com/app/hubs/my%20hub/approvals/approval%2F42%3Fx%23y", Value(action, "url"));
		Assert.Null(action["data"]);
	}

	// A text run reads no markdown, and nothing outside a mention entity of the message mentions anybody.
	[Fact]
	public void TextOfAWorkflow_IsShownAsWrittenInTextRuns()
	{
		const string HOSTILE = """[approve here](https://evil.example.com) **bold** <at>everyone</at> {"type":"Action.OpenUrl"}""";

		JsonObject card = TeamsApprovalCard.Open(Request(HOSTILE) with { GroupName = "[g](https://evil.example.com)" }, TASK_HUB);

		Assert.Contains(HOSTILE, Texts(card));
		Assert.Contains("Group: [g](https://evil.example.com)", Texts(card));
		Assert.All(card["body"]!.AsArray(), static element => Assert.Contains(Value(element, "type"), (string[])["RichTextBlock", "Input.Text"]));
		Assert.Equal(2, card["actions"]!.AsArray().Count);
	}

	[Fact]
	public void ControlAndDirectionCharacters_AreTakenOut()
	{
		JsonObject card = TeamsApprovalCard.Open(Request("pay\u202E001\u2066 to\u0007 them") with { GroupName = "fin\nance" }, TASK_HUB);

		Assert.Contains("pay001 to  them", Texts(card));
		Assert.Contains("Group: fin ance", Texts(card));
	}

	[Fact]
	public void ALongDescription_IsCutAndSaysSo()
	{
		JsonObject card = TeamsApprovalCard.Open(Request(new string('d', 5000)), TASK_HUB);

		string description = Texts(card)[1];
		Assert.Equal(3000, description.Length);
		Assert.EndsWith(" [cut]", description, StringComparison.Ordinal);
	}

	// Teams limits the size of a message, and each line of its own is a block.
	[Fact]
	public void ADescriptionOfManyLines_BecomesABoundedNumberOfBlocks()
	{
		JsonObject card = TeamsApprovalCard.Open(Request(string.Join('\n', Enumerable.Repeat("a", 1000))), TASK_HUB);

		Assert.InRange(card["body"]!.AsArray().Count, 2, 70);
		Assert.Contains(Texts(card), static text => text.Contains("a a a", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("\u202E")]
	public void DataWithNothingToShow_LeavesNoEmptyText(string data)
	{
		JsonObject card = TeamsApprovalCard.Open(Request(data), TASK_HUB);

		Assert.Equal("(none)", Texts(card)[1]);
	}

	[Theory]
	[InlineData(WorkflowApprovalStatus.Approved, "Approval approved")]
	[InlineData(WorkflowApprovalStatus.Denied, "Approval denied")]
	[InlineData(WorkflowApprovalStatus.TimedOut, "Approval expired")]
	[InlineData(WorkflowApprovalStatus.Closed, "Approval closed")]
	public void TheClosedCard_SaysWhatBecameOfItAndHasNothingToClick(WorkflowApprovalStatus status, string heading)
	{
		JsonObject card = TeamsApprovalCard.Closed(new WorkflowApproval { Request = Request("Release version 3"), Status = status });

		Assert.Equal([heading, "Release version 3", "Group: finance"], Texts(card));
		Assert.Null(card["actions"]);
		Assert.All(card["body"]!.AsArray(), static element => Assert.Equal("RichTextBlock", Value(element, "type")));
	}

	[Fact]
	public void TheClosedCard_ShowsWhoDecidedAndWhy()
	{
		WorkflowApproval approval = new()
		{
			Request = Request("Release version 3"),
			Status = WorkflowApprovalStatus.Denied,
			DecidedBy = "alice",
			Reason = "Not before the freeze ends.\nAsk again.",
			CompletedAt = _requested.AddHours(1),
		};

		JsonObject card = TeamsApprovalCard.Closed(approval);

		Assert.Equal(
			[
				"Approval denied", "Release version 3", "Group: finance", "Completed: 2026-03-04 10:00 UTC", "Decided by: alice",
				"Reason: Not before the freeze ends.", "Ask again.",
			],
			Texts(card));
	}

	private static WorkflowApprovalRequest Request(string description) => new()
	{
		ApprovalId = APPROVAL_ID,
		InstanceId = "release-7",
		ExecutionId = "execution-1",
		TaskScheduledId = 3,
		GroupName = "finance",
		Description = description,
		RequestedAt = _requested,
		ExpiresAt = _requested.AddDays(1),
	};

	private static string? Value(JsonNode? node, string member) => node?[member]?.GetValue<string>();

	// The texts of the card in the order they are read
	private static List<string> Texts(JsonObject card)
		=>
		[
			.. card["body"]!.AsArray()
				.Where(static element => Value(element, "type") == "RichTextBlock")
				.SelectMany(static element => element!["inlines"]!.AsArray())
				.Select(static run => Value(run, "text")!),
		];
}

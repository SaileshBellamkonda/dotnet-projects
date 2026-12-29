// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>Covers what each Teams step sends, and that no input of a step changes where it is sent.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TeamsRequestTests
{
	private const string ACTIVITIES = "https://smba.example.test/teams/v3/conversations/19%3Aabc%40thread.tacv2/activities";

	private const string CARD_TYPE = "application/vnd.microsoft.card.adaptive";

	[Fact]
	public async Task PostMessage_SendsTheTextToTheConversation()
	{
		using TeamsStepsHost host = new();

		TeamsPostMessageResultV1 result = await host.PostAsync().ConfigureAwait(true);

		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(ACTIVITIES, sent.Address.AbsoluteUri);

		// The text comes from a workflow, so Teams is told to show it as it is.
		AssertBody("""{"type":"message","text":"Build finished","textFormat":"plain"}""", sent.Body);
		Assert.Equal("application/json", sent.ContentType?.MediaType);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.Null(sent.IdempotencyKey);
		Assert.Equal(["Teams/PostMessage"], host.ClientSteps);
		Assert.Equal(TeamsReplies.CONVERSATION, result.ConversationId);
		Assert.Equal(TeamsReplies.ACTIVITY_ID, result.ActivityId);
	}

	[Fact]
	public async Task PostMessage_WithACard_AttachesIt()
	{
		using TeamsStepsHost host = new();
		JsonObject card = Card();

		await host.PostAsync(new TeamsPostMessageRequestV1(TeamsStepsHost.BOT, TeamsReplies.CONVERSATION, "Build finished", card)).ConfigureAwait(true);

		AssertBody(
			$$"""{"type":"message","text":"Build finished","textFormat":"plain","attachments":[{"contentType":"{{CARD_TYPE}}","content":{{card.ToJsonString()}}}]}""",
			Assert.Single(host.Sent).Body);
	}

	[Fact]
	public async Task PostMessage_AsAReply_GoesToTheMessageThatIsAnswered()
	{
		using TeamsStepsHost host = new();

		await host.PostAsync(new TeamsPostMessageRequestV1(TeamsStepsHost.BOT, TeamsReplies.CONVERSATION, "Done", ReplyToActivityId: "1:abc"))
			.ConfigureAwait(true);

		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(ACTIVITIES + "/1%3Aabc", sent.Address.AbsoluteUri);
	}

	[Fact]
	public async Task UpdateMessage_PutsTheNewTextOnTheMessage()
	{
		using TeamsStepsHost host = new(status: HttpStatusCode.OK);

		TeamsUpdateMessageResultV1 result = await host.UpdateAsync().ConfigureAwait(true);

		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Put, sent.Method);
		Assert.Equal(ACTIVITIES + "/" + TeamsReplies.ACTIVITY_ID, sent.Address.AbsoluteUri);
		AssertBody("""{"type":"message","text":"Build failed","textFormat":"plain"}""", sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.Equal(["Teams/UpdateMessage"], host.ClientSteps);
		Assert.Equal(TeamsReplies.ACTIVITY_ID, result.ActivityId);
	}

	[Fact]
	public async Task PostWebhookCard_SendsTheCardToTheAddressOfTheConnection()
	{
		using TeamsStepsHost host = new(string.Empty, HttpStatusCode.Accepted);
		JsonObject card = Card();

		TeamsPostWebhookCardResultV1 result = await host.PostCardAsync(new TeamsPostWebhookCardRequestV1(TeamsStepsHost.WEBHOOK, card))
			.ConfigureAwait(true);

		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(TeamsStepsHost.WEBHOOK_ADDRESS, sent.Address.AbsoluteUri);
		AssertBody($$"""{"type":"message","attachments":[{"contentType":"{{CARD_TYPE}}","content":{{card.ToJsonString()}}}]}""", sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.Equal(["Teams/PostWebhookCard"], host.ClientSteps);
		Assert.Equal(202, result.StatusCode);
	}

	[Fact]
	public async Task PostWebhookCard_WithAText_SendsACardThatHoldsIt()
	{
		using TeamsStepsHost host = new(string.Empty, HttpStatusCode.Accepted);

		await host.PostCardAsync().ConfigureAwait(true);

		JsonNode attachment = Assert.Single(JsonNode.Parse(Assert.Single(host.Sent).Body!)!["attachments"]!.AsArray())!;
		Assert.Equal(CARD_TYPE, attachment["contentType"]?.GetValue<string>());
		Assert.Equal("AdaptiveCard", attachment["content"]?["type"]?.GetValue<string>());
		Assert.Contains("Build finished", attachment["content"]!["body"]!.ToJsonString(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, true)]
	public async Task PostWebhookCard_WithNeitherOrBoth_SendsNothing(bool withCard, bool withText)
	{
		using TeamsStepsHost host = new(string.Empty, HttpStatusCode.Accepted);
		TeamsPostWebhookCardRequestV1 request = new(TeamsStepsHost.WEBHOOK, withCard ? Card() : null, withText ? "Build finished" : null);

		await Assert.ThrowsAsync<StepFailureException>(() => host.PostCardAsync(request)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	// A text run reads no markdown, so a text of a workflow is shown as written and makes no link.
	[Fact]
	public async Task PostWebhookCard_WithAText_ShowsEachLineAsItIs()
	{
		using TeamsStepsHost host = new(string.Empty, HttpStatusCode.Accepted);
		string text = "[not a link](https://evil.example.com)\r\n**as written**\n\nlast";

		await host.PostCardAsync(new TeamsPostWebhookCardRequestV1(TeamsStepsHost.WEBHOOK, Text: text)).ConfigureAwait(true);

		JsonNode card = JsonNode.Parse(Assert.Single(host.Sent).Body!)!["attachments"]![0]!["content"]!;
		AssertBody(
			"""
			[
				{"type":"RichTextBlock","spacing":"None","inlines":[{"type":"TextRun","text":"[not a link](https://evil.example.com)"}]},
				{"type":"RichTextBlock","spacing":"None","inlines":[{"type":"TextRun","text":"**as written**"}]},
				{"type":"RichTextBlock","spacing":"Medium","inlines":[{"type":"TextRun","text":"last"}]}
			]
			""",
			card["body"]!.ToJsonString());
	}

	[Fact]
	public async Task PostMessage_WithACardAndNoText_SendsTheCardAlone()
	{
		using TeamsStepsHost host = new();
		JsonObject card = Card();

		await host.PostAsync(new TeamsPostMessageRequestV1(TeamsStepsHost.BOT, TeamsReplies.CONVERSATION, string.Empty, card)).ConfigureAwait(true);

		AssertBody(
			$$"""{"type":"message","attachments":[{"contentType":"{{CARD_TYPE}}","content":{{card.ToJsonString()}}}]}""",
			Assert.Single(host.Sent).Body);
	}

	[Fact]
	public async Task PostMessage_WithoutATextOrACard_SendsNothing()
	{
		using TeamsStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.PostAsync(new TeamsPostMessageRequestV1(TeamsStepsHost.BOT, TeamsReplies.CONVERSATION, string.Empty))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	// Whatever an id holds, it stays one segment of the path below the address of the connection, so the token of the bot goes nowhere else.
	[Theory]
	[InlineData("https://evil.example.com/x")]
	[InlineData("//evil.example.com")]
	[InlineData("a/b?c=1#d")]
	[InlineData("19:abc@thread.tacv2;messageid=1")]
	public async Task AnId_StaysInItsSegmentOfThePath(string id)
	{
		using TeamsStepsHost host = new();

		await host.PostAsync(new TeamsPostMessageRequestV1(TeamsStepsHost.BOT, id, "Build finished", ReplyToActivityId: id)).ConfigureAwait(true);

		Uri address = Assert.Single(host.Sent).Address;
		Assert.Equal("smba.example.test", address.Host);
		Assert.Empty(address.Query);
		Assert.Empty(address.Fragment);
		string escaped = Uri.EscapeDataString(id);
		Assert.Equal($"/teams/v3/conversations/{escaped}/activities/{escaped}", address.AbsolutePath);
	}

	[Theory]
	[InlineData("")]
	[InlineData(".")]
	[InlineData("..")]
	[InlineData("19:a/../../b")]
	public async Task AnIdThatIsNoSegment_SendsNothing(string id)
	{
		using TeamsStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.PostAsync(new TeamsPostMessageRequestV1(TeamsStepsHost.BOT, id, "Build finished"))).ConfigureAwait(true);
		await Assert.ThrowsAsync<StepFailureException>(
			() => host.UpdateAsync(new TeamsUpdateMessageRequestV1(TeamsStepsHost.BOT, TeamsReplies.CONVERSATION, id, "Build failed"))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static JsonObject Card() => new()
	{
		["type"] = "AdaptiveCard",
		["version"] = "1.4",
		["body"] = new JsonArray(new JsonObject { ["type"] = "TextBlock", ["text"] = "Release 3" }),
	};

	private static void AssertBody(string expected, string? body)
		=> Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(body!)), $"The body was: {body}");
}

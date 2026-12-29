// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>
/// Covers what each Slack step sends and what it returns. The method names and the members of the bodies are those of the Slack Web API reference.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SlackRequestTests
{
	[Fact]
	public async Task PostMessage_SendsTheChannelTheTextTheBlocksAndTheThread()
	{
		using SlackStepsHost host = new(SlackReplies.POSTED);
		JsonArray blocks = [new JsonObject { ["type"] = "divider" }];

		SlackPostMessageResultV1 result = await host.PostAsync(
			new SlackPostMessageRequestV1(SlackStepsHost.CONNECTION, SlackReplies.CHANNEL, "Build finished", blocks, "1503435000.000100")).ConfigureAwait(true);

		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(SlackStepsHost.BASE_ADDRESS + "chat.postMessage", sent.Address.AbsoluteUri);
		Assert.Equal("application/json", sent.ContentType?.MediaType);
		Assert.Equal("utf-8", sent.ContentType?.CharSet);
		AssertBody(
			"""{"channel":"C123ABC456","text":"Build finished","blocks":[{"type":"divider"}],"thread_ts":"1503435000.000100","parse":"none","mrkdwn":false,"unfurl_links":false,"unfurl_media":false}""",
			sent.Body);
		Assert.Equal(SlackReplies.CHANNEL, result.Channel);
		Assert.Equal(SlackReplies.POSTED_TIMESTAMP, result.Timestamp);
	}

	[Fact]
	public async Task PostMessage_WithoutBlocksOrThread_SendsNeither()
	{
		using SlackStepsHost host = new(SlackReplies.POSTED);

		await host.PostAsync().ConfigureAwait(true);

		// The text comes from a workflow, so Slack is told to neither format it, make links in it nor fetch a preview of an address in it.
		AssertBody(
			"""{"channel":"C123ABC456","text":"Build finished","parse":"none","mrkdwn":false,"unfurl_links":false,"unfurl_media":false}""",
			Assert.Single(host.Sent).Body);
	}

	[Fact]
	public async Task UpdateMessage_SendsTheTimestampAndReturnsTheNewOne()
	{
		using SlackStepsHost host = new(SlackReplies.UPDATED);

		SlackUpdateMessageResultV1 result = await host.UpdateAsync().ConfigureAwait(true);

		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(SlackStepsHost.BASE_ADDRESS + "chat.update", sent.Address.AbsoluteUri);
		// chat.update reads names in the text as mentions unless it is told not to, unlike chat.postMessage.
		AssertBody("""{"channel":"C123ABC456","ts":"1401383885.000061","text":"Build failed","parse":"none"}""", sent.Body);
		Assert.Equal(SlackReplies.CHANNEL, result.Channel);
		Assert.Equal(SlackReplies.UPDATED_TIMESTAMP, result.Timestamp);
	}

	// A write may be sent again only after a rate limit refusal, so it carries no key that would let a server error repeat it.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AWrite_AllowsARepeatForTheRateOnly(bool update)
	{
		using SlackStepsHost host = new(update ? SlackReplies.UPDATED : SlackReplies.POSTED);

		if (update)
		{
			await host.UpdateAsync().ConfigureAwait(true);
		}
		else
		{
			await host.PostAsync().ConfigureAwait(true);
		}

		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.Null(sent.IdempotencyKey);
	}

	[Fact]
	public async Task FindUser_AsksByAddressAndReturnsTheUser()
	{
		using SlackStepsHost host = new(SlackReplies.User());

		SlackFindUserResultV1 result = await host.FindAsync().ConfigureAwait(true);

		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Get, sent.Method);
		Assert.Equal(SlackStepsHost.BASE_ADDRESS + "users.lookupByEmail", sent.Address.GetLeftPart(UriPartial.Path));
		Assert.Null(sent.Body);
		Assert.Equal(ConnectionRetryMode.Default, sent.RetryMode);
		Assert.Equal("W012A3CDE", result.UserId);
		Assert.Equal("T012AB3C4", result.TeamId);
		Assert.Equal("spengler", result.Name);
		Assert.False(result.IsBot);
		Assert.False(result.IsDeleted);
	}

	// Unescaped, '+' reads as a space and '&' starts another parameter.
	[Theory]
	[InlineData("a+b@example.com", "?email=a%2Bb%40example.com")]
	[InlineData("a@example.com&x=1", "?email=a%40example.com%26x%3D1")]
	public async Task FindUser_EscapesTheAddress(string email, string query)
	{
		using SlackStepsHost host = new(SlackReplies.User());

		await host.FindAsync(email).ConfigureAwait(true);

		Assert.Equal(query, Assert.Single(host.Sent).Address.Query);
	}

	[Fact]
	public async Task EachStep_AsksForTheClientUnderItsStepName()
	{
		using SlackStepsHost host = new(SlackReplies.POSTED);

		await host.PostAsync().ConfigureAwait(true);
		host.Reply = SlackReplies.UPDATED;
		await host.UpdateAsync().ConfigureAwait(true);
		host.Reply = SlackReplies.User();
		await host.FindAsync().ConfigureAwait(true);

		Assert.Equal(["Slack/PostMessage", "Slack/UpdateMessage", "Slack/FindUser"], host.ClientSteps);
	}

	// The three characters that Slack's formatting guide names as control characters. An entity in the data stays what was written.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TheText_IsEscapedSoThatItMentionsAndLinksNothing(bool update)
	{
		const string TEXT = "<!channel> <@U012AB3CD> see <https://example.com|here> & &lt;done&gt;";
		using SlackStepsHost host = new(update ? SlackReplies.UPDATED : SlackReplies.POSTED);

		if (update)
		{
			await host.UpdateAsync(
				new SlackUpdateMessageRequestV1(SlackStepsHost.CONNECTION, SlackReplies.CHANNEL, SlackReplies.UPDATED_TIMESTAMP, TEXT)).ConfigureAwait(true);
		}
		else
		{
			await host.PostAsync(new SlackPostMessageRequestV1(SlackStepsHost.CONNECTION, SlackReplies.CHANNEL, TEXT)).ConfigureAwait(true);
		}

		Assert.Equal(
			"&lt;!channel&gt; &lt;@U012AB3CD&gt; see &lt;https://example.com|here&gt; &amp; &amp;lt;done&amp;gt;",
			SentBody(host)["text"]?.GetValue<string>());
	}

	// The author of a workflow writes the blocks, mentions included.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TheBlocks_AreSentAsTheyAre(bool update)
	{
		const string BLOCKS = """[{"type":"section","text":{"type":"mrkdwn","text":"<@U012AB3CD> & <https://example.com|here>"}}]""";
		using SlackStepsHost host = new(update ? SlackReplies.UPDATED : SlackReplies.POSTED);
		JsonArray blocks = (JsonArray)JsonNode.Parse(BLOCKS)!;

		if (update)
		{
			await host.UpdateAsync(new SlackUpdateMessageRequestV1(
				SlackStepsHost.CONNECTION, SlackReplies.CHANNEL, SlackReplies.UPDATED_TIMESTAMP, "fallback", blocks)).ConfigureAwait(true);
		}
		else
		{
			await host.PostAsync(new SlackPostMessageRequestV1(SlackStepsHost.CONNECTION, SlackReplies.CHANNEL, "fallback", blocks)).ConfigureAwait(true);
		}

		Assert.True(JsonNode.DeepEquals(JsonNode.Parse(BLOCKS), SentBody(host)["blocks"]));
	}

	private static JsonNode SentBody(SlackStepsHost host) => JsonNode.Parse(Assert.Single(host.Sent).Body!)!;

	private static void AssertBody(string expected, string? body)
	{
		Assert.NotNull(body);
		Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(body)), $"The body was: {body}");
	}
}

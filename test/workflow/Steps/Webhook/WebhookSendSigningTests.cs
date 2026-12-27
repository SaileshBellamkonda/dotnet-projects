// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

using GoldBull.Utils.Webhooks;

namespace GoldBull.Workflow.Steps.Webhook;

/// <summary>What <c>Webhook/Send</c> sends, checked the way a receiver checks it.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WebhookSendSigningTests
{
	[Fact]
	public async Task TheRequest_PostsTheJsonBodyBelowTheAddressOfTheConnection()
	{
		using WebhookStepsHost host = new() { Status = System.Net.HttpStatusCode.Accepted };
		WebhookSendRequestV1 request = WebhookStepsHost.Request(path: "hooks/orders?source=flow");

		WebhookSendResultV1 result = await host.SendAsync(request).ConfigureAwait(true);

		Assert.Equal(202, result.StatusCode);
		Assert.Equal(request.MessageId, result.MessageId);
		SentWebhook sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(WebhookStepsHost.BASE_ADDRESS + "hooks/orders?source=flow", sent.Address.AbsoluteUri);
		Assert.StartsWith("application/json", sent.Headers["Content-Type"], StringComparison.Ordinal);
		Assert.True(JsonNode.DeepEquals(request.Body, JsonNode.Parse(sent.Body)));
	}

	// The signed content of the Standard Webhooks specification is "{id}.{timestamp}.{body}" under the decoded key.
	[Fact]
	public async Task StandardWebhooks_SignsTheBytesSent_WithTheTimeOfSending()
	{
		using WebhookStepsHost host = new();
		WebhookSendRequestV1 request = WebhookStepsHost.Request();
		long before = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

		_ = await host.SendAsync(request).ConfigureAwait(true);

		SentWebhook sent = Assert.Single(host.Sent);
		Assert.Equal(request.MessageId, sent.Headers["webhook-id"]);
		string timestamp = sent.Headers["webhook-timestamp"];
		Assert.InRange(long.Parse(timestamp, CultureInfo.InvariantCulture), before, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
		byte[] content = [.. Encoding.UTF8.GetBytes($"{request.MessageId}.{timestamp}."), .. sent.Body];
		string expected = "v1," + Convert.ToBase64String(HMACSHA256.HashData(Convert.FromBase64String(WebhookStepsHost.STANDARD_SECRET["whsec_".Length..]), content));
		Assert.Equal(expected, sent.Headers["webhook-signature"]);
		Assert.True(StandardWebhookSignature.Verify(WebhookStepsHost.STANDARD_SECRET, request.MessageId, timestamp, sent.Body, sent.Headers["webhook-signature"]));
		Assert.False(sent.Headers.ContainsKey("X-Hub-Signature-256"));
	}

	// GitHub sends "sha256=" and the lower case hex of the HMAC-SHA256 of the raw body, keyed with the secret text as UTF-8. The event type travels
	// in X-GitHub-Event, which is where the GitHub scheme of the webhook receiver reads it.
	[Fact]
	public async Task GitHub_SignsTheBytesSent_AndNamesTheEvent()
	{
		using WebhookStepsHost host = new(WebhookStepsHost.GITHUB_SECRET);

		_ = await host.SendAsync(WebhookStepsHost.Request(WebhookSigning.GitHub) with { EventType = "order.created" }).ConfigureAwait(true);

		SentWebhook sent = Assert.Single(host.Sent);
		string expected = "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(WebhookStepsHost.GITHUB_SECRET), sent.Body));
		Assert.Equal(expected, sent.Headers["X-Hub-Signature-256"]);
		Assert.Equal("order.created", sent.Headers["X-GitHub-Event"]);
		Assert.False(sent.Headers.ContainsKey("webhook-signature"));
	}

	// The Standard Webhooks specification names the event in the "type" member of the body, which the webhook receiver reads.
	[Fact]
	public async Task StandardWebhooks_NamesTheEventInTheSignedBody()
	{
		using WebhookStepsHost host = new();
		WebhookSendRequestV1 request = WebhookStepsHost.Request() with { EventType = "order.created" };

		_ = await host.SendAsync(request).ConfigureAwait(true);

		SentWebhook sent = Assert.Single(host.Sent);
		Assert.Equal("order.created", (string?)JsonNode.Parse(sent.Body)!["type"]);
		Assert.Null(request.Body["type"]);
		Assert.True(StandardWebhookSignature.Verify(
			WebhookStepsHost.STANDARD_SECRET, request.MessageId, sent.Headers["webhook-timestamp"], sent.Body, sent.Headers["webhook-signature"]));
	}

	[Fact]
	public async Task ABodyWithAnotherType_SendsNothing()
	{
		using WebhookStepsHost host = new();
		WebhookSendRequestV1 request = WebhookStepsHost.Request() with { EventType = "order.created", Body = new JsonObject { ["type"] = "order.deleted" } };

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.SendAsync(request)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task None_SendsNoSignature_AndNeedsNoSecret()
	{
		using WebhookStepsHost host = new();
		host.Settings.Clear();

		_ = await host.SendAsync(WebhookStepsHost.Request(WebhookSigning.None)).ConfigureAwait(true);

		SentWebhook sent = Assert.Single(host.Sent);
		Assert.False(sent.Headers.ContainsKey("webhook-signature"));
		Assert.False(sent.Headers.ContainsKey("X-Hub-Signature-256"));
	}

	[Fact]
	public async Task GivenHeaders_AreSent()
	{
		using WebhookStepsHost host = new();

		_ = await host.SendAsync(WebhookStepsHost.Request() with { Headers = new Dictionary<string, string> { ["X-Tenant"] = "north" } }).ConfigureAwait(true);

		Assert.Equal("north", Assert.Single(host.Sent).Headers["X-Tenant"]);
	}

	// A receiver recognizes a repeated delivery by the identifier, so a repeated send keeps it.
	[Fact]
	public async Task ARepeatedSend_KeepsTheMessageId()
	{
		using WebhookStepsHost host = new();

		_ = await host.SendAsync(WebhookStepsHost.Request()).ConfigureAwait(true);
		_ = await host.SendAsync(WebhookStepsHost.Request()).ConfigureAwait(true);

		Assert.Equal(2, host.Sent.Count);
		Assert.Equal(host.Sent[0].Headers["webhook-id"], host.Sent[1].Headers["webhook-id"]);
	}

	// With a key the connection may repeat a POST, which only a receiver that drops repeats can take.
	[Theory]
	[InlineData(null, false)]
	[InlineData("false", false)]
	[InlineData("true", true)]
	public async Task TheMessageId_IsTheIdempotencyKey_OnlyForAnIdempotentReceiver(string? setting, bool keyed)
	{
		using WebhookStepsHost host = new();
		if (setting is not null)
		{
			host.Settings["IdempotentReceiver"] = setting;
		}

		WebhookSendRequestV1 request = WebhookStepsHost.Request();

		_ = await host.SendAsync(request).ConfigureAwait(true);

		Assert.Equal(keyed ? request.MessageId : null, Assert.Single(host.Sent).IdempotencyKey);
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Webhooks;

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Each signed scheme accepts the signature its vendor publishes, or, where none is published, one computed with the algorithm the
/// vendor documents.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WebhookSchemeVectorTests
{
	/// <summary>The example of GitHub's page about validating webhook deliveries: secret, payload and expected signature.</summary>
	[Fact]
	public void GitHub_PublishedVector_IsVerified()
	{
		WorkflowWebhookRequest request = Request(
			"It's a Secret to Everybody",
			"Hello, World!",
			("X-Hub-Signature-256", "sha256=757107ea0eb2509fc211221cce984b8a37570b6d7586c22c46f4379c8b043e17"));

		AssertVerified(new GitHubWebhookSignatureScheme(), request, "Hello, World!");
	}

	/// <summary>The example of Slack's page about verifying requests: the signed content is <c>v0:{timestamp}:{body}</c>.</summary>
	[Fact]
	public void Slack_PublishedVector_IsVerified()
	{
		const string BODY = "token=xyzz0WbapA4vBCDEFasx0q6G&team_id=T1DC2JH3J&team_domain=testteamnow&channel_id=G8PSS9T3V&channel_name=foobar"
			+ "&user_id=U2CERLKJA&user_name=roadrunner&command=%2Fwebhook-collect&text=&response_url=https%3A%2F%2Fhooks.slack.com%2Fcommands%2FT1DC2JH3J%2F397700885554%2F96rGlfmibIGlgcZRskXaIFfN"
			+ "&trigger_id=398738663015.47445629121.803a0bc887a14d10d2c447fce8b6703c";
		WorkflowWebhookRequest request = Request(
			"8f742231b10e8888abcd99yyyzzz85a5",
			BODY,
			1_531_420_618,
			("X-Slack-Request-Timestamp", "1531420618"),
			("X-Slack-Signature", "v0=a2114d57b48eac39b9ad189dd8316235a7b4a8d21a10bd27519666489c69b503"));

		AssertVerified(new SlackWebhookSignatureScheme(), request, "v0:1531420618:" + BODY);
	}

	/// <summary>
	/// Stripe publishes no fixed vector. This one is HMAC-SHA256, computed with openssl, of <c>{t}.{body}</c> keyed with the text of
	/// the endpoint secret, prefix included, as its page about checking signatures by hand describes.
	/// </summary>
	[Fact]
	public void Stripe_DocumentedAlgorithm_IsVerified()
	{
		const string BODY = """{"id":"evt_test","type":"payment_intent.succeeded"}""";
		WorkflowWebhookRequest request = Request(
			"whsec_test_secret",
			BODY,
			1_700_000_000,
			("Stripe-Signature", "t=1700000000,v1=1fa069bafb0fb0ec61ca8e80964ba68904130b9623f205d87d85ad75d5de7d02"));

		AssertVerified(new StripeWebhookSignatureScheme(), request, "1700000000." + BODY);
	}

	/// <summary>The example of the Standard Webhooks reference libraries: secret, identifier, timestamp, body and signature.</summary>
	[Fact]
	public void StandardWebhooks_PublishedVector_IsVerified()
	{
		const string BODY = """{"test": 2432232314}""";
		WorkflowWebhookRequest request = Request(
			"whsec_MfKQ9r8GKYqrTwjUPD8ILPZIo2LaLaSw",
			BODY,
			1_614_265_330,
			("webhook-id", "msg_p5jXN8AQM9LWM0D4loKWxJek"),
			("webhook-timestamp", "1614265330"),
			("webhook-signature", "v1,g0hM9SsE+OTPJTGt/tmIKtSyZlE3uFJELVlNIOLJ1OE="));

		AssertVerified(new StandardWebhooksSignatureScheme(), request, "msg_p5jXN8AQM9LWM0D4loKWxJek.1614265330." + BODY);
	}

	private static WorkflowWebhookRequest Request(string secret, string body, params (string Name, string Value)[] headers)
		=> Request(secret, body, receivedAt: 0, headers);

	private static WorkflowWebhookRequest Request(string secret, string body, long receivedAt, params (string Name, string Value)[] headers)
	{
		HeaderDictionary dictionary = [];
		foreach ((string name, string value) in headers)
		{
			dictionary[name] = value;
		}

		return new WorkflowWebhookRequest
		{
			Headers = dictionary,
			Url = new Uri("https://hooks.example.test/v1/api/default/webhooks/test"),
			Body = Encoding.UTF8.GetBytes(body),
			Secrets = [secret],
			ReceivedAt = DateTimeOffset.FromUnixTimeSeconds(receivedAt),
			Hook = new WorkflowWebhookOptions(),
		};
	}

	private static void AssertVerified(IWorkflowWebhookSignatureScheme scheme, WorkflowWebhookRequest request, string signedContent)
	{
		WorkflowWebhookVerification verification = scheme.Verify(request);

		Assert.True(verification.IsVerified);
		Assert.Equal(signedContent, Encoding.UTF8.GetString(verification.SignedContent.Span));
	}
}

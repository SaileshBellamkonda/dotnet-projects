// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Api.Webhooks;

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api;

/// <summary>
/// The signed schemes accept only fresh, untouched deliveries. Signatures are computed here from the algorithm each vendor
/// documents; <see cref="WebhookSchemeVectorTests"/> checks that algorithm against the published examples.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WebhookSchemeSignedTests
{
	private const string SECRET = "current-secret-of-the-sender";
	private const string PREVIOUS = "previous-secret-of-the-sender";
	private const string STANDARD_SECRET = "whsec_Y3VycmVudC1zdGFuZGFyZC1rZXk=";
	private const string STANDARD_PREVIOUS = "whsec_cHJldmlvdXMtc3RhbmRhcmQta2V5";
	private const string BODY = """{"id":"7","type":"ping"}""";
	private const long NOW = 1_700_000_000;

	/// <summary>The signed schemes, those whose sender states a time, and the HMAC header forms.</summary>
	public static TheoryData<string> Schemes => ["GitHub", "Slack", "Stripe", "StandardWebhooks", "HmacHeader", "HmacHeaderTimed", "HmacHeaderBase64"];

	/// <summary>The schemes whose signature covers the time of sending.</summary>
	public static TheoryData<string> TimedSchemes => ["Slack", "Stripe", "StandardWebhooks", "HmacHeaderTimed"];

	[Theory]
	[MemberData(nameof(Schemes))]
	public void Delivery_SignedWithTheSecret_IsVerified(string scheme)
	{
		Sender sender = Sender.For(scheme);

		WorkflowWebhookVerification verification = sender.Verify(BODY, sender.Sign(sender.Secret, BODY, NOW));

		Assert.True(verification.IsVerified);
	}

	[Theory]
	[MemberData(nameof(Schemes))]
	public void Delivery_SignedWithThePreviousSecret_IsVerified(string scheme)
	{
		Sender sender = Sender.For(scheme);

		Assert.True(sender.Verify(BODY, sender.Sign(sender.Previous, BODY, NOW)).IsVerified);
	}

	[Theory]
	[MemberData(nameof(Schemes))]
	public void Delivery_SignedWithAnotherSecret_IsRefused(string scheme)
	{
		Sender sender = Sender.For(scheme);
		string stranger = scheme == "StandardWebhooks" ? "whsec_c29tZW9uZS1lbHNlcy1zdGFuZGFyZC1rZXk=" : "someone-else-entirely-here";

		Assert.False(sender.Verify(BODY, sender.Sign(stranger, BODY, NOW)).IsVerified);
	}

	[Theory]
	[MemberData(nameof(Schemes))]
	public void Delivery_WithAnAlteredBody_IsRefused(string scheme)
	{
		Sender sender = Sender.For(scheme);
		HeaderDictionary headers = sender.Sign(sender.Secret, BODY, NOW);

		Assert.False(sender.Verify(BODY.Replace('7', '8'), headers).IsVerified);
	}

	[Theory]
	[MemberData(nameof(Schemes))]
	public void Delivery_WithoutAHeader_IsRefused(string scheme)
	{
		Sender sender = Sender.For(scheme);
		foreach (string header in sender.Sign(sender.Secret, BODY, NOW).Keys)
		{
			HeaderDictionary headers = sender.Sign(sender.Secret, BODY, NOW);
			_ = headers.Remove(header);

			Assert.False(sender.Verify(BODY, headers).IsVerified, header);
		}
	}

	/// <summary>A header sent twice is ambiguous: which value the sender signed is not known, so the delivery is refused.</summary>
	/// <param name="scheme">The scheme.</param>
	[Theory]
	[MemberData(nameof(Schemes))]
	public void Delivery_WithARepeatedHeader_IsRefused(string scheme)
	{
		Sender sender = Sender.For(scheme);
		foreach (string header in sender.Sign(sender.Secret, BODY, NOW).Keys)
		{
			HeaderDictionary headers = sender.Sign(sender.Secret, BODY, NOW);
			headers.Append(header, headers[header].ToString());

			Assert.False(sender.Verify(BODY, headers).IsVerified, header);
		}
	}

	[Theory]
	[MemberData(nameof(Schemes))]
	public void Delivery_WithAMalformedHeader_IsRefused(string scheme)
	{
		Sender sender = Sender.For(scheme);
		foreach (string value in (string[])["", "x", "sha256=", "v0=zz", "v1,!!", "t=,v1=", "-1", "99999999999999999999"])
		{
			foreach (string header in sender.Sign(sender.Secret, BODY, NOW).Keys)
			{
				// The identifier of a Standard Webhooks message is free text; it is covered by the signature.
				HeaderDictionary headers = sender.Sign(sender.Secret, BODY, NOW);
				headers[header] = value;

				Assert.False(sender.Verify(BODY, headers).IsVerified, $"{header}: {value}");
			}
		}
	}

	[Theory]
	[MemberData(nameof(TimedSchemes))]
	public void Delivery_WithinTheToleranceEitherWay_IsVerified(string scheme)
	{
		Sender sender = Sender.For(scheme);

		Assert.True(sender.Verify(BODY, sender.Sign(sender.Secret, BODY, NOW - 300)).IsVerified);
		Assert.True(sender.Verify(BODY, sender.Sign(sender.Secret, BODY, NOW + 300)).IsVerified);
	}

	[Theory]
	[MemberData(nameof(TimedSchemes))]
	public void Delivery_StaleOrFromTheFuture_IsRefused(string scheme)
	{
		Sender sender = Sender.For(scheme);

		Assert.False(sender.Verify(BODY, sender.Sign(sender.Secret, BODY, NOW - 301)).IsVerified);
		Assert.False(sender.Verify(BODY, sender.Sign(sender.Secret, BODY, NOW + 301)).IsVerified);
	}

	/// <summary>The time is covered by the signature: a replay with a new time header is refused.</summary>
	/// <param name="scheme">The scheme.</param>
	[Theory]
	[MemberData(nameof(TimedSchemes))]
	public void Delivery_WithAChangedTime_IsRefused(string scheme)
	{
		Sender sender = Sender.For(scheme);
		HeaderDictionary headers = sender.Sign(sender.Secret, BODY, NOW - 1_000);
		foreach (string header in headers.Keys.ToArray())
		{
			headers[header] = headers[header].ToString().Replace((NOW - 1_000).ToString(CultureInfo.InvariantCulture), NOW.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
		}

		Assert.False(sender.Verify(BODY, headers).IsVerified);
	}

	/// <summary>Stripe sends one signature per active secret of its own; any one of them may match, and only <c>v1</c> counts.</summary>
	[Fact]
	public void Stripe_SeveralSignatures_AcceptsAMatchingV1Only()
	{
		Sender sender = Sender.For("Stripe");
		string good = sender.Sign(sender.Secret, BODY, NOW)["Stripe-Signature"].ToString().Split("v1=")[1];
		string wrong = new('0', 64);

		Assert.True(sender.Verify(BODY, new HeaderDictionary { ["Stripe-Signature"] = $"t={NOW},v1={wrong},v1={good}" }).IsVerified);
		Assert.False(sender.Verify(BODY, new HeaderDictionary { ["Stripe-Signature"] = $"t={NOW},v0={good},v1={wrong}" }).IsVerified);
		Assert.False(sender.Verify(BODY, new HeaderDictionary { ["Stripe-Signature"] = $"t={NOW},t={NOW},v1={good}" }).IsVerified);
	}

	/// <summary>Where each sender names the kind of event: GitHub in a header, the others in <c>type</c>, Slack's callbacks inside <c>event</c>.</summary>
	/// <param name="scheme">The scheme.</param>
	/// <param name="body">The body.</param>
	/// <param name="expected">The kind of event.</param>
	[Theory]
	[InlineData("GitHub", """{"type":"ignored"}""", "push")]
	[InlineData("Slack", """{"type":"event_callback","event":{"type":"message"}}""", "message")]
	[InlineData("Slack", """{"type":"block_actions"}""", "block_actions")]
	[InlineData("Stripe", """{"type":"invoice.paid"}""", "invoice.paid")]
	[InlineData("StandardWebhooks", """{"type":"user.created"}""", "user.created")]
	[InlineData("StandardWebhooks", """["type"]""", null)]
	[InlineData("Stripe", """{"type":7}""", null)]
	public void EventType_IsTheOneTheSenderNames(string scheme, string body, string? expected)
		=> Assert.Equal(expected, Sender.For(scheme).Scheme.GetEventType(new HeaderDictionary { ["X-GitHub-Event"] = "push" }, JsonNode.Parse(body)));

	/// <summary>A Standard Webhooks secret that is not base64 is a configuration mistake and verifies nothing.</summary>
	[Fact]
	public void StandardWebhooks_WithASecretThatIsNoKey_RefusesEveryDelivery()
	{
		Sender sender = Sender.For("StandardWebhooks");

		Assert.False(sender.Verify(BODY, sender.Sign(sender.Secret, BODY, NOW), "not base64!").IsVerified);
	}

	/// <summary>
	/// A key under 16 bytes can be guessed from one signed delivery, so it verifies nothing, also for the sender who holds it. 16
	/// bytes is above the 112 bits NIST SP 800-131A asks of an HMAC key.
	/// </summary>
	/// <param name="scheme">The scheme.</param>
	[Theory]
	[MemberData(nameof(Schemes))]
	public void Delivery_SignedWithASecretUnder16Bytes_IsRefused(string scheme)
	{
		Sender sender = Sender.For(scheme);
		bool standard = scheme == "StandardWebhooks";
		string fifteen = standard ? "whsec_" + Convert.ToBase64String(new byte[15]) : "fifteen-bytes-k";
		string sixteen = standard ? "whsec_" + Convert.ToBase64String(new byte[16]) : "sixteen-bytes-ke";

		Assert.False(sender.Verify(BODY, sender.Sign(fifteen, BODY, NOW), fifteen).IsVerified);
		Assert.True(sender.Verify(BODY, sender.Sign(sixteen, BODY, NOW), sixteen).IsVerified);
	}

	/// <summary>What can be told from the headers: all a scheme needs is there, well formed and fresh. No secret is read for it.</summary>
	/// <param name="scheme">The scheme.</param>
	[Theory]
	[MemberData(nameof(Schemes))]
	public void Headers_AreJudgedWithoutBodyOrSecrets(string scheme)
	{
		Sender sender = Sender.For(scheme);

		Assert.True(sender.CheckHeaders(sender.Sign(sender.Secret, BODY, NOW)));
		foreach (string header in sender.Sign(sender.Secret, BODY, NOW).Keys)
		{
			HeaderDictionary headers = sender.Sign(sender.Secret, BODY, NOW);
			_ = headers.Remove(header);

			Assert.False(sender.CheckHeaders(headers), header);
		}
	}

	[Theory]
	[MemberData(nameof(TimedSchemes))]
	public void Headers_WithAStaleTime_AreRefused(string scheme)
	{
		Sender sender = Sender.For(scheme);

		Assert.False(sender.CheckHeaders(sender.Sign(sender.Secret, BODY, NOW - 301)));
		Assert.False(sender.CheckHeaders(sender.Sign(sender.Secret, BODY, NOW + 301)));
	}

	/// <summary>
	/// These senders sign a retry with the time of the retry. It is one delivery all the same: Standard Webhooks repeats
	/// <c>webhook-id</c>, and Stripe and Slack repeat the event identifier inside the body.
	/// </summary>
	/// <param name="scheme">The scheme.</param>
	/// <param name="body">A body of the sender.</param>
	[Theory]
	[InlineData("Slack", """{"type":"event_callback","event_id":"Ev1"}""")]
	[InlineData("Slack", """{"type":"block_actions"}""")]
	[InlineData("Stripe", """{"id":"evt_1","type":"invoice.paid"}""")]
	[InlineData("Stripe", "not json")]
	[InlineData("StandardWebhooks", """{"type":"user.created"}""")]
	public void Retry_SignedAtALaterTime_IsTheSameDelivery(string scheme, string body)
	{
		Sender sender = Sender.For(scheme);

		Assert.Equal(sender.Identity(body, NOW), sender.Identity(body, NOW + 30));
	}

	/// <summary>The identifier in the body names the event, so another body without one, or another identifier, is another delivery.</summary>
	/// <param name="scheme">The scheme.</param>
	/// <param name="member">The member that holds the identifier.</param>
	[Theory]
	[InlineData("Slack", "event_id")]
	[InlineData("Stripe", "id")]
	public void EventIdentifier_NamesTheDelivery(string scheme, string member)
	{
		Sender sender = Sender.For(scheme);
		string first = $$"""{"{{member}}":"e1","pending":1}""";

		Assert.Equal(sender.Identity(first, NOW), sender.Identity($$"""{"{{member}}":"e1","pending":0}""", NOW));
		Assert.NotEqual(sender.Identity(first, NOW), sender.Identity($$"""{"{{member}}":"e2","pending":1}""", NOW));
		Assert.NotEqual(sender.Identity("""{"pending":1}""", NOW), sender.Identity("""{"pending":0}""", NOW));
		Assert.NotEqual(sender.Identity($$"""{"{{member}}":""}""", NOW), sender.Identity($$"""{"{{member}}":"","pending":0}""", NOW));
	}

	/// <summary>A signature over a time in one header names nothing else than time and body, so a new time is a new delivery.</summary>
	[Fact]
	public void TimedHmacHeader_SignedAtALaterTime_IsAnotherDelivery()
	{
		Sender sender = Sender.For("HmacHeaderTimed");

		Assert.NotEqual(sender.Identity(BODY, NOW), sender.Identity(BODY, NOW + 30));
	}

	private sealed record Sender(IWorkflowWebhookSignatureScheme Scheme, WorkflowWebhookOptions Hook, string Secret, string Previous, Func<string, string, long, HeaderDictionary> Sign)
	{
		public static Sender For(string scheme)
		{
			static HeaderDictionary One(string name, string value) => new() { [name] = value };

			return scheme switch
			{
				"GitHub" => Plain(new GitHubWebhookSignatureScheme(), new(), (secret, body, _) => One("X-Hub-Signature-256", "sha256=" + Hex(secret, body))),
				"Slack" => Plain(new SlackWebhookSignatureScheme(), new(), (secret, body, time) => new HeaderDictionary
				{
					["X-Slack-Request-Timestamp"] = Text(time),
					["X-Slack-Signature"] = "v0=" + Hex(secret, $"v0:{Text(time)}:{body}"),
				}),
				"Stripe" => Plain(new StripeWebhookSignatureScheme(), new(), (secret, body, time) => One("Stripe-Signature", $"t={Text(time)},v1={Hex(secret, $"{Text(time)}.{body}")}")),
				"StandardWebhooks" => new Sender(new StandardWebhooksSignatureScheme(), new(), STANDARD_SECRET, STANDARD_PREVIOUS, (secret, body, time) => new HeaderDictionary
				{
					["webhook-id"] = "msg_1",
					["webhook-timestamp"] = Text(time),
					["webhook-signature"] = "v1," + Convert.ToBase64String(HMACSHA256.HashData(Convert.FromBase64String(secret["whsec_".Length..]), Encoding.UTF8.GetBytes($"msg_1.{Text(time)}.{body}"))),
				}),
				"HmacHeader" => Plain(new HmacHeaderWebhookSignatureScheme(), new() { Hmac = new() { Header = "X-Signature" } }, (secret, body, _) => One("X-Signature", Hex(secret, body))),
				"HmacHeaderTimed" => Plain(
					new HmacHeaderWebhookSignatureScheme(),
					new() { Hmac = new() { Header = "X-Signature", SignedContent = "{timestamp}:{body}", TimestampHeader = "X-Timestamp" } },
					(secret, body, time) => new HeaderDictionary { ["X-Timestamp"] = Text(time), ["X-Signature"] = Hex(secret, $"{Text(time)}:{body}") }),
				"HmacHeaderBase64" => Plain(
					new HmacHeaderWebhookSignatureScheme(),
					new() { Hmac = new() { Header = "X-Signature", Prefix = "sha512=", Algorithm = WorkflowWebhookHmacAlgorithm.Sha512, Encoding = WorkflowWebhookHmacEncoding.Base64 } },
					(secret, body, _) => One("X-Signature", "sha512=" + Convert.ToBase64String(HMACSHA512.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body))))),
				_ => throw new ArgumentOutOfRangeException(nameof(scheme), scheme, "No such sender."),
			};
		}

		public WorkflowWebhookVerification Verify(string body, HeaderDictionary headers, string? secret = null)
			=> Scheme.Verify(Request(headers, Encoding.UTF8.GetBytes(body), secret is null ? [Secret, Previous] : [secret]));

		public bool CheckHeaders(HeaderDictionary headers) => Scheme.CheckHeaders(Request(headers, [], []));

		/// <summary>What names a delivery of the body signed at a time, as text.</summary>
		public string Identity(string body, long time)
		{
			WorkflowWebhookVerification verification = Verify(body, Sign(Secret, body, time));
			Assert.True(verification.IsVerified);
			return Encoding.UTF8.GetString(verification.DeliveryIdentity.Span);
		}

		private WorkflowWebhookRequest Request(HeaderDictionary headers, byte[] body, string[] secrets) => new()
		{
			Headers = headers,
			Url = new Uri("https://hooks.example.test/v1/api/default/webhooks/test"),
			Body = body,
			Secrets = secrets,
			ReceivedAt = DateTimeOffset.FromUnixTimeSeconds(NOW),
			Hook = Hook,
		};

		private static Sender Plain(IWorkflowWebhookSignatureScheme scheme, WorkflowWebhookOptions hook, Func<string, string, long, HeaderDictionary> sign)
			=> new(scheme, hook, SECRET, PREVIOUS, sign);

		private static string Text(long time) => time.ToString(CultureInfo.InvariantCulture);

		private static string Hex(string secret, string content)
			=> Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(content)));
	}
}

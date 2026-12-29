// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Apps.OpsRotaPlus.Server;

/// <summary>
/// The hook settings the host refuses, because each of them would lose a page or let one be raised by anybody who saw an
/// earlier delivery. No database is needed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The test resumes on the context of the test.")]
public sealed class HookTests
{
	private const string HOOK = "WorkflowApi:Webhooks:alertmanager:";

	// The delivery key of these schemes is the same when the same text comes again, so a problem reported again would be dropped.
	[Theory]
	[InlineData("Bearer")]
	[InlineData("Basic")]
	[InlineData("GitHub")]
	[InlineData("Slack")]
	[InlineData("Stripe")]
	[InlineData("HmacHeader")]
	public void AKeyThatRepeatsWithTheText_NeedsADeduplicationWindow(string scheme)
	{
		Dictionary<string, string?> settings = Settings(scheme);
		settings.Remove(HOOK + "DeduplicationWindow");

		AssertRefused(settings, "DeduplicationWindow");
	}

	[Fact]
	public void ASignedTimestamp_NeedsNoDeduplicationWindow()
	{
		Dictionary<string, string?> settings = Settings("HmacHeader");
		settings.Remove(HOOK + "DeduplicationWindow");
		settings[HOOK + "Hmac:TimestampHeader"] = "X-Timestamp";
		settings[HOOK + "Hmac:SignedContent"] = "{timestamp}.{body}";

		AssertStarts(settings);
	}

	[Theory]
	[InlineData("WorkflowName", "OpsRotaPlus/Escalate")]
	[InlineData("WorkflowVersion", "V2")]
	[InlineData("Input", "body")]
	[InlineData("Filter", "status == 'firing'")]
	public void AHookThatDoesNotFeedTheIntake_IsRefused(string setting, string value)
	{
		// Each would leave a delivery answered 202 that nothing ever pages for.
		Dictionary<string, string?> settings = ServerFactory.ValidSettings();
		settings[HOOK + "WorkflowName"] = "OpsRotaPlus/IntakeAlert";
		settings[HOOK + "WorkflowVersion"] = "V1";
		settings[HOOK + setting] = value;

		AssertRefused(settings, setting);
	}

	[Fact]
	public void AHookWithoutASource_IsRefused()
	{
		Dictionary<string, string?> settings = ServerFactory.ValidSettings();
		settings["WorkflowApi:Webhooks:unknown:Scheme"] = "Bearer";
		settings["WorkflowApi:Webhooks:unknown:Secret"] = "secret:config:TestSecrets:HookToken";
		settings["WorkflowApi:Webhooks:unknown:DeduplicationWindow"] = "00:05:00";

		AssertRefused(settings, "Sources");
	}

	[Fact]
	public void AHostWithoutAHook_IsRefused()
	{
		Dictionary<string, string?> settings = ServerFactory.ValidSettings();
		foreach (string key in settings.Keys.Where(static key => key.StartsWith(HOOK, StringComparison.Ordinal)).ToArray())
		{
			settings.Remove(key);
		}

		AssertRefused(settings, "WorkflowApi:Webhooks");
	}

	[Theory]
	[InlineData("Bearer", 31)]
	[InlineData("HmacHeader", 15)]
	public void ASecretThatTheReceiverWouldIgnore_IsRefused(string scheme, int length)
	{
		// The receiver answers 401 to every delivery of a hook whose secret is too short, and the sender does not try again.
		Dictionary<string, string?> settings = Settings(scheme);
		settings["TestSecrets:HookToken"] = new string('k', length);

		AssertRefused(settings, "Secret");
	}

	[Theory]
	[InlineData("Secret")]
	[InlineData("PreviousSecret")]
	public void ASecretThatCannotBeRead_IsRefused(string setting)
	{
		Dictionary<string, string?> settings = ServerFactory.ValidSettings();
		settings[HOOK + setting] = "secret:env:GOLDBULL_TEST_UNSET_SECRET";

		AssertRefused(settings, setting);
	}

	[Fact]
	public void ATokenOverPlainHttp_IsRefusedOutsideDevelopment()
	{
		Dictionary<string, string?> settings = ServerFactory.ValidSettings();
		settings[HOOK + "AllowInsecureTransport"] = "true";

		AssertRefused(settings, "AllowInsecureTransport");
	}

	[Fact]
	public async Task DeliveriesOverTheLimit_AreAskedToComeBack()
	{
		// 503, which the senders retry; a 429 would end the delivery for some of them.
		Dictionary<string, string?> settings = ServerFactory.ValidSettings();
		settings["OpsRotaPlus:WebhookRequestsPerAddressPerMinute"] = "2";
		using ServerFactory factory = new(settings);
		using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
		List<HttpStatusCode> answers = [];

		for (int index = 0; index < 3; index++)
		{
			using HttpRequestMessage delivery = Deliveries.Bearer("alertmanager", "{}", "wrong-token-0123456789abcdef0123456789");
			using HttpResponseMessage answer = await client.SendAsync(delivery, TestContext.Current.CancellationToken);
			answers.Add(answer.StatusCode);
		}

		Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.ServiceUnavailable], answers);
	}

	private static Dictionary<string, string?> Settings(string scheme)
	{
		Dictionary<string, string?> settings = ServerFactory.ValidSettings();
		settings[HOOK + "Scheme"] = scheme;
		if (scheme == "Basic")
		{
			settings[HOOK + "UserName"] = "alertmanager";
		}

		if (scheme == "HmacHeader")
		{
			settings[HOOK + "Hmac:Header"] = "X-Signature";
		}

		return settings;
	}

	private static void AssertStarts(Dictionary<string, string?> settings)
	{
		using ServerFactory factory = new(settings);

		Assert.NotNull(factory.Services);
	}

	private static void AssertRefused(Dictionary<string, string?> settings, string expected)
	{
		using ServerFactory factory = new(settings);

		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => factory.Services);

		Assert.Contains(expected, failure.Message, StringComparison.Ordinal);
	}
}

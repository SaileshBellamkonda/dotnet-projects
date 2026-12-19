// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves what the sends publish on the OpsRotaPlus meter and activity source, and that no recipient or secret is in it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The handlers and clients of a test live as long as the test.")]
public sealed class TwilioTelemetryTests
{
	private const string PHONE_NUMBER = "+15551234567";

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AnSms_IsCountedByItsOutcome(bool accepted)
	{
		OpsRotaPlusSmsNotificationService service = new(new StubRestClient("SM1", accepted), Options(), logger: null);
		using NotificationTelemetryRecorder telemetry = new();

		string? id = await service.SendSmsAsync(PHONE_NUMBER, "hello", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(accepted, id is not null);
		AssertOutcome(telemetry, "sms", accepted);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task APhoneCall_IsCountedByItsOutcome(bool accepted)
	{
		OpsRotaPlusPhoneCallNotificationService service = new(new StubRestClient("CA1", accepted), Options(), logger: null);
		using NotificationTelemetryRecorder telemetry = new();

		string? id = await service.MakePhoneCallAsync(PHONE_NUMBER, "hello", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(accepted, id is not null);
		AssertOutcome(telemetry, "phone_call", accepted);
	}

	private static void AssertOutcome(NotificationTelemetryRecorder telemetry, string channel, bool accepted)
	{
		if (accepted)
		{
			telemetry.AssertSent(channel, "twilio");
		}
		else
		{
			telemetry.AssertFailed(channel, "twilio", "rejected");
		}

		telemetry.AssertNoSecret(PHONE_NUMBER);
	}

	private static OpsRotaPlusTwilioOptions Options()
		=> new() { AccountSid = "ACplaceholder", AuthToken = "placeholder-auth-token", FromPhoneNumber = "+10000000000" };

	/// <summary>Answers every request with a queued or a failed resource.</summary>
	private sealed class StubRestClient(string sid, bool accepted) : ITwilioRestClient
	{
		public string AccountSid => "ACplaceholder";

		public string Region => string.Empty;

		public Twilio.Http.HttpClient HttpClient => throw new NotSupportedException();

		public Twilio.Http.Response Request(Twilio.Http.Request request)
			=> new(System.Net.HttpStatusCode.Created, $$"""{"sid":"{{sid}}","status":"{{(accepted ? "queued" : "failed")}}"}""");

		public Task<Twilio.Http.Response> RequestAsync(Twilio.Http.Request request) => Task.FromResult(Request(request));
	}
}

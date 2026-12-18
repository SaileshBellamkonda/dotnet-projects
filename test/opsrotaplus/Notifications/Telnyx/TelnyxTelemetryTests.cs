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
public sealed class TelnyxTelemetryTests
{
	private const string PHONE_NUMBER = "+15551234567";

	static TelnyxTelemetryTests() => TelnyxTestHandler.Install();

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AnSms_IsCountedByItsOutcome(bool accepted)
	{
		OpsRotaPlusSmsNotificationService service = new(new MessageService("placeholder-api-key"), Options(), logger: null);
		using NotificationTelemetryRecorder telemetry = new();

		Exception? error = await Record.ExceptionAsync(
			() => service.SendSmsAsync(accepted ? TelnyxTestHandler.ACCEPTED_NUMBER : PHONE_NUMBER, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		AssertOutcome(telemetry, "sms", accepted, error);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task APhoneCall_IsCountedByItsOutcome(bool accepted)
	{
		OpsRotaPlusPhoneCallNotificationService service = new(new CallControlDialService("placeholder-api-key"), Options(), logger: null);
		using NotificationTelemetryRecorder telemetry = new();

		Exception? error = await Record.ExceptionAsync(
			() => service.MakePhoneCallAsync(accepted ? TelnyxTestHandler.ACCEPTED_NUMBER : PHONE_NUMBER, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		AssertOutcome(telemetry, "phone_call", accepted, error);
	}

	private static void AssertOutcome(NotificationTelemetryRecorder telemetry, string channel, bool accepted, Exception? error)
	{
		Assert.Equal(accepted, error is null);

		if (accepted)
		{
			telemetry.AssertSent(channel, "telnyx");
		}
		else
		{
			telemetry.AssertFailed(channel, "telnyx", "other");
		}

		telemetry.AssertNoSecret(PHONE_NUMBER, TelnyxTestHandler.ACCEPTED_NUMBER);
	}

	private static OpsRotaPlusTelnyxOptions Options()
		=> new() { ApiKey = "placeholder-api-key", FromPhoneNumber = "+10000000000", ConnectionId = "placeholder-connection-id", WebhookUrl = "https://example.invalid/webhook" };
}

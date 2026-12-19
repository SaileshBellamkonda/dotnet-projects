// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using Newtonsoft.Json;

using Vonage;
using Vonage.Messaging;
using Vonage.Request;
using Vonage.Voice;

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves what the sends publish on the OpsRotaPlus meter and activity source, and that no recipient or secret is in it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The handlers and clients of a test live as long as the test.")]
public sealed class VonageTelemetryTests
{
	private const string PHONE_NUMBER = "+15551234567";

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AnSms_IsCountedByItsOutcome(bool accepted)
	{
		VonageClient client = new(Credentials.FromApiKeyAndSecret("placeholder-api-key", "placeholder-api-secret"));
		Stub<ISmsClient>(client, nameof(VonageClient.SmsClient), Task.FromResult(JsonConvert.DeserializeObject<SendSmsResponse>(
			accepted ? """{"messages":[{"status":"0","message-id":"message-1"}]}""" : """{"messages":[{"status":"4"}]}""")!));
		OpsRotaPlusSmsNotificationService service = new(client, Options(), logger: null);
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
		VonageClient client = new(Credentials.FromAppIdAndPrivateKey("placeholder-application-id", "placeholder-private-key"));
		Stub<IVoiceClient>(client, nameof(VonageClient.VoiceClient), Task.FromResult(JsonConvert.DeserializeObject<CallResponse>(accepted ? """{"uuid":"call-1"}""" : "{}")!));
		OpsRotaPlusPhoneCallNotificationService service = new(client, Options(), logger: null);
		using NotificationTelemetryRecorder telemetry = new();

		string? id = await service.MakePhoneCallAsync(PHONE_NUMBER, "hello", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(accepted, id is not null);
		AssertOutcome(telemetry, "phone_call", accepted);
	}

	private static void AssertOutcome(NotificationTelemetryRecorder telemetry, string channel, bool accepted)
	{
		if (accepted)
		{
			telemetry.AssertSent(channel, "vonage");
		}
		else
		{
			telemetry.AssertFailed(channel, "vonage", "rejected");
		}

		telemetry.AssertNoSecret(PHONE_NUMBER);
	}

	private static OpsRotaPlusVonageOptions Options()
		=> new()
		{
			ApiKey = "placeholder-api-key",
			ApiSecret = "placeholder-api-secret",
			ApplicationId = "placeholder-application-id",
			ApplicationPrivateKey = "placeholder-private-key",
			FromPhoneNumber = "+10000000000",
		};

	// The SDK takes no replacement client, and the setters are not public.
	private static void Stub<T>(VonageClient client, string property, object answer)
		where T : class
	{
		T stub = DispatchProxy.Create<T, AnsweringClient>();
		((AnsweringClient)(object)stub).Answer = answer;
		typeof(VonageClient).GetProperty(property)!.SetValue(client, stub);
	}

	/// <summary>Answers every member with one value. Not sealed: the dispatch proxy derives from it.</summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy.Create instantiates a type derived from it.")]
	[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "DispatchProxy.Create derives from the type, so it cannot be sealed.")]
	private class AnsweringClient : DispatchProxy
	{
		public object? Answer { get; set; }

		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Answer;
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text;

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves what the sends publish on the OpsRotaPlus meter and activity source, and that no recipient or secret is in it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The handlers and clients of a test live as long as the test.")]
public sealed class SinchTelemetryTests
{
	private const string PHONE_NUMBER = "+15551234567";

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AnSms_IsCountedByItsOutcome(bool accepted)
	{
		OpsRotaPlusSmsNotificationService service = new(Client(accepted), Options(), logger: null);
		using NotificationTelemetryRecorder telemetry = new();

		Exception? error = await Record.ExceptionAsync(() => service.SendSmsAsync(PHONE_NUMBER, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		AssertOutcome(telemetry, "sms", accepted, error);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task APhoneCall_IsCountedByItsOutcome(bool accepted)
	{
		OpsRotaPlusPhoneCallNotificationService service = new(Client(accepted), Options(), logger: null);
		using NotificationTelemetryRecorder telemetry = new();

		Exception? error = await Record.ExceptionAsync(() => service.MakePhoneCallAsync(PHONE_NUMBER, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		AssertOutcome(telemetry, "phone_call", accepted, error);
	}

	private static void AssertOutcome(NotificationTelemetryRecorder telemetry, string channel, bool accepted, Exception? error)
	{
		Assert.Equal(accepted, error is null);

		if (accepted)
		{
			telemetry.AssertSent(channel, "sinch");
		}
		else
		{
			telemetry.AssertFailed(channel, "sinch", "other");
		}

		telemetry.AssertNoSecret(PHONE_NUMBER);
	}

	private static OpsRotaPlusSinchOptions Options()
		=> new()
		{
			ProjectId = "placeholder-project-id",
			KeyId = "placeholder-key-id",
			KeySecret = "placeholder-key-secret",
			ApplicationKey = "placeholder-application-key",
			ApplicationSecret = "cGxhY2Vob2xkZXItYXBwbGljYXRpb24tc2VjcmV0",
			FromPhoneNumber = "+10000000000",
		};

	private static SinchClient Client(bool accepted)
		=> new("placeholder-project-id", "placeholder-key-id", "placeholder-key-secret", options => options.HttpClient = new HttpClient(new StubHandler(accepted)));

	/// <summary>Grants a token, and accepts or refuses every send.</summary>
	private sealed class StubHandler(bool accepted) : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			string path = request.RequestUri!.AbsolutePath;
			bool token = path.Contains("oauth2", StringComparison.Ordinal);
			string body = token
				? """{"access_token":"token","expires_in":3600,"token_type":"bearer"}"""
				: path.Contains("batches", StringComparison.Ordinal)
					? """{"id":"batch-1","type":"mt_text","to":["+15551234567"],"body":"hello","from":"+10000000000"}"""
					: """{"callId":"call-1"}""";

			return Task.FromResult(new HttpResponseMessage(token || accepted ? HttpStatusCode.OK : HttpStatusCode.BadRequest)
			{
				Content = new StringContent(body, Encoding.UTF8, "application/json"),
				RequestMessage = request,
			});
		}
	}
}

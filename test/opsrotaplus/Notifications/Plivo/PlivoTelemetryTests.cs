// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Plivo.Client;
using Plivo.Http;

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves what the sends publish on the OpsRotaPlus meter and activity source, and that no recipient or secret is in it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The handlers and clients of a test live as long as the test.")]
public sealed class PlivoTelemetryTests
{
	private const string PHONE_NUMBER = "+15551234567";

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AnSms_IsCountedByItsOutcome(bool accepted)
	{
		OpsRotaPlusSmsNotificationService service = new(Api(accepted), Options(), logger: null);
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
		OpsRotaPlusPhoneCallNotificationService service = new(Api(accepted), Options(), logger: null);
		using NotificationTelemetryRecorder telemetry = new();

		string? id = await service.MakePhoneCallAsync(PHONE_NUMBER, "hello", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(accepted, id is not null);
		AssertOutcome(telemetry, "phone_call", accepted);
	}

	private static void AssertOutcome(NotificationTelemetryRecorder telemetry, string channel, bool accepted)
	{
		if (accepted)
		{
			telemetry.AssertSent(channel, "plivo");
		}
		else
		{
			telemetry.AssertFailed(channel, "plivo", "rejected");
		}

		telemetry.AssertNoSecret(PHONE_NUMBER);
	}

	private static OpsRotaPlusPlivoOptions Options()
		=> new() { AuthId = "placeholder-auth-id", AuthToken = "placeholder-auth-token", FromPhoneNumber = "+10000000000", AnswerUrl = "https://example.invalid/answer" };

	private static PlivoApi Api(bool accepted)
	{
		PlivoApi api = new("placeholder-auth-id", "placeholder-auth-token");
		api.Client._client = new StubClient(accepted);

		return api;
	}

	/// <summary>Answers a create request with an identifier, or with none.</summary>
	private sealed class StubClient(bool accepted) : IHttpClient
	{
		public Task<PlivoResponse<T>> SendRequest<T>(string method, string uri, Dictionary<string, object> data, Dictionary<string, string> filesToUpload)
			where T : new()
		{
			T answer = new();

			if (accepted && answer is Plivo.Resource.Message.MessageCreateResponse message)
			{
				message.MessageUuid = ["message-1"];
			}

			// The call resource reads its answer from the body, not from the object.
			string body = $$"""{"api_id":"api-1","message":"answered","request_uuid":"{{(accepted ? "request-1" : string.Empty)}}"}""";

			return Task.FromResult(new PlivoResponse<T>(202, [], body, answer, null!));
		}

		public string AsQueryString(IEnumerable<KeyValuePair<string, object>> data) => string.Empty;
	}
}

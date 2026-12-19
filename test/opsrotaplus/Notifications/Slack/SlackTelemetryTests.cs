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
public sealed class SlackTelemetryTests
{
	private const string CHANNEL = "C0123456789";

	[Theory]
	[InlineData("""{ "ok": true }""", true)]
	[InlineData("""{ "ok": false, "error": "channel_not_found" }""", false)]
	public async Task AMessage_IsCountedByItsOutcome(string answer, bool accepted)
	{
		using HttpClient httpClient = new(new StubHandler(HttpStatusCode.OK, answer)) { BaseAddress = new Uri("https://slack.example.invalid/") };
		OpsRotaPlusSlackNotificationService service = new(SlackJsonClient.On(httpClient), new OpsRotaPlusSlackOptions { BotToken = "xoxb-secret" }, logger: null);
		using NotificationTelemetryRecorder telemetry = new();

		Assert.Equal(accepted, await service.SendSlackMessageAsync(CHANNEL, "hello", TestContext.Current.CancellationToken).ConfigureAwait(true));

		if (accepted)
		{
			telemetry.AssertSent("slack", "slack");
		}
		else
		{
			telemetry.AssertFailed("slack", "slack", "rejected");
		}

		telemetry.AssertNoSecret(CHANNEL, "xoxb-secret");
	}

	/// <summary>Answers every request with one status and body.</summary>
	private sealed class StubHandler(HttpStatusCode status, string body = "{}") : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			=> Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json"), RequestMessage = request });
	}
}

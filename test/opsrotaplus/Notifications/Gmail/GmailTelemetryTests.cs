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
public sealed class GmailTelemetryTests
{
	private const string RECIPIENT = "jsmith@example.com";

	[Theory]
	[InlineData(HttpStatusCode.OK, true)]
	[InlineData(HttpStatusCode.BadRequest, false)]
	public async Task ASend_IsCountedByItsOutcome(HttpStatusCode status, bool accepted)
	{
		using GmailService client = new(new BaseClientService.Initializer { HttpClientFactory = new StubFactory(new StubHandler(status)), ApplicationName = "OpsRotaPlus.Tests" });
		OpsRotaPlusEmailNotificationService service = new(client, new OpsRotaPlusGmailOptions { ServiceAccountEmail = "a@example.invalid", PrivateKey = "unused", SenderEmail = "notifications@example.invalid" }, logger: null);
		using NotificationTelemetryRecorder telemetry = new();

		Exception? error = await Record.ExceptionAsync(() => service.SendEmailAsync(RECIPIENT, "subject", "body", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal(accepted, error is null);

		if (accepted)
		{
			telemetry.AssertSent("email", "gmail");
		}
		else
		{
			telemetry.AssertFailed("email", "gmail", "other");
		}

		telemetry.AssertNoSecret(RECIPIENT);
	}

	private sealed class StubFactory(HttpMessageHandler handler) : Google.Apis.Http.HttpClientFactory
	{
		protected override HttpMessageHandler CreateHandler(Google.Apis.Http.CreateHttpClientArgs args) => handler;
	}

	/// <summary>Answers every request with one status and body.</summary>
	private sealed class StubHandler(HttpStatusCode status, string body = "{}") : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			=> Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json"), RequestMessage = request });
	}
}

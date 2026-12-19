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
public sealed class WebhookTelemetryTests
{
	private const string URL = "https://hooks.example.test/services/T000/SECRET";

	[Theory]
	[InlineData(HttpStatusCode.OK, true)]
	[InlineData(HttpStatusCode.InternalServerError, false)]
	public async Task ADelivery_IsCountedByItsOutcome_AndTheUrlIsNowhereInIt(HttpStatusCode status, bool accepted)
	{
		using HttpClient httpClient = new(new StubHandler(status));
		OpsRotaPlusWebhookNotificationService service = new(httpClient, logger: null, webhookOptions: new() { AllowedHosts = { "hooks.example.test" } });
		using NotificationTelemetryRecorder telemetry = new();

		Exception? error = await Record.ExceptionAsync(() => service.SendWebhookAsync(URL, "{}", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal(accepted, error is null);

		if (accepted)
		{
			telemetry.AssertSent("webhook", "webhook");
		}
		else
		{
			telemetry.AssertFailed("webhook", "webhook", "other");
		}

		telemetry.AssertNoSecret(URL, "SECRET", "hooks.example.test");
	}

	[Fact]
	public async Task ACancelledDelivery_IsCountedAsCancelled()
	{
		using HttpClient httpClient = new(new FailingHandler(new TaskCanceledException()));
		OpsRotaPlusWebhookNotificationService service = new(httpClient, logger: null, webhookOptions: new() { AllowedHosts = { "hooks.example.test" } });
		using NotificationTelemetryRecorder telemetry = new();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.SendWebhookAsync(URL, "{}", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		telemetry.AssertFailed("webhook", "webhook", "cancelled");
	}

	[Fact]
	public async Task ADeliveryThatTimesOut_IsCountedAsATimeout()
	{
		// What HttpClient throws when its own timeout passes.
		using HttpClient httpClient = new(new FailingHandler(new TaskCanceledException("Timed out.", new TimeoutException())));
		OpsRotaPlusWebhookNotificationService service = new(httpClient, logger: null, webhookOptions: new() { AllowedHosts = { "hooks.example.test" } });
		using NotificationTelemetryRecorder telemetry = new();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.SendWebhookAsync(URL, "{}", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		telemetry.AssertFailed("webhook", "webhook", "timeout");
	}

	private sealed class FailingHandler(Exception error) : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			=> Task.FromException<HttpResponseMessage>(error);
	}

	/// <summary>Answers every request with one status and body.</summary>
	private sealed class StubHandler(HttpStatusCode status, string body = "{}") : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			=> Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json"), RequestMessage = request });
	}
}

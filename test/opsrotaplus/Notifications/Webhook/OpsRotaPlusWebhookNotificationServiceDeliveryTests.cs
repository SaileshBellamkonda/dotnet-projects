// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves what <see cref="OpsRotaPlusWebhookNotificationService.SendWebhookAsync"/> puts on the wire and how it reads the
/// answer, against an in-process handler instead of a network.
/// </summary>
/// <remarks>
/// The input validation is in <see cref="OpsRotaPlusWebhookNotificationServiceTests"/>. The handler answers at once and
/// records the request, so nothing leaves the process.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusWebhookNotificationServiceDeliveryTests
{
	private const string URL = "https://hooks.example.test/services/T000/SECRET";
	private const string PAYLOAD = """{ "event": "triggered" }""";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendWebhookAsync_WhenTheEndpointAccepts_PostsThePayloadAsJsonToTheUrl_AndReturnsTrue()
	{
		using RecordingHandler handler = new(HttpStatusCode.OK);
		using HttpClient httpClient = new(handler);
		OpsRotaPlusWebhookNotificationService service = new(httpClient, NullLogger<OpsRotaPlusWebhookNotificationService>.Instance, webhookOptions: new() { AllowedHosts = { "hooks.example.test" } });

		bool sent = await service.SendWebhookAsync(URL, PAYLOAD, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(sent);
		RecordedRequest request = Assert.Single(handler.Requests);
		Assert.Equal(HttpMethod.Post, request.Method);
		Assert.Equal(URL, request.Uri?.AbsoluteUri);
		Assert.Equal("application/json", request.ContentType);
		Assert.Equal(PAYLOAD, request.Body);
	}

	[Theory]
	[InlineData(HttpStatusCode.BadRequest)]
	[InlineData(HttpStatusCode.Unauthorized)]
	[InlineData(HttpStatusCode.InternalServerError)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendWebhookAsync_WhenTheEndpointRefuses_ThrowsAndDoesNotReportSuccess(HttpStatusCode status)
	{
		using RecordingHandler handler = new(status);
		using HttpClient httpClient = new(handler);
		OpsRotaPlusWebhookNotificationService service = new(httpClient, NullLogger<OpsRotaPlusWebhookNotificationService>.Instance, webhookOptions: new() { AllowedHosts = { "hooks.example.test" } });

		HttpRequestException exception = await Assert.ThrowsAsync<HttpRequestException>(
			() => service.SendWebhookAsync(URL, PAYLOAD, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal(status, exception.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendWebhookAsync_WhenTheCallerCancels_StopsWithoutSending()
	{
		using RecordingHandler handler = new(HttpStatusCode.OK);
		using HttpClient httpClient = new(handler);
		OpsRotaPlusWebhookNotificationService service = new(httpClient, NullLogger<OpsRotaPlusWebhookNotificationService>.Instance, webhookOptions: new() { AllowedHosts = { "hooks.example.test" } });
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.SendWebhookAsync(URL, PAYLOAD, canceled.Token)).ConfigureAwait(true);

		Assert.Empty(handler.Requests);
	}

	private sealed record RecordedRequest(HttpMethod Method, Uri? Uri, string? ContentType, string? Body);

	/// <summary>Answers every request with one status and records what was sent.</summary>
	private sealed class RecordingHandler(HttpStatusCode status) : HttpMessageHandler
	{
		public List<RecordedRequest> Requests { get; } = [];

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			cancellationToken.ThrowIfCancellationRequested();

			string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			Requests.Add(new RecordedRequest(request.Method, request.RequestUri, request.Content?.Headers.ContentType?.MediaType, body));

			return new HttpResponseMessage(status);
		}
	}
}

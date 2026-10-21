// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves what <see cref="OpsRotaPlusTeamsNotificationService.SendTeamsMessageAsync"/> puts on the wire and how it reads the
/// answer, against an in-process handler instead of a network.
/// </summary>
/// <remarks>
/// The input validation and the channel lookup are in <see cref="OpsRotaPlusTeamsNotificationServiceTests"/>. The handler answers
/// at once and records the request, so nothing leaves the process.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusTeamsNotificationServiceDeliveryTests
{
	private const string CHANNEL = "oncall-alerts";
	private const string URL = "https://contoso.example.test/webhook/oncall";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendTeamsMessageAsync_WhenTheWebhookAccepts_PostsTheTextAsJsonToTheChannelsUrl_AndReturnsTrue()
	{
		using RecordingHandler handler = new(HttpStatusCode.OK);
		using HttpClient httpClient = new(handler);
		OpsRotaPlusTeamsNotificationService service = CreateService(httpClient);

		bool sent = await service.SendTeamsMessageAsync(CHANNEL, "Incident escalated to Tier 2.", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(sent);
		RecordedRequest request = Assert.Single(handler.Requests);
		Assert.Equal(HttpMethod.Post, request.Method);
		Assert.Equal(URL, request.Uri?.AbsoluteUri);
		Assert.Equal("application/json", request.ContentType);
		Assert.Equal("Incident escalated to Tier 2.", JsonNode.Parse(request.Body!)?["text"]?.GetValue<string>());
	}

	[Theory]
	[InlineData(HttpStatusCode.BadRequest)]
	[InlineData(HttpStatusCode.TooManyRequests)]
	[InlineData(HttpStatusCode.InternalServerError)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendTeamsMessageAsync_WhenTheWebhookRefuses_ThrowsAndDoesNotReportSuccess(HttpStatusCode status)
	{
		using RecordingHandler handler = new(status);
		using HttpClient httpClient = new(handler);
		OpsRotaPlusTeamsNotificationService service = CreateService(httpClient);

		HttpRequestException exception = await Assert.ThrowsAsync<HttpRequestException>(
			() => service.SendTeamsMessageAsync(CHANNEL, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal(status, exception.StatusCode);
	}

	private static OpsRotaPlusTeamsNotificationService CreateService(HttpClient httpClient)
	{
		OpsRotaPlusTeamsOptions options = new() { ChannelWebhookUrls = new Dictionary<string, string>(StringComparer.Ordinal) { [CHANNEL] = URL } };

		return new OpsRotaPlusTeamsNotificationService(httpClient, options, NullLogger<OpsRotaPlusTeamsNotificationService>.Instance);
	}

	private sealed record RecordedRequest(HttpMethod Method, Uri? Uri, string? ContentType, string? Body);

	/// <summary>Answers every request with one status and records what was sent.</summary>
	private sealed class RecordingHandler(HttpStatusCode status) : HttpMessageHandler
	{
		public List<RecordedRequest> Requests { get; } = [];

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			Requests.Add(new RecordedRequest(request.Method, request.RequestUri, request.Content?.Headers.ContentType?.MediaType, body));

			return new HttpResponseMessage(status);
		}
	}
}

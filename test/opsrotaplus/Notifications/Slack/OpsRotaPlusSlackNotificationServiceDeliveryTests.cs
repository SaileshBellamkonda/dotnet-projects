// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves what <see cref="OpsRotaPlusSlackNotificationService.SendSlackMessageAsync"/> puts on the wire and how it reads
/// Slack's answer, against an in-process handler instead of the Slack Web API.
/// </summary>
/// <remarks>
/// The input validation is in <see cref="OpsRotaPlusSlackNotificationServiceTests"/>. The handler answers at once and records
/// the request, so nothing leaves the process.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusSlackNotificationServiceDeliveryTests
{
	private const string TOKEN = "xoxb-placeholder";
	private const string CHANNEL = "C1234567890";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendSlackMessageAsync_WhenSlackAnswersOk_PostsTheChannelAndTextWithTheBotToken_AndReturnsTrue()
	{
		using RecordingHandler handler = new(HttpStatusCode.OK, """{ "ok": true }""");
		using HttpClient httpClient = new(handler) { BaseAddress = new Uri("https://slack.example.test") };
		OpsRotaPlusSlackNotificationService service = CreateService(httpClient);

		bool sent = await service.SendSlackMessageAsync(CHANNEL, "Incident escalated to Tier 2.", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(sent);
		RecordedRequest request = Assert.Single(handler.Requests);
		Assert.Equal(HttpMethod.Post, request.Method);
		Assert.Equal("/api/chat.postMessage", request.Uri?.AbsolutePath);
		Assert.Equal($"Bearer {TOKEN}", request.Authorization);
		JsonNode body = JsonNode.Parse(request.Body!)!;
		Assert.Equal(CHANNEL, body["channel"]?.GetValue<string>());
		Assert.Equal("Incident escalated to Tier 2.", body["text"]?.GetValue<string>());
	}

	[Theory]
	[InlineData("""{ "ok": false, "error": "channel_not_found" }""")]
	[InlineData("""{ "ok": false }""")]
	[InlineData("{}")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendSlackMessageAsync_WhenSlackAnswersNotOk_ReturnsFalse(string answer)
	{
		using RecordingHandler handler = new(HttpStatusCode.OK, answer);
		using HttpClient httpClient = new(handler) { BaseAddress = new Uri("https://slack.example.test") };
		OpsRotaPlusSlackNotificationService service = CreateService(httpClient);

		bool sent = await service.SendSlackMessageAsync(CHANNEL, "hello", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.False(sent);
	}

	[Theory]
	[InlineData(HttpStatusCode.TooManyRequests)]
	[InlineData(HttpStatusCode.InternalServerError)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendSlackMessageAsync_WhenTheHttpStatusIsNotASuccess_Throws(HttpStatusCode status)
	{
		using RecordingHandler handler = new(status, """{ "ok": true }""");
		using HttpClient httpClient = new(handler) { BaseAddress = new Uri("https://slack.example.test") };
		OpsRotaPlusSlackNotificationService service = CreateService(httpClient);

		HttpRequestException exception = await Assert.ThrowsAsync<HttpRequestException>(
			() => service.SendSlackMessageAsync(CHANNEL, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal(status, exception.StatusCode);
	}

	private static OpsRotaPlusSlackNotificationService CreateService(HttpClient httpClient)
	{
		IJsonHttpClient jsonHttpClient = SlackJsonClient.On(httpClient);

		return new OpsRotaPlusSlackNotificationService(jsonHttpClient, new OpsRotaPlusSlackOptions { BotToken = TOKEN }, NullLogger<OpsRotaPlusSlackNotificationService>.Instance);
	}

	private sealed record RecordedRequest(HttpMethod Method, Uri? Uri, string? Authorization, string? Body);

	/// <summary>Answers every request with one status and body and records what was sent.</summary>
	private sealed class RecordingHandler(HttpStatusCode status, string answer) : HttpMessageHandler
	{
		public List<RecordedRequest> Requests { get; } = [];

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			Requests.Add(new RecordedRequest(request.Method, request.RequestUri, request.Headers.Authorization?.ToString(), body));

			return new HttpResponseMessage(status) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
		}
	}
}

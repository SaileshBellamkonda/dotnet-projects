// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves <see cref="OpsRotaPlusSlackNotificationService.SendSlackMessageAsync"/> disposes the response of the Slack Web API.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusSlackResponseDisposalTests
{
	[Theory]
	[InlineData(HttpStatusCode.OK, """{ "ok": true }""")]
	[InlineData(HttpStatusCode.OK, """{ "ok": false, "error": "channel_not_found" }""")]
	[InlineData(HttpStatusCode.InternalServerError, "{}")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendSlackMessageAsync_DisposesTheResponse(HttpStatusCode status, string answer)
	{
		using TrackingContent content = new(answer);
		using TrackingHandler handler = new(status, content);
		using HttpClient httpClient = new(handler) { BaseAddress = new Uri("https://slack.example.test") };
		OpsRotaPlusSlackNotificationService service = new(SlackJsonClient.On(httpClient), new OpsRotaPlusSlackOptions { BotToken = "xoxb-placeholder" }, NullLogger<OpsRotaPlusSlackNotificationService>.Instance);

		_ = await Record.ExceptionAsync(() => service.SendSlackMessageAsync("C1234567890", "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.True(content.IsDisposed);
	}

	/// <summary>Content that records whether it was disposed, which disposing its response does.</summary>
	private sealed class TrackingContent(string answer) : StringContent(answer, Encoding.UTF8, "application/json")
	{
		public bool IsDisposed { get; private set; }

		/// <summary>Records the disposal that comes through the response; the test's own disposal runs after its assertion.</summary>
		protected override void Dispose(bool disposing)
		{
			IsDisposed = true;
			base.Dispose(disposing);
		}
	}

	/// <summary>Answers every request with one status and the tracked content.</summary>
	private sealed class TrackingHandler(HttpStatusCode status, HttpContent content) : HttpMessageHandler
	{
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			=> Task.FromResult(new HttpResponseMessage(status) { Content = content, RequestMessage = request });
	}
}

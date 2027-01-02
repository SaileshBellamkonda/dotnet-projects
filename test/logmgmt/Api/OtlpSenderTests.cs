// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text;
using System.Text.Json;

using GoldBull.LogMgmt.Api.Export;

namespace GoldBull.LogMgmt.Api;

/// <summary>Batch limits, retries and the answers of a receiver.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OtlpSenderTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Send_PostsJsonWithTheConfiguredHeadersAsync()
	{
		using Receiver receiver = new();

		LogExportSendResult result = await receiver.SendAsync(Entries(2));

		Assert.Equal((2, 2, 0L), (result.Consumed, result.Sent, result.Rejected));
		(Uri url, string contentType, string authorization, byte[] body) = Assert.Single(receiver.Requests);
		Assert.Equal(("https://collector.example/v1/logs", "application/json", "Bearer secret"), (url.ToString(), contentType, authorization));
		using JsonDocument json = JsonDocument.Parse(body);
		Assert.Equal(2, json.RootElement.GetProperty("resourceLogs")[0].GetProperty("scopeLogs")[0].GetProperty("logRecords").GetArrayLength());
	}

	[Fact]
	public async Task Send_ABatch_HoldsAtMost500EntriesAsync()
	{
		using Receiver receiver = new();

		LogExportSendResult result = await receiver.SendAsync(Entries(501));

		Assert.Equal((500, 500), (result.Consumed, result.Sent));
	}

	[Fact]
	public async Task Send_ABatch_HoldsAtMostOneMebibyteAndLeavesOutALargerEntryAsync()
	{
		using Receiver receiver = new();
		List<LogExportEntry> entries =
		[
			Large(1, 2 * 1024 * 1024),
			Large(2, 600 * 1024),
			Large(3, 600 * 1024),
		];

		LogExportSendResult result = await receiver.SendAsync(entries);

		Assert.Equal((2, 1, 1), (result.Consumed, result.Sent, result.FirstSent));
		Assert.Equal([entries[0].Record.Id], result.TooLarge);
		Assert.InRange(receiver.Requests[0].Body.Length, 1, 1024 * 1024);
	}

	// The first record of a batch has no comma before it.
	[Fact]
	public async Task Send_AnEntryThatFillsABatchExactly_IsSentAsync()
	{
		using Receiver receiver = new();
		int length = (1024 * 1024) - OtlpMapper.Head.Length - OtlpMapper.Tail.Length - OtlpMapper.Record(Large(1, 0)).Length;

		LogExportSendResult result = await receiver.SendAsync([Large(1, length), Large(2, 1)]);

		Assert.Equal((1, 1), (result.Consumed, result.Sent));
		Assert.Empty(result.TooLarge);
		Assert.Equal(1024 * 1024, receiver.Requests[0].Body.Length);
	}

	[Fact]
	public async Task Send_OnlyTooLargeEntries_SendsNothingAsync()
	{
		using Receiver receiver = new();

		LogExportSendResult result = await receiver.SendAsync([Large(1, 2 * 1024 * 1024)]);

		Assert.Equal((1, 0), (result.Consumed, result.Sent));
		Assert.Empty(receiver.Requests);
	}

	[Theory]
	[InlineData(HttpStatusCode.RequestTimeout)]
	[InlineData(HttpStatusCode.TooManyRequests)]
	[InlineData(HttpStatusCode.BadGateway)]
	[InlineData(HttpStatusCode.ServiceUnavailable)]
	[InlineData(HttpStatusCode.GatewayTimeout)]
	public async Task Send_RetryableStatus_IsSentAgainAfterTheAskedPauseAsync(HttpStatusCode status)
	{
		using Receiver receiver = new();
		receiver.Answers.Enqueue(() => RetryAfter(status, TimeSpan.Zero));

		LogExportSendResult result = await receiver.SendAsync(Entries(1));

		Assert.Equal(1, result.Sent);
		Assert.Equal(2, receiver.Requests.Count);
		Assert.Equal(receiver.Requests[0].Body, receiver.Requests[1].Body);
	}

	[Fact]
	public async Task Send_AFailedConnection_IsRetriedAsync()
	{
		using Receiver receiver = new();
		receiver.Answers.Enqueue(static () => throw new HttpRequestException("refused"));

		await receiver.SendAsync(Entries(1));

		Assert.Equal(2, receiver.Requests.Count);
	}

	[Fact]
	public async Task Send_ALongerPauseThanACallWaits_FailsAtOnceAsync()
	{
		using Receiver receiver = new();
		receiver.Answers.Enqueue(() => RetryAfter(HttpStatusCode.ServiceUnavailable, TimeSpan.FromHours(1)));

		await Assert.ThrowsAsync<LogExportException>(() => receiver.SendAsync(Entries(1)));

		Assert.Single(receiver.Requests);
	}

	[Fact]
	public async Task Send_AlwaysRetryable_GivesUpAfterFourAttemptsAsync()
	{
		using Receiver receiver = new();
		for (int i = 0; i < 6; i++)
		{
			receiver.Answers.Enqueue(() => RetryAfter(HttpStatusCode.BadGateway, TimeSpan.Zero));
		}

		await Assert.ThrowsAsync<LogExportException>(() => receiver.SendAsync(Entries(1)));

		Assert.Equal(4, receiver.Requests.Count);
	}

	[Theory]
	[InlineData(HttpStatusCode.MovedPermanently)]
	[InlineData(HttpStatusCode.BadRequest)]
	[InlineData(HttpStatusCode.Unauthorized)]
	[InlineData(HttpStatusCode.InternalServerError)]
	[InlineData(HttpStatusCode.Accepted)]
	public async Task Send_OtherStatus_FailsWithoutARetryAndWithoutSecretsAsync(HttpStatusCode status)
	{
		using Receiver receiver = new();
		receiver.Answers.Enqueue(() => new HttpResponseMessage(status) { Content = new StringContent("Bearer secret") });

		LogExportException exception = await Assert.ThrowsAsync<LogExportException>(() => receiver.SendAsync(Entries(1)));

		Assert.Single(receiver.Requests);
		Assert.DoesNotContain("secret", exception.ToString(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{\"partialSuccess\":{\"rejectedLogRecords\":\"2\",\"errorMessage\":\"too old\"}}", 2L, "too old")]
	[InlineData("{\"partialSuccess\":{\"rejectedLogRecords\":1}}", 1L, null)]
	[InlineData("{\"partialSuccess\":{\"errorMessage\":\"a warning\"}}", 0L, "a warning")]
	[InlineData("{}", 0L, null)]
	[InlineData("", 0L, null)]
	[InlineData("{\"partialSuccess\":{},\"later\":1}", 0L, null)]
	public async Task Send_PartialSuccess_IsCountedAndNotSentAgainAsync(string answer, long rejected, string? message)
	{
		using Receiver receiver = new();
		receiver.Answers.Enqueue(() => Ok(answer));

		LogExportSendResult result = await receiver.SendAsync(Entries(3));

		Assert.Equal((rejected, message), (result.Rejected, result.Message));
		Assert.Single(receiver.Requests);
	}

	[Theory]
	[InlineData("<html></html>", "text/html")]
	[InlineData("<html></html>", "application/json")]
	[InlineData("null", "application/json")]
	[InlineData("[]", "application/json")]
	[InlineData("{\"ok\":true}", "application/json")]
	[InlineData("{}", "text/plain")]
	[InlineData("", "text/plain")]
	[InlineData("", null)]
	public async Task Send_AnAnswerThatIsNotOtlp_FailsAsync(string answer, string? contentType)
	{
		using Receiver receiver = new();
		receiver.Answers.Enqueue(() => Ok(answer, contentType));

		await Assert.ThrowsAsync<LogExportException>(() => receiver.SendAsync(Entries(1)));
	}

	[Fact]
	public async Task Send_AReceiverThatDoesNotAnswerInTime_IsAskedAgainAsync()
	{
		using Receiver receiver = new();
		receiver.Answers.Enqueue(static () => throw new TaskCanceledException());

		LogExportSendResult result = await receiver.SendAsync(Entries(1));

		Assert.Equal((1, 2), (result.Sent, receiver.Requests.Count));
	}

	[Fact]
	public async Task Send_APauseNamedAsADate_IsWaitedForAsync()
	{
		using Receiver receiver = new();
		receiver.Answers.Enqueue(static () =>
		{
			HttpResponseMessage response = new(HttpStatusCode.TooManyRequests);
			response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(DateTimeOffset.UtcNow);

			return response;
		});

		LogExportSendResult result = await receiver.SendAsync(Entries(1));

		Assert.Equal((1, 2), (result.Sent, receiver.Requests.Count));
	}

	[Fact]
	public async Task Send_AnAnswerWithoutAContentType_IsRefusedAsync()
	{
		using Receiver receiver = new();
		receiver.Answers.Enqueue(static () => Ok("{}", contentType: null));

		await Assert.ThrowsAsync<LogExportException>(() => receiver.SendAsync(Entries(1)));
	}

	private static List<LogExportEntry> Entries(int count)
		=> [.. Enumerable.Range(1, count).Select(static number => OtlpMappingTests.Entry(OtlpMappingTests.Record() with { Id = new Guid(number, 0, 0, new byte[8]) }))];

	private static LogExportEntry Large(int number, int length)
		=> OtlpMappingTests.Entry(OtlpMappingTests.Record() with { Id = new Guid(number, 0, 0, new byte[8]), Message = new string('x', length) });

	private static HttpResponseMessage Ok(string body, string? contentType = "application/json")
	{
		ByteArrayContent content = new(Encoding.UTF8.GetBytes(body));
		if (contentType is not null)
		{
			content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType) { CharSet = "utf-8" };
		}

		return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
	}

	private static HttpResponseMessage RetryAfter(HttpStatusCode status, TimeSpan pause)
	{
		HttpResponseMessage response = new(status);
		response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(pause);

		return response;
	}

	// Answers with what is queued, then with success.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The sender disposes each response.")]
	private sealed class Receiver : HttpMessageHandler, IHttpClientFactory
	{
		public Queue<Func<HttpResponseMessage>> Answers { get; } = [];

		public List<(Uri Url, string ContentType, string Authorization, byte[] Body)> Requests { get; } = [];

		public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

		public Task<LogExportSendResult> SendAsync(IReadOnlyList<LogExportEntry> entries)
		{
			LogExportOptions options = new();
			LogExportDestination destination = new() { Url = new Uri("https://collector.example/v1/logs") };
			destination.Headers["Authorization"] = "Bearer secret";
			options.Destinations["siem"] = destination;

			return new OtlpLogExporter(this, options, TimeProvider.System).SendAsync("siem", entries, Token);
		}

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Requests.Add((
				request.RequestUri!,
				request.Content!.Headers.ContentType!.ToString(),
				request.Headers.Authorization!.ToString(),
				await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false)));

			return Answers.TryDequeue(out Func<HttpResponseMessage>? answer) ? answer() : Ok(string.Empty);
		}
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.Workflow.Internal;

namespace GoldBull.ServiceNow.Workflow.Steps;

/// <summary>
/// Verifies the ticket-dedup steps over the HTTP retry layer that the ServiceNow client registration installs: which requests are replayed,
/// how many attempts a step makes, what it reports when the retries run out, and how a cancellation ends the work.
/// </summary>
/// <remarks>
/// <para>
/// Every test goes through the real registration with the layer on (<c>httpRetry: true</c> of <see cref="ServiceNowTestHost"/>), which keeps the
/// production rules and defaults (3 retries after the first attempt, replay of GET on a transport failure, 408, 429 and 5xx, replay of other methods
/// on 429 only) and sets the delay to zero, so the suite never waits.
/// </para>
/// <para>
/// A script plays its responses in order, one per request that reaches the stub, and its last response repeats, so a one-response script is a
/// persistent failure.
/// </para>
/// <para>
/// The timeout tests set a real, short <see cref="HttpClient.Timeout"/> and answer with a long <c>Retry-After</c>: the retry layer then waits, and the timeout fires during the wait,
/// as it does in production when ServiceNow keeps asking the caller to come back later.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowTicketDedupHttpRetryTests
{
	private const string SHORT_DESCRIPTION_RULE = """{"==":[{"var":"primary.short_description"},{"var":"candidate.short_description"}]}""";

	private const string SERVER_SECRET = "secret-server-detail";

	private static Func<RecordedRequest, HttpResponseMessage> Script(params Func<HttpResponseMessage>[] responses)
	{
		int next = -1;
		return _ => responses[Math.Min(Interlocked.Increment(ref next), responses.Length - 1)]();
	}

	private static HttpResponseMessage Status(HttpStatusCode statusCode, string? retryAfter = null)
	{
		HttpResponseMessage response = StubServiceNowHandler.Json(statusCode, $$"""{"error":{"message":"{{SERVER_SECRET}}","detail":null},"status":"failure"}""");
		if (retryAfter is not null)
		{
			response.Headers.TryAddWithoutValidation("Retry-After", retryAfter);
		}

		return response;
	}

	private static HttpResponseMessage TwoEqualTickets() => ServiceNowRows.Result(ServiceNowRows.Ticket(1, "disk full"), ServiceNowRows.Ticket(2, "disk full"));

	private static HttpResponseMessage Updated() => StubServiceNowHandler.Json(HttpStatusCode.OK, """{"result":{"sys_id":"x","number":"INC0000002"}}""");

	private static HttpResponseMessage TransportFailure() => throw new HttpRequestException("connection refused");

	private static TicketDuplicateFindRequestV1 FindRequest(int maxTicketsPerGroup = 500)
		=> new("incident", ["Service Desk"], TicketComparisonRules.Parse(SHORT_DESCRIPTION_RULE)) { MaxTicketsPerGroup = maxTicketsPerGroup };

	private static TicketDuplicateResolveRequestV1 ResolveRequest()
		=> new(
			"incident",
			[new TicketDuplicateResolveItemV1(
				new TicketRecordV1(ServiceNowRows.Number(2), ServiceNowRows.SysId(2), "Group B"),
				new TicketRecordV1(ServiceNowRows.Number(1), ServiceNowRows.SysId(1), "Group A"))],
			new TicketResolutionV1(new Dictionary<string, string> { ["state"] = "7", ["close_notes"] = "Duplicate of {primary.id}" }));

	#region Find

	/// <summary>
	/// Verifies that a query that meets 503 twice is replayed and then returns the rows: three requests, no failure.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenTheQuerySees503ThenOk_ReturnsTheRows()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(Script(() => Status(HttpStatusCode.ServiceUnavailable), () => Status(HttpStatusCode.ServiceUnavailable), TwoEqualTickets), httpRetry: true);

		// Act
		TicketDuplicateFindResultV1 result = await host.Steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(3, host.Handler.Requests.Count);
		Assert.All(host.Handler.Requests, static call => Assert.Equal(HttpMethod.Get, call.Method));
		Assert.Equal(2, Assert.Single(result.Groups).Fetched);
		Assert.Equal(["Service Desk:INC0000001>Service Desk:INC0000002"], TicketTestData.Flatten(result));
		Assert.Equal(1, host.Meters.Total("step.servicenow_ticket_dedup.query.runs"));
		Assert.Equal(0, host.Meters.Total("step.servicenow_ticket_dedup.query.failures"));
		Assert.DoesNotContain(host.Logger.Entries, static entry => entry.Level >= LogLevel.Warning);
	}

	/// <summary>
	/// Verifies that every transient status is replayed for a query.
	/// </summary>
	/// <param name="status">The transient status.</param>
	[Theory]
	[InlineData(HttpStatusCode.RequestTimeout)]
	[InlineData(HttpStatusCode.InternalServerError)]
	[InlineData(HttpStatusCode.BadGateway)]
	[InlineData(HttpStatusCode.ServiceUnavailable)]
	[InlineData(HttpStatusCode.GatewayTimeout)]
	public async Task FindDuplicatesV1Async_WhenTheQuerySeesATransientStatusThenOk_IsReplayedOnce(HttpStatusCode status)
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(Script(() => Status(status), TwoEqualTickets), httpRetry: true);

		// Act
		TicketDuplicateFindResultV1 result = await host.Steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, host.Handler.Requests.Count);
		Assert.Equal(2, Assert.Single(result.Groups).Fetched);
	}

	/// <summary>
	/// Verifies that a status that retrying cannot change is not replayed: a client error ends the query at once.
	/// </summary>
	/// <param name="status">The client error.</param>
	[Theory]
	[InlineData(HttpStatusCode.BadRequest)]
	[InlineData(HttpStatusCode.Unauthorized)]
	[InlineData(HttpStatusCode.Forbidden)]
	public async Task FindDuplicatesV1Async_WhenTheQuerySeesAClientError_IsNotReplayed(HttpStatusCode status)
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(Script(() => Status(status), TwoEqualTickets), httpRetry: true);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Single(host.Handler.Requests);
		Assert.Contains($"HTTP {(int)status}", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a persistent 503 ends after the first attempt and three retries, and that the step then fails as a caller or configuration
	/// failure: the exception inside is an <see cref="InvalidOperationException"/>, which the workflow does not retry on top of the HTTP retries.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenServiceNowKeepsAnswering503_FailsAfterFourRequestsAsACallerOrConfigFailure()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(Script(() => Status(HttpStatusCode.ServiceUnavailable)), httpRetry: true);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(4, host.Handler.Requests.Count);
		Assert.IsType<InvalidOperationException>(failure.InnerException);
		Assert.Contains("HTTP 503", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SERVER_SECRET, failure.Message, StringComparison.Ordinal);
		FailureDetails details = Assert.IsType<FailureDetails>(failure.FailureDetails);
		Assert.Equal(typeof(InvalidOperationException).FullName, details.ErrorType);
		Assert.Equal(FailureCategory.CallerOrConfig, details.Category);
		Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(details));
		Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(failure));
		Assert.Equal(1, host.Meters.Total("step.servicenow_ticket_dedup.query.runs"));
		Assert.Equal(1, host.Meters.Total("step.servicenow_ticket_dedup.query.failures"));
		(LogLevel level, string message, _) = Assert.Single(host.Logger.Entries);
		Assert.Equal(LogLevel.Warning, level);
		Assert.Contains("Status=503", message, StringComparison.Ordinal);
		Assert.DoesNotContain(SERVER_SECRET, host.Logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a 429 with a <c>Retry-After</c> header is replayed.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenTheQuerySees429WithRetryAfter_IsReplayed()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(Script(() => Status(HttpStatusCode.TooManyRequests, retryAfter: "0"), TwoEqualTickets), httpRetry: true);

		// Act
		TicketDuplicateFindResultV1 result = await host.Steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, host.Handler.Requests.Count);
		Assert.Equal(2, Assert.Single(result.Groups).Fetched);
		Assert.Equal(0, host.Meters.Total("step.servicenow_ticket_dedup.query.failures"));
	}

	/// <summary>
	/// Verifies that a transport failure on a query is replayed by the HTTP layer and the query then succeeds.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenTheTransportFailsTwiceThenOk_ReturnsTheRows()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(Script(TransportFailure, TransportFailure, TwoEqualTickets), httpRetry: true);

		// Act
		TicketDuplicateFindResultV1 result = await host.Steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(3, host.Handler.Requests.Count);
		Assert.Equal(2, Assert.Single(result.Groups).Fetched);
	}

	/// <summary>
	/// Verifies that a transport failure that outlasts the retries (four failures: the attempt and three retries) surfaces as an
	/// <see cref="HttpRequestException"/> classified as transient, which the workflow may retry.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenTheTransportKeepsFailing_SurfacesAsATransientHttpRequestException()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(Script(TransportFailure, TransportFailure, TransportFailure, TransportFailure, TwoEqualTickets), httpRetry: true);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(4, host.Handler.Requests.Count);
		Assert.IsType<HttpRequestException>(failure.InnerException);
		FailureDetails details = Assert.IsType<FailureDetails>(failure.FailureDetails);
		Assert.Equal(typeof(HttpRequestException).FullName, details.ErrorType);
		Assert.Equal(FailureCategory.Transient, details.Category);
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(details));
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(failure));
		Assert.Equal(1, host.Meters.Total("step.servicenow_ticket_dedup.query.failures"));
		(LogLevel level, _, Exception? exception) = Assert.Single(host.Logger.Entries);
		Assert.Equal(LogLevel.Error, level);
		Assert.IsType<HttpRequestException>(exception);
	}

	/// <summary>
	/// Verifies that each page of a long query is retried on its own: a 503 on the second page is replayed at the same offset, and the rows of the
	/// first page are not read again.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenTheSecondPageSees503ThenOk_ContinuesAtTheSameOffset()
	{
		// Arrange
		int served = 0;
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(
			request =>
			{
				int offset = int.Parse(request.Parameter("sysparm_offset")!, CultureInfo.InvariantCulture);
				int limit = int.Parse(request.Parameter("sysparm_limit")!, CultureInfo.InvariantCulture);
				if (offset == 200 && Interlocked.Increment(ref served) == 1)
				{
					return Status(HttpStatusCode.ServiceUnavailable);
				}

				return ServiceNowRows.Result([.. Enumerable.Range(offset + 1, limit).Select(index => ServiceNowRows.Ticket(index, $"unique {index}"))]);
			},
			httpRetry: true);

		// Act
		TicketDuplicateFindResultV1 result = await host.Steps.FindDuplicatesV1Async(FindRequest(maxTicketsPerGroup: 399), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(
			[("0", "200"), ("200", "200"), ("200", "200")],
			host.Handler.Requests.Select(static call => (call.Parameter("sysparm_offset")!, call.Parameter("sysparm_limit")!)));
		Assert.Equal(399, Assert.Single(result.Groups).Fetched);
	}

	#endregion

	#region Resolve

	/// <summary>
	/// Verifies that the update of a ticket is not replayed after a 503: the update may already have been applied, so there is exactly one
	/// request and the ticket's outcome is Failed.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenTheUpdateSees503_IsNotReplayedAndReportsFailed()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(Script(() => Status(HttpStatusCode.ServiceUnavailable), Updated), httpRetry: true);

		// Act
		TicketDuplicateResolveResultV1 result = await host.Steps.ResolveDuplicatesV1Async(ResolveRequest(), TestContext.Current.CancellationToken);

		// Assert
		RecordedRequest call = Assert.Single(host.Handler.Requests);
		Assert.Equal(HttpMethod.Patch, call.Method);
		TicketResolveOutcomeV1 outcome = Assert.Single(result.Outcomes);
		Assert.Equal(TicketResolveStatus.Failed, outcome.Status);
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, outcome.ErrorCode);
		Assert.Contains("HTTP 503", outcome.Error, StringComparison.Ordinal);
		Assert.DoesNotContain(SERVER_SECRET, outcome.Error, StringComparison.Ordinal);
		Assert.Equal(1, host.Meters.Total("step.servicenow_ticket_dedup.resolve.failures"));
	}

	/// <summary>
	/// Verifies that the update of a ticket is not replayed after a transport failure either: the request may have reached ServiceNow.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenTheTransportFails_IsNotReplayedAndReportsFailed()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(Script(TransportFailure, Updated), httpRetry: true);

		// Act
		TicketDuplicateResolveResultV1 result = await host.Steps.ResolveDuplicatesV1Async(ResolveRequest(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Single(host.Handler.Requests);
		Assert.Equal(TicketResolveStatus.Failed, Assert.Single(result.Outcomes).Status);
	}

	/// <summary>
	/// Verifies that an update that ServiceNow rejected with 429 is replayed, with the same body, because it was refused before it was processed.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenTheUpdateSees429ThenOk_IsReplayedWithTheSameBody()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(Script(() => Status(HttpStatusCode.TooManyRequests, retryAfter: "0"), Updated), httpRetry: true);

		// Act
		TicketDuplicateResolveResultV1 result = await host.Steps.ResolveDuplicatesV1Async(ResolveRequest(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, host.Handler.Requests.Count);
		Assert.All(host.Handler.Requests, static call => Assert.Equal(HttpMethod.Patch, call.Method));
		Assert.Equal(host.Handler.Requests[0].Body, host.Handler.Requests[1].Body);
		Assert.Contains("Duplicate of INC0000001", host.Handler.Requests[0].Body, StringComparison.Ordinal);
		Assert.Equal(TicketResolveStatus.Resolved, Assert.Single(result.Outcomes).Status);
		Assert.Equal(0, host.Meters.Total("step.servicenow_ticket_dedup.resolve.failures"));
	}

	/// <summary>
	/// Verifies that a persistent 429 on an update ends after the first attempt and three retries, and the ticket is reported Failed.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenServiceNowKeepsAnswering429_StopsAfterFourRequestsAndReportsFailed()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(Script(() => Status(HttpStatusCode.TooManyRequests, retryAfter: "0")), httpRetry: true);

		// Act
		TicketDuplicateResolveResultV1 result = await host.Steps.ResolveDuplicatesV1Async(ResolveRequest(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(4, host.Handler.Requests.Count);
		TicketResolveOutcomeV1 outcome = Assert.Single(result.Outcomes);
		Assert.Equal(TicketResolveStatus.Failed, outcome.Status);
		Assert.Contains("HTTP 429", outcome.Error, StringComparison.Ordinal);
	}

	#endregion

	#region HTTP timeout

	/// <summary>
	/// Verifies that an <see cref="HttpClient.Timeout"/> that elapses during the wait for a <c>Retry-After</c> of the retry layer fails the find as a transient timeout, which the workflow may
	/// retry: the timeout bounds the whole retry sequence, and the step is not cancelled, so the cancellation the client raises is a failure and not a cancellation.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenHttpClientTimeoutElapsesDuringARetryAfterWait_FailsAsATransientTimeout()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(Script(() => Status(HttpStatusCode.ServiceUnavailable, retryAfter: "5")), httpRetry: true, httpClientTimeout: TimeSpan.FromMilliseconds(300));
		Stopwatch stopwatch = Stopwatch.StartNew();

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken));
		stopwatch.Stop();

		// Assert
		TimeoutException timeout = Assert.IsType<TimeoutException>(failure.InnerException);
		Assert.IsType<TaskCanceledException>(timeout.InnerException);
		FailureDetails details = Assert.IsType<FailureDetails>(failure.FailureDetails);
		Assert.Equal(FailureCategory.Transient, details.Category);
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(details));
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(failure));
		Assert.DoesNotContain(SERVER_SECRET, failure.Message, StringComparison.Ordinal);
		Assert.Single(host.Handler.Requests);
		Assert.Equal(1, host.Meters.Total("step.servicenow_ticket_dedup.query.failures"));
		(LogLevel level, _, Exception? exception) = Assert.Single(host.Logger.Entries);
		Assert.Equal(LogLevel.Error, level);
		Assert.IsType<TaskCanceledException>(exception);
		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(4), $"The find took {stopwatch.Elapsed}, so the 5 s Retry-After was waited out instead of cut short by the timeout.");
	}

	/// <summary>
	/// Verifies that an <see cref="HttpClient.Timeout"/> that elapses during the wait for the <c>Retry-After</c> of a 429 on an update makes that ticket Failed, with a message that says the update may
	/// have been applied, and that the next ticket, whose update has its own timeout, is still resolved.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenHttpClientTimeoutElapsesDuringA429Wait_RecordsThatTicketFailedAndResolvesTheNext()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(
			request => request.Uri.AbsolutePath.EndsWith(ServiceNowRows.SysId(2), StringComparison.Ordinal) ? Status(HttpStatusCode.TooManyRequests, retryAfter: "5") : Updated(),
			httpRetry: true,
			httpClientTimeout: TimeSpan.FromMilliseconds(300));
		TicketDuplicateResolveRequestV1 request = new(
			"incident",
			[
				new TicketDuplicateResolveItemV1(new TicketRecordV1(ServiceNowRows.Number(2), ServiceNowRows.SysId(2), "Group B"), new TicketRecordV1(ServiceNowRows.Number(1), ServiceNowRows.SysId(1), "Group A")),
				new TicketDuplicateResolveItemV1(new TicketRecordV1(ServiceNowRows.Number(3), ServiceNowRows.SysId(3), "Group B"), new TicketRecordV1(ServiceNowRows.Number(1), ServiceNowRows.SysId(1), "Group A")),
			],
			new TicketResolutionV1(new Dictionary<string, string> { ["state"] = "7" }));
		Stopwatch stopwatch = Stopwatch.StartNew();

		// Act
		TicketDuplicateResolveResultV1 result = await host.Steps.ResolveDuplicatesV1Async(request, TestContext.Current.CancellationToken);
		stopwatch.Stop();

		// Assert
		Assert.Equal([TicketResolveStatus.Failed, TicketResolveStatus.Resolved], result.Outcomes.Select(static outcome => outcome.Status));
		TicketResolveOutcomeV1 failed = result.Outcomes[0];
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, failed.ErrorCode);
		Assert.Equal("The ServiceNow ticket update on table 'incident' timed out; it may have been applied.", failed.Error);
		Assert.Equal(2, host.Handler.Requests.Count);
		Assert.Equal(1, host.Meters.Total("step.servicenow_ticket_dedup.resolve.failures"));
		Assert.Equal(2, host.Meters.Total("step.servicenow_ticket_dedup.resolve.runs"));
		(LogLevel level, _, Exception? exception) = Assert.Single(host.Logger.Entries);
		Assert.Equal(LogLevel.Error, level);
		Assert.IsType<TaskCanceledException>(exception);
		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(4), $"The resolve took {stopwatch.Elapsed}, so the 5 s Retry-After was waited out instead of cut short by the timeout.");
	}

	#endregion

	#region Cancellation

	/// <summary>
	/// Verifies that a find whose token is already cancelled throws an <see cref="OperationCanceledException"/> before any request is sent, and
	/// that the cancellation is not counted as a ServiceNow failure.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithACancelledToken_ThrowsWithoutSendingARequest()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(Script(TwoEqualTickets), httpRetry: true);
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Steps.FindDuplicatesV1Async(FindRequest(), cancellation.Token));

		// Assert
		Assert.Empty(host.Handler.Requests);
		Assert.Equal(0, host.Meters.Total("step.servicenow_ticket_dedup.query.failures"));
		Assert.Empty(host.Logger.Entries);
	}

	/// <summary>
	/// Verifies that a resolve whose token is already cancelled throws an <see cref="OperationCanceledException"/> before any request is sent;
	/// the cancellation is not recorded as the ticket's failure.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WithACancelledToken_ThrowsWithoutSendingARequest()
	{
		// Arrange
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(Script(Updated), httpRetry: true);
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Steps.ResolveDuplicatesV1Async(ResolveRequest(), cancellation.Token));

		// Assert
		Assert.Empty(host.Handler.Requests);
		Assert.Equal(0, host.Meters.Total("step.servicenow_ticket_dedup.resolve.failures"));
		Assert.Empty(host.Logger.Entries);
	}

	/// <summary>
	/// Verifies that cancelling between two pages of a long query stops it with an <see cref="OperationCanceledException"/>: the next page is never
	/// requested, and the cancellation is not counted as a ServiceNow failure.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenCancelledBetweenPages_ThrowsAndRequestsNoFurtherPage()
	{
		// Arrange: 450 tickets are allowed, so three pages (200, 200, 51) would be read. The first page's response cancels the token when the step
		// disposes it, which is after the page is read and before the step decides whether to request the next one.
		using CancellationTokenSource cancellation = new();
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(
			request =>
			{
				int offset = int.Parse(request.Parameter("sysparm_offset")!, CultureInfo.InvariantCulture);
				int limit = int.Parse(request.Parameter("sysparm_limit")!, CultureInfo.InvariantCulture);
				JsonArray rows = [.. Enumerable.Range(offset + 1, limit).Select(index => (JsonNode)ServiceNowRows.Ticket(index, $"unique {index}"))];
				return new HttpResponseMessage(HttpStatusCode.OK) { Content = new CancelOnDisposeContent(new JsonObject { ["result"] = rows }.ToJsonString(), cancellation) };
			},
			httpRetry: true);

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Steps.FindDuplicatesV1Async(FindRequest(maxTicketsPerGroup: 450), cancellation.Token));

		// Assert
		Assert.Single(host.Handler.Requests);
		Assert.Equal(0, host.Meters.Total("step.servicenow_ticket_dedup.query.failures"));
		Assert.Equal(0, host.Meters.Total("step.servicenow_ticket_dedup.query.active"));
		Assert.DoesNotContain(host.Logger.Entries, static entry => entry.Level >= LogLevel.Warning);
	}

	/// <summary>
	/// Verifies that cancelling while a page is being served stops the query with an <see cref="OperationCanceledException"/>, not with the failure the
	/// half-read answer would otherwise look like: the page after it is never requested and no query failure is counted.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenCancelledWhileAPageIsServed_RequestsNoFurtherPage()
	{
		// Arrange: three pages (200, 200, 51) would be read; the token is cancelled while the second is served.
		using CancellationTokenSource cancellation = new();
		int served = 0;
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(
			request =>
			{
				int offset = int.Parse(request.Parameter("sysparm_offset")!, CultureInfo.InvariantCulture);
				int limit = int.Parse(request.Parameter("sysparm_limit")!, CultureInfo.InvariantCulture);
				if (Interlocked.Increment(ref served) == 2)
				{
					cancellation.Cancel();
				}

				return ServiceNowRows.Result([.. Enumerable.Range(offset + 1, limit).Select(index => ServiceNowRows.Ticket(index, $"unique {index}"))]);
			},
			httpRetry: true);

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Steps.FindDuplicatesV1Async(FindRequest(maxTicketsPerGroup: 450), cancellation.Token));

		// Assert
		Assert.Equal(2, host.Handler.Requests.Count);
		Assert.Equal(0, host.Meters.Total("step.servicenow_ticket_dedup.query.failures"));
		Assert.DoesNotContain(host.Logger.Entries, static entry => entry.Level >= LogLevel.Warning);
	}

	/// <summary>
	/// Verifies that cancelling while the retry layer is replaying a query stops the replays and is reported as a cancellation: the last 503 the
	/// layer saw is not turned into a (non-retriable) failure, and no query failure is counted.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenCancelledBetweenHttpRetries_StopsReplaying()
	{
		// Arrange
		using CancellationTokenSource cancellation = new();
		int served = 0;
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(
			_ =>
			{
				if (Interlocked.Increment(ref served) == 2)
				{
					cancellation.Cancel();
				}

				return Status(HttpStatusCode.ServiceUnavailable);
			},
			httpRetry: true);

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Steps.FindDuplicatesV1Async(FindRequest(), cancellation.Token));

		// Assert
		Assert.Equal(2, host.Handler.Requests.Count);
		Assert.Equal(0, host.Meters.Total("step.servicenow_ticket_dedup.query.failures"));
		Assert.DoesNotContain(host.Logger.Entries, static entry => entry.Level >= LogLevel.Warning);
	}

	/// <summary>
	/// Verifies that cancelling while a ticket update is in flight is reported as a cancellation and not recorded as that ticket's Failed outcome:
	/// the 503 the retry layer hands back when it stops is a consequence of the cancellation, not a rejection by ServiceNow.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenCancelledWhileTheUpdateIsInFlight_ThrowsAndRecordsNoFailure()
	{
		// Arrange
		using CancellationTokenSource cancellation = new();
		await using ServiceNowTestHost host = ServiceNowTestHost.Create(
			_ =>
			{
				cancellation.Cancel();
				return Status(HttpStatusCode.ServiceUnavailable);
			},
			httpRetry: true);

		// Act
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Steps.ResolveDuplicatesV1Async(ResolveRequest(), cancellation.Token));

		// Assert
		Assert.Single(host.Handler.Requests);
		Assert.Equal(0, host.Meters.Total("step.servicenow_ticket_dedup.resolve.failures"));
		Assert.DoesNotContain(host.Logger.Entries, static entry => entry.Level >= LogLevel.Warning);
	}

	#endregion

	/// <summary>
	/// A JSON response body that cancels a token when it is disposed, which is how a test cancels at a point after a response was read.
	/// </summary>
	/// <param name="json">The body.</param>
	/// <param name="cancellation">The source to cancel on disposal.</param>
	private sealed class CancelOnDisposeContent(string json, CancellationTokenSource cancellation) : StringContent(json, Encoding.UTF8, "application/json")
	{
		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				cancellation.Cancel();
			}

			base.Dispose(disposing);
		}
	}
}

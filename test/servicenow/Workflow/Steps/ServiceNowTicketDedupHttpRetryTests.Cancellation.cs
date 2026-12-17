// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.Workflow.Internal;

namespace GoldBull.ServiceNow.Workflow.Steps;

public sealed partial class ServiceNowTicketDedupHttpRetryTests
{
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
}

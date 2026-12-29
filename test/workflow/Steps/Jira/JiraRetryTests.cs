// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;

using GoldBull.Workflow.Steps.Jira.Internal;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>
/// Covers, over the real pipeline of a connection, which requests are sent again, and what the rate limit parser reads. The Jira Cloud rate
/// limiting guide sends <c>Retry-After</c> and <c>X-RateLimit-Reset</c> with 429, and says that a 503 can carry <c>Retry-After</c> too.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JiraRetryTests
{
	private static string Created => JiraStepsServer.Reply("201 Created", JiraReplies.ISSUE);

	[Theory]
	[InlineData("Retry-After: 0")]
	[InlineData("Retry-After: 0\r\nX-RateLimit-Reset: 2999-01-01T00:00:00Z\r\nRateLimit-Reason: jira-per-issue-on-write")]
	[InlineData("X-RateLimit-Reset: 2000-01-01T00:00:00Z")]
	public async Task AWriteRefusedForTheRate_IsSentAgain(string headers)
	{
		using JiraStepsServer server = new(JiraStepsServer.Reply("429 Too Many Requests", JiraReplies.LIMIT, headers), Created);
		using JiraConnectionHost host = new(server.Address);

		JiraReply<IssueReply?> reply = await host.CreateAsync().ConfigureAwait(true);

		Assert.Equal("OPS-12", reply.Body?.Key);
		Assert.Equal(2, server.Requests.Count);
		Assert.All(server.Requests, static request => Assert.StartsWith("POST /rest/api/3/issue ", request, StringComparison.Ordinal));
	}

	// An hour is past the time limit of the request, so nothing waits and the delay goes to the workflow.
	[Fact]
	public async Task ADelayPastTheTimeLimit_FailsWithTheDelay()
	{
		using JiraStepsServer server = new(
			JiraStepsServer.Reply("429 Too Many Requests", JiraReplies.LIMIT, "Retry-After: 3600"), Created);
		using JiraConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		Assert.Equal("3600", failure.FailureDetails?.Properties?[WorkflowFailureProperties.RETRY_AFTER_SECONDS]);
		Assert.Single(server.Requests);
	}

	[Theory]
	[InlineData("200 OK", "Retry-After: 0")]
	[InlineData("201 Created", "Beta-Retry-After: 0\r\nX-RateLimit-NearLimit: true")]
	[InlineData("200 OK", "X-RateLimit-Remaining: 0\r\nX-RateLimit-Reset: 2000-01-01T00:00:00Z")]
	public async Task AnAcceptedWrite_IsSentOnce(string status, string headers)
	{
		using JiraStepsServer server = new(JiraStepsServer.Reply(status, JiraReplies.ISSUE, headers), Created);
		using JiraConnectionHost host = new(server.Address);

		JiraReply<IssueReply?> reply = await host.CreateAsync().ConfigureAwait(true);

		Assert.Equal("OPS-12", reply.Body?.Key);
		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task APermissionRefusal_IsSentOnce()
	{
		using JiraStepsServer server = new(
			JiraStepsServer.Reply("403 Forbidden", JiraReplies.NOT_FOUND, "X-RateLimit-Remaining: 0", "Retry-After: 0"), Created);
		using JiraConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		Assert.False(failure.FailureDetails?.Properties?.ContainsKey(WorkflowFailureProperties.RETRY_AFTER_SECONDS) == true);
		Assert.Single(server.Requests);
	}

	// A server error says nothing about whether the write was done, also when it names a delay.
	[Theory]
	[InlineData("500 Internal Server Error", "X-Other: 1")]
	[InlineData("502 Bad Gateway", "X-Other: 1")]
	[InlineData("503 Service Unavailable", "Retry-After: 0")]
	public async Task AWriteAnsweredWithAServerError_IsSentOnce(string status, string header)
	{
		using JiraStepsServer server = new(JiraStepsServer.Reply(status, string.Empty, header), Created);
		using JiraConnectionHost host = new(server.Address);

		await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task AWriteThatIsNotAnswered_IsSentOnce()
	{
		using JiraStepsServer server = new(null, Created);
		using JiraConnectionHost host = new(server.Address, ("Timeout", "00:00:05"), ("Retry:AttemptTimeout", "00:00:00.5"));

		await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task AReadAnsweredWithAServerError_IsSentAgain()
	{
		using JiraStepsServer server = new(
			JiraStepsServer.Reply("503 Service Unavailable", string.Empty, "Retry-After: 0"),
			JiraStepsServer.Reply("200 OK", JiraReplies.ISSUE));
		using JiraConnectionHost host = new(server.Address);

		JiraReply<IssueReply> reply = await host.ReadAsync().ConfigureAwait(true);

		Assert.Equal("OPS-12", reply.Body.Key);
		Assert.Equal(2, server.Requests.Count);
	}

	[Theory]
	[InlineData(HttpStatusCode.TooManyRequests, null, 30, true, 30)]
	[InlineData(HttpStatusCode.TooManyRequests, "90", 30, true, 30)]
	[InlineData(HttpStatusCode.TooManyRequests, "90", null, true, 90)]
	[InlineData(HttpStatusCode.TooManyRequests, "-10", null, true, 0)]
	[InlineData(HttpStatusCode.TooManyRequests, "soon", null, true, 60)]
	[InlineData(HttpStatusCode.TooManyRequests, null, null, true, 60)]
	[InlineData(HttpStatusCode.Forbidden, "90", 30, false, 0)]
	[InlineData(HttpStatusCode.OK, "90", 30, false, 0)]
	[InlineData(HttpStatusCode.ServiceUnavailable, null, 30, false, 0)]
	public void TheRateLimitParser_ReadsADelayFromARefusalForTheRateOnly(
		HttpStatusCode status, string? resetAfter, int? retryAfter, bool refused, int seconds)
	{
		DateTimeOffset now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
		using JiraConnectionHost host = new(JiraStubHost.BASE_ADDRESS);
		IRateLimitHintParser parser = Assert.Single(
			host.Services.GetServices<IRateLimitHintParser>(), static parser => parser.ConnectionType == "jira");
		using HttpResponseMessage response = new(status);
		if (resetAfter is not null)
		{
			// A number of seconds after now is written as the time Jira sends; anything else as it is
			string reset = int.TryParse(resetAfter, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int after)
				? now.AddSeconds(after).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
				: resetAfter;
			_ = response.Headers.TryAddWithoutValidation("X-RateLimit-Reset", reset);
		}

		if (retryAfter is { } wait)
		{
			response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(wait));
		}

		bool limited = parser.TryGetRetryDelay(response, now, out TimeSpan delay);

		Assert.Equal(refused, limited);
		Assert.Equal(TimeSpan.FromSeconds(seconds), delay);
	}
}

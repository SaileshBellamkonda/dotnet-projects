// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;

using GoldBull.Workflow.Steps.Slack.Internal;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>
/// Covers how often the pipeline of a connection sends what a Slack step sends, counted at the server: a write again only after a rate limit
/// refusal, a read also after a server error.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SlackRetryTests
{
	private static string Posted => SlackStepsServer.Reply("200 OK", SlackReplies.POSTED);

	[Fact]
	public async Task APostRefusedForTheRate_IsSentAgain()
	{
		using SlackStepsServer server = new(SlackStepsServer.Reply("429 Too Many Requests", SlackReplies.Refused("ratelimited"), "Retry-After: 0"), Posted);
		using SlackConnectionHost host = new(server.Address);

		SlackPostMessageResultV1 result = await host.PostAsync().ConfigureAwait(true);

		Assert.Equal(SlackReplies.POSTED_TIMESTAMP, result.Timestamp);
		Assert.Equal(2, server.Requests.Count);
		Assert.All(server.Requests, static request => Assert.Equal("POST /api/chat.postMessage HTTP/1.1", request));
	}

	// An hour is past the time limit of the request, so the step does not wait and hands the delay to the workflow.
	[Fact]
	public async Task ADelayPastTheTimeLimit_FailsWithTheDelay()
	{
		using SlackStepsServer server = new(
			SlackStepsServer.Reply("429 Too Many Requests", SlackReplies.Refused("ratelimited"), "Retry-After: 3600"), Posted);
		using SlackConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.PostAsync).ConfigureAwait(true);

		Assert.Equal("3600", failure.FailureDetails?.Properties?[WorkflowFailureProperties.RETRY_AFTER_SECONDS]);
		Assert.Single(server.Requests);
	}

	// A parser that reads a delay from an accepted answer would make the pipeline post the message twice.
	[Fact]
	public async Task AnAcceptedPostWithRetryAfter_IsSentOnce()
	{
		using SlackStepsServer server = new(SlackStepsServer.Reply("200 OK", SlackReplies.POSTED, "Retry-After: 0"), Posted);
		using SlackConnectionHost host = new(server.Address);

		await host.PostAsync().ConfigureAwait(true);

		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task APermissionRefusal_IsSentOnce()
	{
		using SlackStepsServer server = new(SlackStepsServer.Reply("403 Forbidden", SlackReplies.Refused("missing_scope"), "Retry-After: 0"), Posted);
		using SlackConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.PostAsync).ConfigureAwait(true);

		Assert.Contains("missing_scope", failure.Message, StringComparison.Ordinal);
		Assert.False(failure.FailureDetails?.Properties?.ContainsKey(WorkflowFailureProperties.RETRY_AFTER_SECONDS) == true);
		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task APostAnsweredWithAServerError_IsSentOnce()
	{
		using SlackStepsServer server = new(SlackStepsServer.Reply("500 Internal Server Error", string.Empty), Posted);
		using SlackConnectionHost host = new(server.Address);

		await Assert.ThrowsAsync<StepFailureException>(host.PostAsync).ConfigureAwait(true);

		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task APostThatIsNotAnswered_IsSentOnce()
	{
		using SlackStepsServer server = new(null, Posted);
		using SlackConnectionHost host = new(server.Address, ("Timeout", "00:00:05"), ("Retry:AttemptTimeout", "00:00:00.5"));

		await Assert.ThrowsAsync<StepFailureException>(host.PostAsync).ConfigureAwait(true);

		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task AReadAnsweredWithAServerError_IsSentAgain()
	{
		using SlackStepsServer server = new(
			SlackStepsServer.Reply("500 Internal Server Error", string.Empty), SlackStepsServer.Reply("200 OK", SlackReplies.User()));
		using SlackConnectionHost host = new(server.Address);

		SlackFindUserResultV1 result = await host.FindAsync().ConfigureAwait(true);

		Assert.Equal("W012A3CDE", result.UserId);
		Assert.Equal(2, server.Requests.Count);
	}

	[Theory]
	[InlineData(HttpStatusCode.TooManyRequests, true)]
	[InlineData(HttpStatusCode.OK, false)]
	[InlineData(HttpStatusCode.Forbidden, false)]
	public async Task TheRateLimitParser_ReadsADelayFromARefusalForTheRateOnly(HttpStatusCode status, bool refused)
	{
		using SlackConnectionHost host = new("https://slack.com/api/");
		IRateLimitHintParser parser = Assert.Single(host.Services.GetServices<IRateLimitHintParser>(), static parser => parser.ConnectionType == "slack");
		using HttpResponseMessage response = new(status);
		response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(30));

		bool limited = parser.TryGetRetryDelay(response, DateTimeOffset.UnixEpoch, out TimeSpan delay);

		Assert.Equal(refused, limited);
		if (refused)
		{
			Assert.Equal(TimeSpan.FromSeconds(30), delay);
		}
	}

	[Theory]
	[InlineData(90, 90)]
	[InlineData(-90, 0)]
	public void TheRateLimitParser_CountsADateFromNow(int secondsAhead, int expected)
	{
		using HttpResponseMessage response = new(HttpStatusCode.TooManyRequests);
		response.Headers.RetryAfter = new RetryConditionHeaderValue(DateTimeOffset.UnixEpoch.AddSeconds(secondsAhead));

		Assert.True(new SlackRateLimitHintParser().TryGetRetryDelay(response, DateTimeOffset.UnixEpoch, out TimeSpan delay));

		Assert.Equal(TimeSpan.FromSeconds(expected), delay);
	}

	// Without the header there is no delay to hand on.
	[Fact]
	public void TheRateLimitParser_ReadsNoDelayWithoutTheHeader()
	{
		using HttpResponseMessage response = new(HttpStatusCode.TooManyRequests);

		Assert.False(new SlackRateLimitHintParser().TryGetRetryDelay(response, DateTimeOffset.UnixEpoch, out _));
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http.Headers;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>
/// Covers which requests the connection sends again. A write is repeated only when GitHub refuses it for its rate, which it says with status 403 or
/// 429 and <c>retry-after</c>, or <c>x-ratelimit-remaining: 0</c> and <c>x-ratelimit-reset</c>. It never is after a timeout or a server error.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitHubRetryTests
{
	private static string Created => GitHubStepsServer.Reply("201 Created", GitHubReplies.ISSUE);

	[Theory]
	[InlineData("403 Forbidden", "Retry-After: 0")]
	[InlineData("429 Too Many Requests", "Retry-After: 0")]
	[InlineData("403 Forbidden", "x-ratelimit-remaining: 0\r\nx-ratelimit-reset: 0")]
	public async Task AWriteRefusedForTheRate_IsSentAgain(string status, string headers)
	{
		using GitHubStepsServer server = new(GitHubStepsServer.Reply(status, GitHubReplies.SECONDARY_LIMIT, headers), Created);
		using GitHubConnectionHost host = new(server.Address);

		var reply = await host.CreateAsync().ConfigureAwait(true);

		Assert.Equal(1347, reply.Body?.Number);
		Assert.Equal(2, server.Requests.Count);
		Assert.All(server.Requests, static request => Assert.Equal("POST /repos/octocat/Hello-World/issues HTTP/1.1", request));
	}

	// An hour is past the time limit of the request, so nothing waits and the delay goes to the workflow.
	[Fact]
	public async Task ADelayPastTheTimeLimit_FailsWithTheDelay()
	{
		using GitHubStepsServer server = new(
			GitHubStepsServer.Reply("403 Forbidden", GitHubReplies.SECONDARY_LIMIT, "Retry-After: 3600"), Created);
		using GitHubConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		Assert.Equal("3600", failure.FailureDetails?.Properties?[WorkflowFailureProperties.RETRY_AFTER_SECONDS]);
		Assert.Single(server.Requests);
	}

	// A parser that reads a delay from an accepted answer, or from a refusal of rights, would make the connection send the write twice.
	[Theory]
	[InlineData("201 Created", "Retry-After: 0")]
	[InlineData("201 Created", "x-ratelimit-remaining: 0\r\nx-ratelimit-reset: 0")]
	public async Task AnAcceptedWrite_IsSentOnce(string status, string headers)
	{
		using GitHubStepsServer server = new(GitHubStepsServer.Reply(status, GitHubReplies.ISSUE, headers), Created);
		using GitHubConnectionHost host = new(server.Address);

		await host.CreateAsync().ConfigureAwait(true);

		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task APermissionRefusal_IsSentOnce()
	{
		using GitHubStepsServer server = new(
			GitHubStepsServer.Reply("403 Forbidden", GitHubReplies.PERMISSION, "x-ratelimit-remaining: 4999"), Created);
		using GitHubConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		Assert.False(failure.FailureDetails?.Properties?.ContainsKey(WorkflowFailureProperties.RETRY_AFTER_SECONDS) == true);
		Assert.Single(server.Requests);
	}

	[Theory]
	[InlineData("500 Internal Server Error")]
	[InlineData("502 Bad Gateway")]
	[InlineData("503 Service Unavailable")]
	public async Task AWriteAnsweredWithAServerError_IsSentOnce(string status)
	{
		using GitHubStepsServer server = new(GitHubStepsServer.Reply(status, string.Empty), Created);
		using GitHubConnectionHost host = new(server.Address);

		await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task AWriteThatIsNotAnswered_IsSentOnce()
	{
		using GitHubStepsServer server = new(null, Created);
		using GitHubConnectionHost host = new(server.Address, ("Timeout", "00:00:05"), ("Retry:AttemptTimeout", "00:00:00.5"));

		await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task AReadAnsweredWithAServerError_IsSentAgain()
	{
		using GitHubStepsServer server = new(
			GitHubStepsServer.Reply("500 Internal Server Error", string.Empty), GitHubStepsServer.Reply("200 OK", GitHubReplies.ISSUE));
		using GitHubConnectionHost host = new(server.Address);

		var reply = await host.ReadAsync().ConfigureAwait(true);

		Assert.Equal(1347, reply.Body.Number);
		Assert.Equal(2, server.Requests.Count);
	}

	[Theory]
	[InlineData(HttpStatusCode.TooManyRequests, null, null, 30, true, 30)]
	[InlineData(HttpStatusCode.Forbidden, null, null, 30, true, 30)]
	[InlineData(HttpStatusCode.TooManyRequests, null, null, null, true, 60)]
	[InlineData(HttpStatusCode.Forbidden, "0", "90", null, true, 90)]
	[InlineData(HttpStatusCode.TooManyRequests, "0", "90", null, true, 90)]
	[InlineData(HttpStatusCode.Forbidden, "0", "-", null, true, 60)]
	[InlineData(HttpStatusCode.Forbidden, "0", "99999999999999999", null, true, 60)]
	[InlineData(HttpStatusCode.Forbidden, "12", "90", null, false, 0)]
	[InlineData(HttpStatusCode.Forbidden, null, null, null, false, 0)]
	[InlineData(HttpStatusCode.OK, "0", "90", 30, false, 0)]
	[InlineData(HttpStatusCode.Created, "0", "90", 30, false, 0)]
	[InlineData(HttpStatusCode.ServiceUnavailable, null, null, 30, false, 0)]
	public void TheRateLimitParser_ReadsADelayFromARefusalForTheRateOnly(
		HttpStatusCode status, string? remaining, string? resetAfter, int? retryAfter, bool refused, int seconds)
	{
		DateTimeOffset now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
		using GitHubConnectionHost host = new(GitHubStubHost.BASE_ADDRESS);
		IRateLimitHintParser parser = Assert.Single(host.Services.GetServices<IRateLimitHintParser>(), static parser => parser.ConnectionType == "github");
		using HttpResponseMessage response = new(status);
		if (remaining is not null)
		{
			response.Headers.Add("x-ratelimit-remaining", remaining);
		}

		if (resetAfter is not null)
		{
			// Twenty digits or so are taken as written, to show that a time out of range does not fail the parser
			string reset = resetAfter.Length > 8 ? resetAfter
				: int.TryParse(resetAfter, CultureInfo.InvariantCulture, out int after)
					? now.AddSeconds(after).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)
					: resetAfter;
			_ = response.Headers.TryAddWithoutValidation("x-ratelimit-reset", reset);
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

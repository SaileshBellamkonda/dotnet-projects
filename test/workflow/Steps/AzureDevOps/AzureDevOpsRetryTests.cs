// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;

using GoldBull.Workflow.Steps.AzureDevOps.Internal;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>Covers, over the real pipeline of a connection, which requests are sent again, and what the rate limit parser reads.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureDevOpsRetryTests
{
	private static string Created => AzureDevOpsStepsServer.Reply("201 Created", AzureDevOpsReplies.PULL_REQUEST);

	[Theory]
	[InlineData("Retry-After: 0")]
	[InlineData("Retry-After: 0\r\nX-RateLimit-Reset: 4000000000")]
	[InlineData("X-RateLimit-Reset: 0")]
	public async Task AWriteRefusedForTheRate_IsSentAgain(string headers)
	{
		using AzureDevOpsStepsServer server = new(
			AzureDevOpsStepsServer.Reply("429 Too Many Requests", AzureDevOpsReplies.LIMIT, headers), Created);
		using AzureDevOpsConnectionHost host = new(server.Address);

		AzureDevOpsReply<PullRequestReply?> reply = await host.CreateAsync().ConfigureAwait(true);

		Assert.Equal(22, reply.Body?.PullRequestId);
		Assert.Equal(2, server.Requests.Count);
		Assert.All(server.Requests, static request => Assert.StartsWith("POST /web/_apis/git/pullrequests?", request, StringComparison.Ordinal));
	}

	// An hour is past the time limit of the request, so nothing waits and the delay goes to the workflow.
	[Fact]
	public async Task ADelayPastTheTimeLimit_FailsWithTheDelay()
	{
		using AzureDevOpsStepsServer server = new(
			AzureDevOpsStepsServer.Reply("429 Too Many Requests", AzureDevOpsReplies.LIMIT, "Retry-After: 3600"), Created);
		using AzureDevOpsConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		Assert.Equal("3600", failure.FailureDetails?.Properties?[WorkflowFailureProperties.RETRY_AFTER_SECONDS]);
		Assert.Single(server.Requests);
	}

	// Azure DevOps sends Retry-After with an accepted answer too, when it delayed the request. A parser that reads a delay from it would make the
	// connection send the write twice.
	[Theory]
	[InlineData("200 OK", "Retry-After: 0")]
	[InlineData("201 Created", "Retry-After: 30\r\nX-RateLimit-Delay: 1.500")]
	[InlineData("200 OK", "X-RateLimit-Remaining: 0\r\nX-RateLimit-Reset: 0")]
	public async Task AnAcceptedWrite_IsSentOnce(string status, string headers)
	{
		using AzureDevOpsStepsServer server = new(AzureDevOpsStepsServer.Reply(status, AzureDevOpsReplies.PULL_REQUEST, headers), Created);
		using AzureDevOpsConnectionHost host = new(server.Address);

		AzureDevOpsReply<PullRequestReply?> reply = await host.CreateAsync().ConfigureAwait(true);

		Assert.Equal(22, reply.Body?.PullRequestId);
		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task AnAcceptedReadWithRetryAfter_IsSentOnce()
	{
		using AzureDevOpsStepsServer server = new(
			AzureDevOpsStepsServer.Reply("200 OK", AzureDevOpsReplies.PULL_REQUEST, "Retry-After: 30"), Created);
		using AzureDevOpsConnectionHost host = new(server.Address);

		await host.ReadAsync().ConfigureAwait(true);

		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task APermissionRefusal_IsSentOnce()
	{
		using AzureDevOpsStepsServer server = new(
			AzureDevOpsStepsServer.Reply("403 Forbidden", AzureDevOpsReplies.FORBIDDEN, "X-RateLimit-Remaining: 0", "Retry-After: 0"), Created);
		using AzureDevOpsConnectionHost host = new(server.Address);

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
		using AzureDevOpsStepsServer server = new(AzureDevOpsStepsServer.Reply(status, string.Empty), Created);
		using AzureDevOpsConnectionHost host = new(server.Address);

		await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task AWriteThatIsNotAnswered_IsSentOnce()
	{
		using AzureDevOpsStepsServer server = new(null, Created);
		using AzureDevOpsConnectionHost host = new(server.Address, ("Timeout", "00:00:05"), ("Retry:AttemptTimeout", "00:00:00.5"));

		await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task AReadAnsweredWithAServerError_IsSentAgain()
	{
		using AzureDevOpsStepsServer server = new(
			AzureDevOpsStepsServer.Reply("500 Internal Server Error", string.Empty),
			AzureDevOpsStepsServer.Reply("200 OK", AzureDevOpsReplies.PULL_REQUEST));
		using AzureDevOpsConnectionHost host = new(server.Address);

		AzureDevOpsReply<PullRequestReply> reply = await host.ReadAsync().ConfigureAwait(true);

		Assert.Equal(22, reply.Body.PullRequestId);
		Assert.Equal(2, server.Requests.Count);
	}

	[Theory]
	[InlineData(HttpStatusCode.TooManyRequests, null, 30, true, 30)]
	[InlineData(HttpStatusCode.TooManyRequests, "90", 30, true, 30)]
	[InlineData(HttpStatusCode.TooManyRequests, "90", null, true, 90)]
	[InlineData(HttpStatusCode.TooManyRequests, "-10", null, true, 60)]
	[InlineData(HttpStatusCode.TooManyRequests, "0", null, true, 0)]
	[InlineData(HttpStatusCode.TooManyRequests, null, null, true, 60)]
	[InlineData(HttpStatusCode.TooManyRequests, "99999999999999999", null, true, 60)]
	[InlineData(HttpStatusCode.Forbidden, "90", 30, false, 0)]
	[InlineData(HttpStatusCode.OK, "90", 30, false, 0)]
	[InlineData(HttpStatusCode.NonAuthoritativeInformation, "90", 30, false, 0)]
	[InlineData(HttpStatusCode.ServiceUnavailable, null, 30, false, 0)]
	public void TheRateLimitParser_ReadsADelayFromARefusalForTheRateOnly(
		HttpStatusCode status, string? resetAfter, int? retryAfter, bool refused, int seconds)
	{
		DateTimeOffset now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
		using AzureDevOpsConnectionHost host = new(AzureDevOpsStubHost.BASE_ADDRESS);
		IRateLimitHintParser parser = Assert.Single(
			host.Services.GetServices<IRateLimitHintParser>(), static parser => parser.ConnectionType == "azuredevops");
		using HttpResponseMessage response = new(status);
		if (resetAfter is not null)
		{
			// A long or signed value is taken as written, to show that it does not fail the parser
			string reset = resetAfter.Length <= 8 && int.TryParse(resetAfter, NumberStyles.None, CultureInfo.InvariantCulture, out int after)
				? now.AddSeconds(after).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)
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

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>Covers what a refused or unanswered request fails with.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitHubClientFailureTests
{
	[Theory]
	[InlineData(HttpStatusCode.NotFound, GitHubReplies.NOT_FOUND, "404: Not Found")]
	[InlineData(HttpStatusCode.UnprocessableEntity, GitHubReplies.INVALID, "422: Validation Failed; Issue title missing_field")]
	[InlineData(HttpStatusCode.Forbidden, GitHubReplies.PERMISSION, "403: Resource not accessible by personal access token")]
	[InlineData(HttpStatusCode.UnprocessableEntity, """{"message":"Validation Failed","errors":["No commits"]}""", "422: Validation Failed; No commits")]
	public async Task ARefusal_NamesTheStatusAndWhatGitHubSaid(HttpStatusCode status, string body, string said)
	{
		StepFailureException failure = await FailAsync(new StubReply(body, status)).ConfigureAwait(true);

		Assert.Equal("GitHub/GetIssue through the connection 'github' was refused with status " + said, failure.Message);
		Assert.False(HasDelay(failure));
	}

	[Fact]
	public async Task ARefusalWithoutAReadableBody_NamesTheStatus()
	{
		StepFailureException failure = await FailAsync(new StubReply("<html></html>", HttpStatusCode.BadGateway)).ConfigureAwait(true);

		Assert.Equal("GitHub/GetIssue through the connection 'github' was refused with status 502", failure.Message);
	}

	[Fact]
	public async Task ALongMessage_IsCut()
	{
		string body = $$"""{"message":{{JsonSerializer.Serialize(new string('x', 5000), TestJsonContext.Default.String)}}}""";

		StepFailureException failure = await FailAsync(new StubReply(body, HttpStatusCode.UnprocessableEntity)).ConfigureAwait(true);

		Assert.InRange(failure.Message.Length, 256, 384);
	}

	[Fact]
	public async Task ALongString_IsCutForAResultWithoutSplittingAPair()
	{
		using GitHubStubHost host = new(new StubReply(GitHubReplies.Titled(new string('x', 255) + "\U0001F600")));

		var reply = await host.Client.GetAsync(GitHubReplies.Call(), "repos/o/r/issues/1", GitHubReplies.Issue, GitHubStubHost.Cancel)
			.ConfigureAwait(true);

		Assert.Equal(new string('x', 255), reply.Text(reply.Body.Title));
		Assert.Equal(new string('x', 10), reply.Text(reply.Body.Title, 10));
		Assert.Null(reply.Text(string.Empty));
		Assert.Null(reply.Text(value: null));
	}

	// The primary limit: no call remains until the time of x-ratelimit-reset.
	[Fact]
	public async Task AUsedUpLimit_FailsWithTheTimeUntilItsReset()
	{
		long reset = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds();
		StubReply reply = new(
			GitHubReplies.PRIMARY_LIMIT, HttpStatusCode.Forbidden, ("x-ratelimit-remaining", "0"),
			("x-ratelimit-reset", reset.ToString(CultureInfo.InvariantCulture)));

		StepFailureException failure = await FailAsync(reply).ConfigureAwait(true);

		Assert.InRange(Delay(failure), 3500, 3600);
		Assert.Contains("refused for its rate", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ARefusalWithRetryAfter_FailsWithThatDelay()
	{
		StubReply reply = new(GitHubReplies.SECONDARY_LIMIT, HttpStatusCode.TooManyRequests, ("Retry-After", "120"));

		StepFailureException failure = await FailAsync(reply).ConfigureAwait(true);

		Assert.Equal(120, Delay(failure));
		Assert.Equal(FailureCategory.Transient, failure.FailureDetails?.Category);
	}

	// Only the message says that this 403 is the secondary limit, and GitHub asks to wait at least a minute.
	[Fact]
	public async Task ASecondaryLimitThatNamesNoDelay_FailsWithOneMinute()
	{
		StubReply reply = new(GitHubReplies.SECONDARY_LIMIT, HttpStatusCode.Forbidden, ("x-ratelimit-remaining", "4000"));

		StepFailureException failure = await FailAsync(reply).ConfigureAwait(true);

		Assert.Equal(60, Delay(failure));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ARequestThatIsNotAnswered_FailsWithoutWhatTheClientSaid(bool timedOut)
	{
		using GitHubStubHost host = new();
		host.Failure = timedOut ? new TaskCanceledException("zq9 said") : new HttpRequestException("zq9 said");

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.Client.GetAsync(GitHubReplies.Call(), "repos/o/r", GitHubReplies.Issue, GitHubStubHost.Cancel)).ConfigureAwait(true);

		Assert.DoesNotContain("zq9", failure.ToString(), StringComparison.Ordinal);
		Assert.Contains(timedOut ? "Timeout" : "Unreachable", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ACancelledCall_StaysCancelled()
	{
		using GitHubStubHost host = new();
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => host.Client.GetAsync(GitHubReplies.Call(), "repos/o/r", GitHubReplies.Issue, cancelled.Token)).ConfigureAwait(true);
	}

	private static async Task<StepFailureException> FailAsync(StubReply reply)
	{
		using GitHubStubHost host = new(reply);
		return await Assert.ThrowsAsync<StepFailureException>(
			() => host.Client.GetAsync(GitHubReplies.Call(), "repos/o/r/issues/1", GitHubReplies.Issue, GitHubStubHost.Cancel)).ConfigureAwait(true);
	}

	private static bool HasDelay(StepFailureException failure)
		=> failure.FailureDetails?.Properties?.ContainsKey(WorkflowFailureProperties.RETRY_AFTER_SECONDS) == true;

	private static int Delay(StepFailureException failure)
	{
		object? seconds = failure.FailureDetails?.Properties?[WorkflowFailureProperties.RETRY_AFTER_SECONDS];
		return Convert.ToInt32(seconds, CultureInfo.InvariantCulture);
	}
}

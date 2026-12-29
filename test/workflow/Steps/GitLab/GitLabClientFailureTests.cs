// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Text.Json;

using GoldBull.Workflow.Steps.GitLab.Internal;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>
/// Covers the failures of <c>GitLabClient</c>. GitLab says what is wrong in <c>message</c>, as a text or per member, or in <c>error</c> and
/// <c>error_description</c>, and refuses for the rate with 429, sometimes without a header.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitLabClientFailureTests
{
	[Theory]
	[InlineData(HttpStatusCode.NotFound, GitLabReplies.NOT_FOUND, "404: 404 Project Not Found")]
	[InlineData(HttpStatusCode.BadRequest, GitLabReplies.INVALID, "400: title can't be blank, is too short; labels is invalid")]
	[InlineData(HttpStatusCode.BadRequest, GitLabReplies.BAD_REQUEST, "400: title is missing")]
	[InlineData(HttpStatusCode.Forbidden, GitLabReplies.SCOPE,
		"403: insufficient_scope; The request requires higher privileges than provided by the access token.")]
	[InlineData(HttpStatusCode.Conflict, """{"message":["Another open merge request already exists: !5"]}""",
		"409: Another open merge request already exists: !5")]
	public async Task ARefusal_NamesTheStatusAndWhatGitLabSaid(HttpStatusCode status, string body, string said)
	{
		StepFailureException failure = await FailAsync(new StubReply(body, status)).ConfigureAwait(true);

		Assert.Equal("GitLab/GetIssue through the connection 'gitlab' was refused with status " + said, failure.Message);
		Assert.False(HasDelay(failure));
	}

	[Theory]
	[InlineData("<html></html>")]
	[InlineData("Retry later")]
	[InlineData("""{"message":5,"error":true}""")]
	public async Task ARefusalWithoutAReadableBody_NamesTheStatus(string body)
	{
		StepFailureException failure = await FailAsync(new StubReply(body, HttpStatusCode.BadGateway)).ConfigureAwait(true);

		Assert.Equal("GitLab/GetIssue through the connection 'gitlab' was refused with status 502", failure.Message);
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
		using GitLabStubHost host = new(new StubReply(GitLabReplies.Titled(new string('x', 255) + "\U0001F600")));

		GitLabReply<IssueReply> reply = await host.Client.GetAsync(
			GitLabReplies.Call(), "projects/42/issues/1", GitLabReplies.Issue, GitLabStubHost.Cancel).ConfigureAwait(true);

		Assert.Equal(new string('x', 255), reply.Text(reply.Body.Title));
		Assert.Equal(new string('x', 10), reply.Text(reply.Body.Title, 10));
		Assert.Null(reply.Text(string.Empty));
		Assert.Null(reply.Text(value: null));
	}

	[Fact]
	public async Task ARefusalWithRetryAfter_FailsWithThatDelay()
	{
		StubReply reply = new(GitLabReplies.LIMIT, HttpStatusCode.TooManyRequests, ("Retry-After", "120"));

		StepFailureException failure = await FailAsync(reply).ConfigureAwait(true);

		Assert.Equal(120, Delay(failure));
		Assert.Equal(FailureCategory.Transient, failure.FailureDetails?.Category);
		Assert.Contains("refused for its rate", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ARefusalWithRateLimitReset_FailsWithTheTimeUntilIt()
	{
		long reset = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds();
		StubReply reply = new(
			GitLabReplies.LIMIT, HttpStatusCode.TooManyRequests, ("RateLimit-Reset", reset.ToString(CultureInfo.InvariantCulture)));

		StepFailureException failure = await FailAsync(reply).ConfigureAwait(true);

		Assert.InRange(Delay(failure), 3500, 3600);
	}

	// Some limits of GitLab send neither header.
	[Fact]
	public async Task ARefusalThatNamesNoDelay_FailsWithOneMinute()
	{
		StepFailureException failure = await FailAsync(new StubReply("Retry later", HttpStatusCode.TooManyRequests)).ConfigureAwait(true);

		Assert.Equal(60, Delay(failure));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ARequestThatIsNotAnswered_FailsWithoutWhatTheClientSaid(bool timedOut)
	{
		using GitLabStubHost host = new();
		host.Failure = timedOut ? new TaskCanceledException("zq9 said") : new HttpRequestException("zq9 said");

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.Client.GetAsync(GitLabReplies.Call(), "projects/42", GitLabReplies.Issue, GitLabStubHost.Cancel)).ConfigureAwait(true);

		Assert.DoesNotContain("zq9", failure.ToString(), StringComparison.Ordinal);
		Assert.Contains(timedOut ? "Timeout" : "Unreachable", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ACancelledCall_StaysCancelled()
	{
		using GitLabStubHost host = new();
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => host.Client.GetAsync(GitLabReplies.Call(), "projects/42", GitLabReplies.Issue, cancelled.Token)).ConfigureAwait(true);
	}

	private static async Task<StepFailureException> FailAsync(StubReply reply)
	{
		using GitLabStubHost host = new(reply);
		return await Assert.ThrowsAsync<StepFailureException>(
			() => host.Client.GetAsync(GitLabReplies.Call(), "projects/42/issues/1", GitLabReplies.Issue, GitLabStubHost.Cancel)).ConfigureAwait(true);
	}

	private static bool HasDelay(StepFailureException failure)
		=> failure.FailureDetails?.Properties?.ContainsKey(WorkflowFailureProperties.RETRY_AFTER_SECONDS) == true;

	private static int Delay(StepFailureException failure)
	{
		object? seconds = failure.FailureDetails?.Properties?[WorkflowFailureProperties.RETRY_AFTER_SECONDS];
		return Convert.ToInt32(seconds, CultureInfo.InvariantCulture);
	}
}

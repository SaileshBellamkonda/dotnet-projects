// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Text.Json;

using GoldBull.Workflow.Steps.Jira.Internal;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>
/// Covers the failures of <c>JiraClient</c>. The platform API says what is wrong in <c>errorMessages</c> and <c>errors</c>, the service
/// management API in <c>errorMessage</c>. Jira refuses for the rate with 429 and names the limit in <c>RateLimit-Reason</c>. A credential that
/// it does not take can get status 200 and an empty answer, marked only by <c>X-Seraph-LoginReason</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JiraClientFailureTests
{
	private const string PREFIX = "Jira/GetIssue through the connection 'jira' ";

	[Theory]
	[InlineData(HttpStatusCode.NotFound, JiraReplies.NOT_FOUND, "404: Issue does not exist or you do not have permission to see it.")]
	[InlineData(HttpStatusCode.BadRequest, JiraReplies.FIELD_ERRORS,
		"400: summary: You must specify a summary of the issue.; project: project is required")]
	[InlineData(HttpStatusCode.NotFound, JiraReplies.SERVICE_DESK_ERROR, "404: The request type was not found.")]
	[InlineData(HttpStatusCode.Unauthorized, JiraReplies.GATEWAY_ERROR, "401: Unauthorized; scope does not match")]
	public async Task ARefusal_NamesTheStatusAndWhatJiraSaid(HttpStatusCode status, string body, string said)
	{
		StepFailureException failure = await FailAsync(new StubReply(body, status)).ConfigureAwait(true);

		Assert.Equal(PREFIX + "was refused with status " + said, failure.Message);
		Assert.False(HasDelay(failure));
	}

	[Theory]
	[InlineData("<html></html>")]
	[InlineData("Retry later")]
	[InlineData("""{"message":5,"errors":[],"errorMessages":"none"}""")]
	public async Task ARefusalWithoutAReadableBody_NamesTheStatus(string body)
	{
		StepFailureException failure = await FailAsync(new StubReply(body, HttpStatusCode.BadGateway)).ConfigureAwait(true);

		Assert.Equal(PREFIX + "was refused with status 502", failure.Message);
	}

	[Theory]
	[InlineData(HttpStatusCode.OK, "AUTHENTICATED_FAILED", false)]
	[InlineData(HttpStatusCode.OK, "AUTHENTICATED_FAILED", true)]
	[InlineData(HttpStatusCode.NotFound, "AUTHENTICATED_FAILED", false)]
	[InlineData(HttpStatusCode.Forbidden, "AUTHENTICATION_DENIED", true)]
	public async Task ACredentialThatJiraDoesNotTake_IsARefusal(HttpStatusCode status, string reason, bool write)
	{
		using JiraStubHost host = new(new StubReply(JiraReplies.ISSUE, status, ("X-Seraph-LoginReason", reason)));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => write
			? (Task)host.Client.SendAsync(
				JiraReplies.Call(), HttpMethod.Post, "rest/api/3/issue", new IssueBody("Found a bug"),
				JiraReplies.NewIssue, JiraReplies.Issue, JiraStubHost.Cancel)
			: ReadAsync(host)).ConfigureAwait(true);

		Assert.Equal(
			string.Create(
				CultureInfo.InvariantCulture,
				$"{PREFIX}was not signed in: Jira did not take the credential (status {(int)status}). Check the credential of the connection."),
			failure.Message);
		Assert.Single(host.Sent);
	}

	[Fact]
	public async Task AnAnswerToASignedInUser_IsRead()
	{
		using JiraStubHost host = new(new StubReply(JiraReplies.ISSUE, HttpStatusCode.OK, ("X-Seraph-LoginReason", "OK")));

		JiraReply<IssueReply> reply = await ReadAsync(host).ConfigureAwait(true);

		Assert.Equal("OPS-12", reply.Body.Key);
	}

	[Fact]
	public async Task ALongMessage_IsCut()
	{
		string body = $$"""{"errorMessage":{{JsonSerializer.Serialize(new string('x', 5000), TestJsonContext.Default.String)}}}""";

		StepFailureException failure = await FailAsync(new StubReply(body, HttpStatusCode.BadRequest)).ConfigureAwait(true);

		Assert.InRange(failure.Message.Length, 256, 384);
	}

	[Fact]
	public async Task ALongString_IsCutForAResultWithoutSplittingAPair()
	{
		using JiraStubHost host = new(new StubReply(JiraReplies.Summarized(new string('x', 255) + "\U0001F600")));

		JiraReply<IssueReply> reply = await ReadAsync(host).ConfigureAwait(true);

		Assert.Equal(new string('x', 255), reply.Text(reply.Body.Fields?.Summary));
		Assert.Equal(new string('x', 10), reply.Text(reply.Body.Fields?.Summary, 10));
		Assert.Null(reply.Text(string.Empty));
		Assert.Null(reply.Text(value: null));
	}

	// The test that a refusal past the time limit reaches the workflow as a delay, read by the rate limit parser of the library.
	[Fact]
	public async Task ARefusalWithRetryAfter_FailsWithThatDelayAndTheLimit()
	{
		StubReply reply = new(
			JiraReplies.LIMIT, HttpStatusCode.TooManyRequests, ("Retry-After", "120"), ("RateLimit-Reason", "jira-burst-based"));

		StepFailureException failure = await FailAsync(reply).ConfigureAwait(true);

		Assert.Equal(120, Delay(failure));
		Assert.Equal(FailureCategory.Transient, failure.FailureDetails?.Category);
		Assert.Equal(PREFIX + "was refused for its rate (jira-burst-based); Jira asks to wait 120 seconds.", failure.Message);
	}

	// Jira writes the time of the reset as ISO 8601.
	[Fact]
	public async Task ARefusalWithRateLimitReset_FailsWithTheTimeUntilIt()
	{
		string reset = DateTimeOffset.UtcNow.AddHours(1).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
		StubReply reply = new(JiraReplies.LIMIT, HttpStatusCode.TooManyRequests, ("X-RateLimit-Reset", reset));

		StepFailureException failure = await FailAsync(reply).ConfigureAwait(true);

		Assert.InRange(Delay(failure), 3500, 3600);
	}

	[Fact]
	public async Task ARefusalThatNamesNoDelay_FailsWithOneMinute()
	{
		StepFailureException failure = await FailAsync(new StubReply("Retry later", HttpStatusCode.TooManyRequests)).ConfigureAwait(true);

		Assert.Equal(60, Delay(failure));
		Assert.Equal(PREFIX + "was refused for its rate; Jira asks to wait 60 seconds.", failure.Message);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ARequestThatIsNotAnswered_FailsWithoutWhatTheClientSaid(bool timedOut)
	{
		using JiraStubHost host = new();
		host.Failure = timedOut ? new TaskCanceledException("zq9 said") : new HttpRequestException("zq9 said");

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host)).ConfigureAwait(true);

		Assert.DoesNotContain("zq9", failure.ToString(), StringComparison.Ordinal);
		Assert.Contains(timedOut ? "Timeout" : "Unreachable", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ACancelledCall_StaysCancelled()
	{
		using JiraStubHost host = new();
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Client.GetAsync(
			JiraReplies.Call(), JiraReplies.ISSUE_PATH, JiraReplies.Issue, cancelled.Token)).ConfigureAwait(true);
	}

	private static Task<JiraReply<IssueReply>> ReadAsync(JiraStubHost host)
		=> host.Client.GetAsync(JiraReplies.Call(), JiraReplies.ISSUE_PATH, JiraReplies.Issue, JiraStubHost.Cancel);

	private static async Task<StepFailureException> FailAsync(StubReply reply)
	{
		using JiraStubHost host = new(reply);
		return await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host)).ConfigureAwait(true);
	}

	private static bool HasDelay(StepFailureException failure)
		=> failure.FailureDetails?.Properties?.ContainsKey(WorkflowFailureProperties.RETRY_AFTER_SECONDS) == true;

	private static int Delay(StepFailureException failure)
	{
		object? seconds = failure.FailureDetails?.Properties?[WorkflowFailureProperties.RETRY_AFTER_SECONDS];
		return Convert.ToInt32(seconds, CultureInfo.InvariantCulture);
	}
}

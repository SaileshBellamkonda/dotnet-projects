// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Text.Json;

using GoldBull.Workflow.Steps.AzureDevOps.Internal;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>
/// Covers the failures of <c>AzureDevOpsClient</c>. Azure DevOps says what is wrong in <c>message</c>, refuses for the rate with 429, and answers a
/// credential that it does not take with its sign-in page under the successful status 203.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureDevOpsClientFailureTests
{
	private const string PREFIX = "AzureDevOps/GetPullRequest through the connection 'azuredevops' ";

	[Theory]
	[InlineData(HttpStatusCode.NotFound, AzureDevOpsReplies.NOT_FOUND, "404: TF401180: The requested pull request was not found.")]
	[InlineData(HttpStatusCode.Forbidden, AzureDevOpsReplies.FORBIDDEN,
		"403: TF401027: You need the Git 'PullRequestContribute' permission to perform this action.")]
	public async Task ARefusal_NamesTheStatusAndWhatAzureDevOpsSaid(HttpStatusCode status, string body, string said)
	{
		StepFailureException failure = await FailAsync(new StubReply(body, status)).ConfigureAwait(true);

		Assert.Equal(PREFIX + "was refused with status " + said, failure.Message);
		Assert.False(HasDelay(failure));
	}

	[Theory]
	[InlineData("<html></html>")]
	[InlineData("Retry later")]
	[InlineData("""{"message":5}""")]
	public async Task ARefusalWithoutAReadableBody_NamesTheStatus(string body)
	{
		StepFailureException failure = await FailAsync(new StubReply(body, HttpStatusCode.BadGateway)).ConfigureAwait(true);

		Assert.Equal(PREFIX + "was refused with status 502", failure.Message);
	}

	// The sign-in page is no answer of the API, so nothing of it is quoted.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ASignInPage_IsARefusalOfTheCredential(bool write)
	{
		using AzureDevOpsStubHost host = new(new StubReply(AzureDevOpsReplies.SIGN_IN_PAGE, HttpStatusCode.NonAuthoritativeInformation));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => write
			? (Task)host.Client.SendAsync(
				AzureDevOpsReplies.Call(), HttpMethod.Post, "web/_apis/git/pullrequests", new PullRequestBody("Found a bug"),
				AzureDevOpsReplies.NewPullRequest, AzureDevOpsReplies.PullRequest, AzureDevOpsStubHost.Cancel)
			: ReadAsync(host)).ConfigureAwait(true);

		Assert.Equal(
			PREFIX + "was not signed in: Azure DevOps answered with its sign-in page (status 203). Check the credential of the connection.",
			failure.Message);
		Assert.Single(host.Sent);
	}

	[Fact]
	public async Task ALongMessage_IsCut()
	{
		string body = $$"""{"message":{{JsonSerializer.Serialize(new string('x', 5000), TestJsonContext.Default.String)}}}""";

		StepFailureException failure = await FailAsync(new StubReply(body, HttpStatusCode.BadRequest)).ConfigureAwait(true);

		Assert.InRange(failure.Message.Length, 256, 384);
	}

	[Fact]
	public async Task ALongString_IsCutForAResultWithoutSplittingAPair()
	{
		using AzureDevOpsStubHost host = new(new StubReply(AzureDevOpsReplies.Titled(new string('x', 255) + "\U0001F600")));

		AzureDevOpsReply<PullRequestReply> reply = await ReadAsync(host).ConfigureAwait(true);

		Assert.Equal(new string('x', 255), reply.Text(reply.Body.Title));
		Assert.Equal(new string('x', 10), reply.Text(reply.Body.Title, 10));
		Assert.Null(reply.Text(string.Empty));
		Assert.Null(reply.Text(value: null));
	}

	[Fact]
	public async Task ARefusalWithRetryAfter_FailsWithThatDelay()
	{
		StubReply reply = new(AzureDevOpsReplies.LIMIT, HttpStatusCode.TooManyRequests, ("Retry-After", "120"));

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
			AzureDevOpsReplies.LIMIT, HttpStatusCode.TooManyRequests, ("X-RateLimit-Reset", reset.ToString(CultureInfo.InvariantCulture)));

		StepFailureException failure = await FailAsync(reply).ConfigureAwait(true);

		Assert.InRange(Delay(failure), 3500, 3600);
	}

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
		using AzureDevOpsStubHost host = new();
		host.Failure = timedOut ? new TaskCanceledException("zq9 said") : new HttpRequestException("zq9 said");

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host)).ConfigureAwait(true);

		Assert.DoesNotContain("zq9", failure.ToString(), StringComparison.Ordinal);
		Assert.Contains(timedOut ? "Timeout" : "Unreachable", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ACancelledCall_StaysCancelled()
	{
		using AzureDevOpsStubHost host = new();
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Client.GetAsync(
			AzureDevOpsReplies.Call(), "web/_apis/git/pullrequests/22", AzureDevOpsReplies.PullRequest, cancelled.Token)).ConfigureAwait(true);
	}

	private static Task<AzureDevOpsReply<PullRequestReply>> ReadAsync(AzureDevOpsStubHost host)
		=> host.Client.GetAsync(
			AzureDevOpsReplies.Call(), "web/_apis/git/pullrequests/22", AzureDevOpsReplies.PullRequest, AzureDevOpsStubHost.Cancel);

	private static async Task<StepFailureException> FailAsync(StubReply reply)
	{
		using AzureDevOpsStubHost host = new(reply);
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

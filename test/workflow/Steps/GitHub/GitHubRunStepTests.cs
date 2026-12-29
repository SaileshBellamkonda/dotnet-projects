// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>
/// Covers <c>GitHub/DispatchWorkflow</c> and <c>GetWorkflowRun</c>. A dispatch with <c>return_run_details</c> answers 200 with
/// <c>workflow_run_id</c> and <c>html_url</c>; without them it answers 204.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitHubRunStepTests
{
	private const string ACTIONS = "https://api.github.com/repos/octocat/Hello-World/actions/";

	private const string STARTED =
		"""{"workflow_run_id":17000000001,"run_url":"https://api.github.com/repos/o/r/actions/runs/17000000001","html_url":"https://github.com/o/r/actions/runs/17000000001"}""";

	[Fact]
	public async Task ADispatch_GivesTheRunThatWasStarted()
	{
		using GitHubStubHost host = new(new StubReply(STARTED));

		GitHubDispatchWorkflowResultV1 result = await DispatchAsync(
			host, new("github", "octocat", "Hello-World", "build.yml", "main", new Dictionary<string, string> { ["Target_Name"] = "prod" }))
			.ConfigureAwait(true);

		Assert.Equal((17_000_000_001L, "https://github.com/o/r/actions/runs/17000000001"), (result.RunId, result.Url));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(ACTIONS + "workflows/build.yml/dispatches", sent.Address.AbsoluteUri);
		Assert.Equal("""{"ref":"main","inputs":{"Target_Name":"prod"},"return_run_details":true}""", sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
	}

	[Fact]
	public async Task ADispatchThatNamesNoRun_GivesNone()
	{
		using GitHubStubHost host = new(new StubReply(string.Empty, HttpStatusCode.NoContent));

		GitHubDispatchWorkflowResultV1 result = await DispatchAsync(host, new("github", "octocat", "Hello-World", "42", "v1"))
			.ConfigureAwait(true);

		Assert.Null(result.RunId);
		Assert.Null(result.Url);
		Assert.Equal("""{"ref":"v1","return_run_details":true}""", Assert.Single(host.Sent).Body);
	}

	[Theory]
	[InlineData("", "main")]
	[InlineData("..", "main")]
	[InlineData("build.yml", " ")]
	public async Task AnUnusableDispatch_FailsWithoutARequest(string workflow, string reference)
	{
		using GitHubStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(
			() => DispatchAsync(host, new("github", "octocat", "Hello-World", workflow, reference))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	// A dispatch is at least once: it is not sent again after a server error, which may have started the run.
	[Fact]
	public async Task ADispatchAnsweredWithAServerError_IsSentOnce()
	{
		using GitHubStepsServer server = new(
			GitHubStepsServer.Reply("500 Internal Server Error", string.Empty), GitHubStepsServer.Reply("200 OK", STARTED));
		using GitHubConnectionHost host = new(server.Address);

		await Assert.ThrowsAsync<StepFailureException>(() => host.Services.GetRequiredService<IGitHubSteps>().DispatchWorkflowV1Async(
			new("github", "o", "r", "build.yml", "main"), GitHubStubHost.Context("GitHub/DispatchWorkflow"), GitHubConnectionHost.Cancel))
			.ConfigureAwait(true);

		Assert.Single(server.Requests);
	}

	[Theory]
	[InlineData("""{"id":5,"html_url":"https://github.com/o/r/actions/runs/5","status":"in_progress","conclusion":null}""", "in_progress", null)]
	[InlineData("""{"id":5,"html_url":"https://github.com/o/r/actions/runs/5","status":"completed","conclusion":"success"}""", "completed", "success")]
	public async Task ARun_IsReadOnce(string body, string status, string? conclusion)
	{
		using GitHubStubHost host = new(new StubReply(body));

		GitHubGetWorkflowRunResultV1 result = await ReadAsync(host, 5).ConfigureAwait(true);

		Assert.Equal((5L, "https://github.com/o/r/actions/runs/5", status, conclusion), (result.RunId, result.Url, result.Status, result.Conclusion));
		Assert.Equal(ACTIONS + "runs/5", Assert.Single(host.Sent).Address.AbsoluteUri);
	}

	[Theory]
	[InlineData("""{"id":5,"html_url":"https://github.com/o/r/actions/runs/5"}""")]
	[InlineData("""{"status":"queued","html_url":"https://github.com/o/r/actions/runs/5"}""")]
	public async Task ARunWithoutIdOrStatus_Fails(string body)
	{
		using GitHubStubHost host = new(new StubReply(body));

		await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host, 5)).ConfigureAwait(true);
	}

	[Fact]
	public async Task ARunIdThatIsNotAboveZero_FailsWithoutARequest()
	{
		using GitHubStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host, 0)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static Task<GitHubDispatchWorkflowResultV1> DispatchAsync(GitHubStubHost host, GitHubDispatchWorkflowRequestV1 request)
		=> host.Steps.DispatchWorkflowV1Async(request, GitHubStubHost.Context("GitHub/DispatchWorkflow"), GitHubStubHost.Cancel);

	private static Task<GitHubGetWorkflowRunResultV1> ReadAsync(GitHubStubHost host, long run)
		=> host.Steps.GetWorkflowRunV1Async(
			new("github", "octocat", "Hello-World", run), GitHubStubHost.Context("GitHub/GetWorkflowRun"), GitHubStubHost.Cancel);
}

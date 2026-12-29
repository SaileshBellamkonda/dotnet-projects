// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Workflow.Steps.GitHub.Internal;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>
/// Covers what the client sends. GitHub asks for its media type and a user agent, and names the version of the REST API in
/// <c>X-GitHub-Api-Version</c>, whose newest value is <c>2026-03-10</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitHubClientRequestTests
{
	private const string PATH = "repos/octocat/Hello-World/issues/1347";

	[Fact]
	public async Task ARead_SendsTheHeadersAndReadsTheBody()
	{
		using GitHubStubHost host = new();

		GitHubReply<IssueReply> reply = await ReadAsync(host).ConfigureAwait(true);

		Assert.Equal(new IssueReply(1347, "Found a bug", "https://github.com/octocat/Hello-World/issues/1347"), reply.Body);
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Get, sent.Method);
		Assert.Equal(GitHubStubHost.BASE_ADDRESS + PATH, sent.Address.AbsoluteUri);
		Assert.Contains("Accept: application/vnd.github+json", sent.Headers, StringComparison.Ordinal);
		Assert.Contains("User-Agent: GoldBull.Workflow.Steps.GitHub", sent.Headers, StringComparison.Ordinal);
		Assert.Contains("X-GitHub-Api-Version: 2026-03-10", sent.Headers, StringComparison.Ordinal);
		Assert.Equal(ConnectionRetryMode.Default, sent.RetryMode);
		Assert.Equal("GitHub/GetIssue", Assert.Single(host.ClientSteps));
	}

	[Fact]
	public async Task TheApiVersionSetting_ReplacesTheDefault()
	{
		using GitHubStubHost host = new();
		host.Settings["ApiVersion"] = "2022-11-28";

		await ReadAsync(host).ConfigureAwait(true);

		Assert.Contains("X-GitHub-Api-Version: 2022-11-28", Assert.Single(host.Sent).Headers, StringComparison.Ordinal);
	}

	// The value is not repeated: a secret can end up under the wrong key.
	[Theory]
	[InlineData("latest")]
	[InlineData("2026-13-40")]
	[InlineData("2022-11-28\r\nX-Other: 1")]
	public async Task AnApiVersionThatIsNoDate_FailsWithoutARequest(string version)
	{
		using GitHubStubHost host = new();
		host.Settings["ApiVersion"] = version;

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host)).ConfigureAwait(true);

		Assert.Contains("ApiVersion", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(version, failure.Message, StringComparison.Ordinal);
		Assert.Empty(host.Sent);
	}

	// A write is repeated by the connection only when GitHub refuses it for its rate, and has no idempotency key that would allow more.
	[Fact]
	public async Task AWrite_SendsJsonAndAllowsARepeatForTheRateOnly()
	{
		using GitHubStubHost host = new(new StubReply(GitHubReplies.ISSUE, HttpStatusCode.Created));

		GitHubReply<IssueReply?> reply = await CreateAsync(host).ConfigureAwait(true);

		Assert.Equal(1347, reply.Body?.Number);
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal("""{"title":"Found a bug"}""", sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.Null(sent.IdempotencyKey);
	}

	// A workflow dispatch without run details is answered with 204.
	[Fact]
	public async Task AWriteWithoutABodyInTheAnswer_GivesNoBody()
	{
		using GitHubStubHost host = new(new StubReply(string.Empty, HttpStatusCode.NoContent));

		GitHubReply<IssueReply?> reply = await CreateAsync(host).ConfigureAwait(true);

		Assert.Null(reply.Body);
	}

	[Theory]
	[InlineData("")]
	[InlineData("null")]
	[InlineData("<html>Bad gateway</html>")]
	public async Task AReadWithoutItsResult_Fails(string body)
	{
		using GitHubStubHost host = new(new StubReply(body));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host)).ConfigureAwait(true);

		Assert.Equal("GitHub/GetIssue through the connection 'github' got an answer without its result.", failure.Message);
	}

	[Fact]
	public async Task AStepThatTheConnectionDoesNotAdmit_IsNotSent()
	{
		using GitHubStubHost host = new() { AllowedSteps = ["GitHub/GetPullRequest"] };

		await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	// A value of workflow input that climbs out of its place in the path is refused before anything is sent.
	[Theory]
	[InlineData("repos/octocat/../issues")]
	[InlineData("repos/octocat/%2E%2E/issues")]
	[InlineData("https://example.com/repos")]
	public async Task APathThatLeavesTheBaseAddress_IsNotSent(string path)
	{
		using GitHubStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.Client.GetAsync(GitHubReplies.Call(), path, GitHubReplies.Issue, GitHubStubHost.Cancel)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static Task<GitHubReply<IssueReply>> ReadAsync(GitHubStubHost host)
		=> host.Client.GetAsync(GitHubReplies.Call(), PATH, GitHubReplies.Issue, GitHubStubHost.Cancel);

	private static Task<GitHubReply<IssueReply?>> CreateAsync(GitHubStubHost host)
		=> host.Client.SendAsync(
			GitHubReplies.Call(), HttpMethod.Post, "repos/octocat/Hello-World/issues", new IssueBody("Found a bug"), GitHubReplies.NewIssue,
			GitHubReplies.Issue, GitHubStubHost.Cancel);
}

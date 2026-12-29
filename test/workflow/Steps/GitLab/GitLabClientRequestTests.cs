// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Workflow.Steps.GitLab.Internal;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>
/// Covers what <c>GitLabClient</c> sends and reads. GitLab names a project by its id or by its path with <c>/</c> written as <c>%2F</c>, and takes a
/// personal, project or group access token in <c>PRIVATE-TOKEN</c> or as a bearer token.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitLabClientRequestTests
{
	private const string PATH = "projects/42/issues/6";

	[Fact]
	public async Task ARead_SendsTheHeadersAndReadsTheBody()
	{
		using GitLabStubHost host = new();

		GitLabReply<IssueReply> reply = await ReadAsync(host).ConfigureAwait(true);

		Assert.Equal(new IssueReply(6, "Found a bug", "https://gitlab.com/group/project/-/issues/6"), reply.Body);
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Get, sent.Method);
		Assert.Equal(GitLabStubHost.BASE_ADDRESS + PATH, sent.Address.AbsoluteUri);
		Assert.Contains("Accept: application/json", sent.Headers, StringComparison.Ordinal);
		Assert.Contains("User-Agent: GoldBull.Workflow.Steps.GitLab", sent.Headers, StringComparison.Ordinal);
		Assert.Equal(ConnectionRetryMode.Default, sent.RetryMode);
		Assert.Equal("GitLab/GetIssue", Assert.Single(host.ClientSteps));
	}

	// A write is repeated by the connection only when GitLab refuses it for its rate, and has no idempotency key that would allow more.
	[Fact]
	public async Task AWrite_SendsJsonAndAllowsARepeatForTheRateOnly()
	{
		using GitLabStubHost host = new(new StubReply(GitLabReplies.ISSUE, HttpStatusCode.Created));

		GitLabReply<IssueReply?> reply = await CreateAsync(host).ConfigureAwait(true);

		Assert.Equal(6, reply.Body?.Iid);
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal("""{"title":"Found a bug"}""", sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.Null(sent.IdempotencyKey);
	}

	[Fact]
	public async Task AWriteWithoutABodyInTheAnswer_GivesNoBody()
	{
		using GitLabStubHost host = new(new StubReply(string.Empty, HttpStatusCode.NoContent));

		GitLabReply<IssueReply?> reply = await CreateAsync(host).ConfigureAwait(true);

		Assert.Null(reply.Body);
	}

	[Theory]
	[InlineData("")]
	[InlineData("null")]
	[InlineData("<html>Bad gateway</html>")]
	public async Task AReadWithoutItsResult_Fails(string body)
	{
		using GitLabStubHost host = new(new StubReply(body));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host)).ConfigureAwait(true);

		Assert.Equal("GitLab/GetIssue through the connection 'gitlab' got an answer without its result.", failure.Message);
	}

	[Fact]
	public async Task AStepThatTheConnectionDoesNotAdmit_IsNotSent()
	{
		using GitLabStubHost host = new() { AllowedSteps = ["GitLab/GetPipeline"] };

		await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Theory]
	[InlineData("42", "projects/42")]
	[InlineData("group/sub/my.project", "projects/group%2Fsub%2Fmy.project")]
	[InlineData("group%2Fproject", "projects/group%2Fproject")]
	[InlineData("group%2fproject", "projects/group%2Fproject")]
	[InlineData("group/pro?ject#1", "projects/group%2Fpro%3Fject%231")]
	public void AProject_IsOneSegmentOfThePath(string project, string path)
		=> Assert.Equal(path, GitLabPaths.Project(project));

	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	public void ABlankProject_IsRefused(string project)
		=> Assert.ThrowsAny<ArgumentException>(() => GitLabPaths.Project(project));

	// The slashes of a project stay written as %2F up to the service, and the path limits of the connection take them so.
	[Theory]
	[InlineData("group/project")]
	[InlineData("group%2Fproject")]
	public async Task AnEncodedProject_ReachesTheServiceAsOneSegment(string project)
	{
		using GitLabStepsServer server = new(GitLabStepsServer.Reply("200 OK", GitLabReplies.ISSUE));
		using GitLabConnectionHost host = new(server.Address, ("Limits:AllowedPathPrefixes:0", "projects/group%2Fproject"));

		await host.Client.GetAsync(
			GitLabReplies.Call(), GitLabPaths.Project(project) + "/issues/6", GitLabReplies.Issue, GitLabConnectionHost.Cancel).ConfigureAwait(true);

		Assert.Equal("GET /projects/group%2Fproject/issues/6 HTTP/1.1", Assert.Single(server.Requests));
	}

	// A value of workflow input that climbs out of its place in the path is refused before anything is sent.
	[Theory]
	[InlineData("..")]
	[InlineData(".")]
	[InlineData("group/..")]
	[InlineData("group%2F..%2Fother")]
	[InlineData("%252e%252e")]
	public async Task AProjectWithADotSegment_IsNotSent(string project)
	{
		using GitLabStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.Client.GetAsync(
			GitLabReplies.Call(), GitLabPaths.Project(project) + "/issues", GitLabReplies.Issue, GitLabStubHost.Cancel)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Theory]
	[InlineData("projects/42/../issues")]
	[InlineData("https://example.com/projects")]
	public async Task APathThatLeavesTheBaseAddress_IsNotSent(string path)
	{
		using GitLabStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(
			() => host.Client.GetAsync(GitLabReplies.Call(), path, GitLabReplies.Issue, GitLabStubHost.Cancel)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Theory]
	[InlineData("Bearer", null, "Authorization: Bearer zq9tokenvalue")]
	[InlineData("ApiKey", "PRIVATE-TOKEN", "PRIVATE-TOKEN: zq9tokenvalue")]
	public async Task TheToken_IsSentAsTheConnectionSays(string kind, string? header, string sent)
	{
		using GitLabStepsServer server = new(GitLabStepsServer.Reply("200 OK", GitLabReplies.ISSUE));
		(string, string)[] settings = header is null
			? [("Auth:Kind", kind)]
			: [("Auth:Kind", kind), ("Auth:Header", header), ("Auth:Key", "secret:config:Keys:token")];
		using GitLabConnectionHost host = new(server.Address, settings);

		await host.ReadAsync().ConfigureAwait(true);

		Assert.Contains(sent, Assert.Single(server.Messages), StringComparison.Ordinal);
	}

	private static Task<GitLabReply<IssueReply>> ReadAsync(GitLabStubHost host)
		=> host.Client.GetAsync(GitLabReplies.Call(), PATH, GitLabReplies.Issue, GitLabStubHost.Cancel);

	private static Task<GitLabReply<IssueReply?>> CreateAsync(GitLabStubHost host)
		=> host.Client.SendAsync(
			GitLabReplies.Call(), HttpMethod.Post, "projects/42/issues", new IssueBody("Found a bug"), GitLabReplies.NewIssue,
			GitLabReplies.Issue, GitLabStubHost.Cancel);
}

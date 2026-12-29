// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>
/// Covers <c>AzureDevOps/CreatePullRequest</c> and <c>GetPullRequest</c> over the pull requests of a repository. Azure DevOps takes one active
/// pull request for a pair of branches, so a create looks for that one first. Descriptions are Markdown and are sent as they are written.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureDevOpsPullRequestStepTests
{
	private const string PULL_REQUESTS = "https://dev.azure.com/fabrikam/web/_apis/git/repositories/app/pullrequests";

	private const string SEARCH = PULL_REQUESTS
		+ "?searchCriteria.sourceRefName=refs%2Fheads%2Ffeature%2Fx&searchCriteria.targetRefName=refs%2Fheads%2Fmain"
		+ "&searchCriteria.status=active&api-version=7.1";

	private const string PAGE = "https://dev.azure.com/fabrikam/web/_git/app/pullrequest/";

	private static StubReply Created => new(AzureDevOpsItems.PullRequest(22).ToJsonString(), HttpStatusCode.Created);

	private static StubReply None => new(AzureDevOpsItems.List());

	[Fact]
	public async Task ACreate_LooksFirstAndSendsTheTextAsItIs()
	{
		using AzureDevOpsStubHost host = new(None, Created);

		AzureDevOpsCreatePullRequestResultV1 result = await CreateAsync(host, Request(description: "Fixes #12 <b>@<d291b0c4></b>"))
			.ConfigureAwait(true);

		Assert.Equal((22, PAGE + "22", "active", false), (result.PullRequestId, result.Url, result.Status, result.AlreadyExisted));
		Assert.Equal(SEARCH, host.Sent[0].Address.AbsoluteUri);
		Assert.Equal(HttpMethod.Get, host.Sent[0].Method);
		SentRequest sent = host.Sent[1];
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(PULL_REQUESTS + "?api-version=7.1", sent.Address.AbsoluteUri);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		JsonNode body = JsonNode.Parse(sent.Body!)!;
		Assert.Equal(
			("refs/heads/feature/x", "refs/heads/main", "Fix the bug", "Fixes #12 <b>@<d291b0c4></b>"),
			((string)body["sourceRefName"]!, (string)body["targetRefName"]!, (string)body["title"]!, (string)body["description"]!));
	}

	[Fact]
	public async Task ABranch_MayBeNamedAsARef()
	{
		using AzureDevOpsStubHost host = new(None, Created);

		await CreateAsync(host, new("azuredevops", "web", "app", "Fix the bug", "refs/heads/feature/x", "refs/heads/main")).ConfigureAwait(true);

		Assert.Equal(SEARCH, host.Sent[0].Address.AbsoluteUri);
		Assert.Equal("""{"sourceRefName":"refs/heads/feature/x","targetRefName":"refs/heads/main","title":"Fix the bug"}""", host.Sent[1].Body);
	}

	[Fact]
	public async Task ARepeatedRun_ReturnsTheOpenPullRequest()
	{
		using AzureDevOpsStubHost host = new(new StubReply(AzureDevOpsItems.List(AzureDevOpsItems.PullRequest(22))));

		AzureDevOpsCreatePullRequestResultV1 result = await CreateAsync(host, Request()).ConfigureAwait(true);

		Assert.Equal((22, PAGE + "22", "active", true), (result.PullRequestId, result.Url, result.Status, result.AlreadyExisted));
		Assert.Single(host.Sent);
	}

	// A fork can have branches of the same names, and a list that did not narrow holds other branches.
	[Fact]
	public async Task APullRequestOfAForkOrOtherBranches_DoesNotCount()
	{
		string list = AzureDevOpsItems.List(
			AzureDevOpsItems.PullRequest(1, fromFork: true),
			AzureDevOpsItems.PullRequest(2, source: "refs/heads/feature/X"),
			AzureDevOpsItems.PullRequest(3, target: "refs/heads/release"));
		using AzureDevOpsStubHost host = new(new StubReply(list), Created);

		AzureDevOpsCreatePullRequestResultV1 result = await CreateAsync(host, Request()).ConfigureAwait(true);

		Assert.Equal((22, false), (result.PullRequestId, result.AlreadyExisted));
	}

	// The names that Azure DevOps answers with are escaped in the address for the browser.
	[Fact]
	public async Task TheNames_AreEscapedInBothAddresses()
	{
		JsonObject pullRequest = AzureDevOpsItems.PullRequest(5, repository: "my app#1");
		using AzureDevOpsStubHost host = new(new StubReply(pullRequest.ToJsonString()));

		AzureDevOpsGetPullRequestResultV1 result = await host.Steps.GetPullRequestV1Async(
			new("azuredevops", "web", "my app#1", 5), AzureDevOpsStubHost.Context("AzureDevOps/GetPullRequest"), AzureDevOpsStubHost.Cancel)
			.ConfigureAwait(true);

		Assert.Equal("https://dev.azure.com/fabrikam/web/_git/my%20app%231/pullrequest/5", result.Url);
		Assert.Equal(
			"https://dev.azure.com/fabrikam/web/_apis/git/repositories/my%20app%231/pullrequests/5?api-version=7.1",
			Assert.Single(host.Sent).Address.AbsoluteUri);
	}

	[Fact]
	public async Task AGet_ReadsThePullRequest()
	{
		using AzureDevOpsStubHost host = new(new StubReply(AzureDevOpsItems.PullRequest(22).ToJsonString()));

		AzureDevOpsGetPullRequestResultV1 result = await GetAsync(host, 22).ConfigureAwait(true);

		Assert.Equal(
			(22, PAGE + "22", "active", "Fix the bug", true, "feature/x", "main"),
			(result.PullRequestId, result.Url, result.Status, result.Title, result.IsDraft, result.SourceBranch, result.TargetBranch));
		Assert.Equal(HttpMethod.Get, Assert.Single(host.Sent).Method);
	}

	[Theory]
	[InlineData("""{"pullRequestId":22,"status":"active"}""")]
	[InlineData("""{"pullRequestId":22,"repository":{"name":"app","project":{"name":"web"}}}""")]
	[InlineData("""{"status":"active","repository":{"name":"app","project":{"name":"web"}}}""")]
	public async Task AnAnswerWithoutThePullRequest_Fails(string body)
	{
		using AzureDevOpsStubHost host = new(new StubReply(body));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => GetAsync(host, 22)).ConfigureAwait(true);

		Assert.Contains("without its result", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ARefusedCreate_IsSentOnce()
	{
		using AzureDevOpsStubHost host = new(
			None, new StubReply("""{"message":"TF401179: An active pull request already exists."}""", HttpStatusCode.Conflict), Created);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(host, Request())).ConfigureAwait(true);

		Assert.Contains("TF401179", failure.Message, StringComparison.Ordinal);
		Assert.Equal(2, host.Sent.Count);
	}

	[Theory]
	[InlineData("app", " ", "feature/x", "main")]
	[InlineData("app", "Title", " ", "main")]
	[InlineData("app", "Title", "feature/x", "")]
	[InlineData("a/b", "Title", "feature/x", "main")]
	[InlineData("..", "Title", "feature/x", "main")]
	public async Task AnUnusableCreate_FailsWithoutARequest(string repository, string title, string source, string target)
	{
		using AzureDevOpsStubHost host = new(Created);

		await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(host, new("azuredevops", "web", repository, title, source, target)))
			.ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task AGetOfNoId_FailsWithoutARequest()
	{
		using AzureDevOpsStubHost host = new(Created);

		await Assert.ThrowsAsync<StepFailureException>(() => GetAsync(host, 0)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static AzureDevOpsCreatePullRequestRequestV1 Request(string? description = null)
		=> new("azuredevops", "web", "app", "Fix the bug", "feature/x", "main", description);

	private static Task<AzureDevOpsCreatePullRequestResultV1> CreateAsync(
		AzureDevOpsStubHost host, AzureDevOpsCreatePullRequestRequestV1 request)
		=> host.Steps.CreatePullRequestV1Async(
			request, AzureDevOpsStubHost.Context("AzureDevOps/CreatePullRequest"), AzureDevOpsStubHost.Cancel);

	private static Task<AzureDevOpsGetPullRequestResultV1> GetAsync(AzureDevOpsStubHost host, long id)
		=> host.Steps.GetPullRequestV1Async(
			new("azuredevops", "web", "app", id), AzureDevOpsStubHost.Context("AzureDevOps/GetPullRequest"), AzureDevOpsStubHost.Cancel);
}

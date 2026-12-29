// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>Covers <c>GitHub/CreateIssue</c>, <c>GetIssue</c> and <c>UpdateIssue</c>.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitHubIssueStepTests
{
	private const string ISSUES = "https://api.github.com/repos/octocat/Hello-World/issues";

	private static StubReply Created => new(GitHubItems.Issue(1347).ToJsonString(), HttpStatusCode.Created);

	[Fact]
	public async Task ACreateWithoutAKey_OnlyCreates()
	{
		using GitHubStubHost host = new(Created);

		GitHubCreateIssueResultV1 result = await CreateAsync(host, new("github", "octocat", "Hello-World", "Found a bug", "It broke", ["bug"]))
			.ConfigureAwait(true);

		Assert.Equal((1347, "https://github.com/octocat/Hello-World/issues/1347", "open", false), (result.Number, result.Url, result.State, result.AlreadyExisted));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(ISSUES, sent.Address.AbsoluteUri);
		Assert.Equal("""{"title":"Found a bug","body":"It broke","labels":["bug"]}""", sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.Equal("GitHub/CreateIssue", Assert.Single(host.ClientSteps));
	}

	// The search asks for the issues of the account of the connection, newest first.
	[Fact]
	public async Task ACreateWithAKey_LooksFirstAndMarksTheText()
	{
		using GitHubStubHost host = new(new StubReply(GitHubItems.Me), new StubReply("[]"), Created);

		GitHubCreateIssueResultV1 result = await CreateAsync(host, Keyed("It broke")).ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
		Assert.Equal("https://api.github.com/user", host.Sent[0].Address.AbsoluteUri);
		Assert.Equal(ISSUES + "?state=all&sort=created&direction=desc&creator=octocat&per_page=100", host.Sent[1].Address.AbsoluteUri);
		Assert.Equal("It broke\n\n" + GitHubItems.Mark(), Body(host.Sent[2]));
	}

	[Fact]
	public async Task ARepeatedRun_FindsTheIssueOfTheFirst()
	{
		using GitHubStubHost host = new(new StubReply(GitHubItems.Me), new StubReply("[]"), Created);
		await CreateAsync(host, Keyed()).ConfigureAwait(true);
		host.Replies.Add(new StubReply(GitHubItems.Me));
		host.Replies.Add(new StubReply(GitHubItems.List(GitHubItems.Issue(1347, Body(host.Sent[2])))));

		GitHubCreateIssueResultV1 result = await CreateAsync(host, Keyed()).ConfigureAwait(true);

		Assert.Equal((1347, "https://github.com/octocat/Hello-World/issues/1347", "open", true), (result.Number, result.Url, result.State, result.AlreadyExisted));

		// Each run asks for the account, and the second run creates nothing
		Assert.Equal(5, host.Sent.Count);
		Assert.Single(host.Sent, static sent => sent.Method == HttpMethod.Post);
		Assert.Equal(2, host.Sent.Count(static sent => sent.Address.AbsolutePath == "/user"));
	}

	[Fact]
	public async Task TheMarkerOfAnotherAccount_DoesNotCount()
	{
		string list = GitHubItems.List(
			GitHubItems.Issue(1, GitHubItems.Mark(), GitHubItems.User(GitHubItems.OTHER, "octocat")),
			GitHubItems.Issue(2, GitHubItems.Mark("another-key")),
			GitHubItems.Issue(3, "gb-idem- without its comment"));
		using GitHubStubHost host = new(new StubReply(GitHubItems.Me), new StubReply(list), Created);

		GitHubCreateIssueResultV1 result = await CreateAsync(host, Keyed()).ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
		Assert.Equal(1347, result.Number);
	}

	// GitHub lists pull requests with the issues and marks them with pull_request.
	[Fact]
	public async Task APullRequestWithTheMarker_DoesNotCount()
	{
		JsonObject pull = GitHubItems.Issue(5, GitHubItems.Mark());
		pull["pull_request"] = new JsonObject { ["url"] = "https://api.github.com/repos/octocat/Hello-World/pulls/5" };
		using GitHubStubHost host = new(new StubReply(GitHubItems.Me), new StubReply(GitHubItems.List(pull)), Created);

		GitHubCreateIssueResultV1 result = await CreateAsync(host, Keyed()).ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
	}

	[Fact]
	public async Task AnIssueOnALaterPage_IsFound()
	{
		using GitHubStubHost host = new(
			new StubReply(GitHubItems.Me),
			new StubReply(GitHubItems.List(GitHubItems.Issue(2)), Headers: ("Link", $"""<{ISSUES}?page=2>; rel="next" """)),
			new StubReply(GitHubItems.List(GitHubItems.Issue(1, "Old text\r\n\r\n" + GitHubItems.Mark() + "\r\nEdited later"))));

		GitHubCreateIssueResultV1 result = await CreateAsync(host, Keyed()).ConfigureAwait(true);

		Assert.True(result.AlreadyExisted);
		Assert.Equal(1, result.Number);
	}

	// Text of workflow input cannot claim a key: what looks like a marker in it is broken.
	[Fact]
	public async Task AMarkerInTheInput_IsBroken()
	{
		using GitHubStubHost host = new(Created);

		await CreateAsync(host, new("github", "octocat", "Hello-World", "Title", "x " + GitHubItems.Mark("another-key"))).ConfigureAwait(true);

		Assert.DoesNotContain("gb-idem-", Body(Assert.Single(host.Sent))!, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AnAccountThatCannotBeAsked_FailsBeforeAnythingIsCreated()
	{
		using GitHubStubHost host = new(
			new StubReply("""{"message":"Resource not accessible by integration"}""", HttpStatusCode.Forbidden), Created);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(host, Keyed())).ConfigureAwait(true);

		Assert.Contains("who it is", failure.Message, StringComparison.Ordinal);
		Assert.Contains("403", failure.Message, StringComparison.Ordinal);
		Assert.Single(host.Sent);
	}

	[Theory]
	[InlineData("", "Hello-World", "Title", null)]
	[InlineData("octocat", "", "Title", null)]
	[InlineData("octocat", "..", "Title", null)]
	[InlineData("octocat", "Hello-World", " ", null)]
	[InlineData("octocat", "Hello-World", "Title", "")]
	[InlineData("octocat", "Hello-World", "Title", "   ")]
	public async Task AnUnusableInput_FailsWithoutARequest(string owner, string repository, string title, string? key)
	{
		using GitHubStubHost host = new(Created);

		await Assert.ThrowsAsync<StepFailureException>(
			() => CreateAsync(host, new("github", owner, repository, title, IdempotencyKey: key))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task OwnerAndRepository_AreEscaped()
	{
		using GitHubStubHost host = new(Created);

		await CreateAsync(host, new("github", "a b", "c?d#e", "Title")).ConfigureAwait(true);

		Assert.Equal("https://api.github.com/repos/a%20b/c%3Fd%23e/issues", Assert.Single(host.Sent).Address.AbsoluteUri);
	}

	[Fact]
	public async Task AnIssue_IsRead()
	{
		using GitHubStubHost host = new(new StubReply(GitHubItems.Issue(1347, "It broke").ToJsonString()));

		GitHubGetIssueResultV1 result = await host.Steps.GetIssueV1Async(
			new("github", "octocat", "Hello-World", 1347), GitHubStubHost.Context("GitHub/GetIssue"), GitHubStubHost.Cancel).ConfigureAwait(true);

		Assert.Equal(1347, result.Number);
		Assert.Equal("open", result.State);
		Assert.Equal("Found a bug", result.Title);
		Assert.Equal("It broke", result.Body);
		Assert.Equal(["bug"], result.Labels);
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Get, sent.Method);
		Assert.Equal(ISSUES + "/1347", sent.Address.AbsoluteUri);
	}

	[Fact]
	public async Task ALargeIssue_IsBounded()
	{
		JsonObject issue = GitHubItems.Issue(1, new string('b', 100_000));
		issue["title"] = new string('t', 5000);
		issue["labels"] = new JsonArray([.. Enumerable.Range(0, 500).Select(static _ => new JsonObject { ["name"] = new string('l', 1000) })]);
		using GitHubStubHost host = new(new StubReply(issue.ToJsonString()));

		GitHubGetIssueResultV1 result = await host.Steps.GetIssueV1Async(
			new("github", "o", "r", 1), GitHubStubHost.Context("GitHub/GetIssue"), GitHubStubHost.Cancel).ConfigureAwait(true);

		Assert.Equal(65_536, result.Body!.Length);
		Assert.Equal(1024, result.Title!.Length);
		Assert.Equal(100, result.Labels.Count);
		Assert.All(result.Labels, static label => Assert.Equal(256, label.Length));
	}

	[Theory]
	[InlineData("""{"number":1,"state":"open"}""")]
	[InlineData("""{"number":1,"html_url":"https://github.com/o/r/issues/1"}""")]
	[InlineData("""{"html_url":"https://github.com/o/r/issues/1","state":"open"}""")]
	public async Task AnAnswerWithoutNumberAddressOrState_Fails(string body)
	{
		using GitHubStubHost host = new(new StubReply(body));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.GetIssueV1Async(
			new("github", "o", "r", 1), GitHubStubHost.Context("GitHub/GetIssue"), GitHubStubHost.Cancel)).ConfigureAwait(true);

		Assert.Contains("without its result", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AnUpdate_SendsOnlyWhatChanges()
	{
		using GitHubStubHost host = new(new StubReply(GitHubItems.Issue(3).ToJsonString()));

		GitHubUpdateIssueResultV1 result = await UpdateAsync(host, new("github", "octocat", "Hello-World", 3, State: "closed")).ConfigureAwait(true);

		Assert.Equal(3, result.Number);
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Patch, sent.Method);
		Assert.Equal(ISSUES + "/3", sent.Address.AbsoluteUri);
		Assert.Equal("""{"state":"closed"}""", sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
	}

	// An empty list removes every label, which is not the same as leaving the labels out.
	[Fact]
	public async Task AnUpdateWithNoLabels_RemovesThem()
	{
		using GitHubStubHost host = new(new StubReply(GitHubItems.Issue(3).ToJsonString()));

		await UpdateAsync(host, new("github", "octocat", "Hello-World", 3, Title: "New", Labels: [])).ConfigureAwait(true);

		Assert.Equal("""{"title":"New","labels":[]}""", Assert.Single(host.Sent).Body);
	}

	[Theory]
	[InlineData(3, "reopened")]
	[InlineData(3, "Closed")]
	[InlineData(0, "closed")]
	public async Task AnUnusableUpdate_FailsWithoutARequest(long number, string state)
	{
		using GitHubStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(
			() => UpdateAsync(host, new("github", "octocat", "Hello-World", number, State: state))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static GitHubCreateIssueRequestV1 Keyed(string? body = null)
		=> new("github", "octocat", "Hello-World", "Found a bug", body, IdempotencyKey: GitHubItems.KEY);

	private static string? Body(SentRequest sent) => JsonNode.Parse(sent.Body!)!["body"]?.GetValue<string>();

	private static Task<GitHubCreateIssueResultV1> CreateAsync(GitHubStubHost host, GitHubCreateIssueRequestV1 request)
		=> host.Steps.CreateIssueV1Async(request, GitHubStubHost.Context("GitHub/CreateIssue"), GitHubStubHost.Cancel);

	private static Task<GitHubUpdateIssueResultV1> UpdateAsync(GitHubStubHost host, GitHubUpdateIssueRequestV1 request)
		=> host.Steps.UpdateIssueV1Async(request, GitHubStubHost.Context("GitHub/UpdateIssue"), GitHubStubHost.Cancel);
}

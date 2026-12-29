// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>
/// Covers <c>GitLab/CreateIssue</c>, <c>GetIssue</c> and <c>UpdateIssue</c> over <c>/projects/{id}/issues</c>. GitLab narrows that list with
/// <c>author_id</c>, takes labels as one text with commas and changes the state with <c>state_event</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitLabIssueStepTests
{
	private const string PROJECT = "group/project";

	private const string ISSUES = "https://gitlab.com/api/v4/projects/group%2Fproject/issues";

	private const string SEARCH = ISSUES + "?author_id=41&scope=all&state=all&order_by=created_at&sort=desc&per_page=100";

	private static StubReply Created => new(GitLabItems.Issue(6).ToJsonString(), HttpStatusCode.Created);

	[Fact]
	public async Task ACreateWithoutAKey_OnlyCreates()
	{
		using GitLabStubHost host = new(Created);

		GitLabCreateIssueResultV1 result = await CreateAsync(host, new("gitlab", PROJECT, "Found a bug", "It broke", ["bug", "ops"]))
			.ConfigureAwait(true);

		Assert.Equal((6, "https://gitlab.com/group/project/-/issues/6", "opened", false),
			(result.Iid, result.Url, result.State, result.AlreadyExisted));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(ISSUES, sent.Address.AbsoluteUri);
		Assert.Equal("""{"title":"Found a bug","description":"It broke","labels":"bug,ops"}""", sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.Equal("GitLab/CreateIssue", Assert.Single(host.ClientSteps));
	}

	// The search asks for the issues that the user of the connection made, newest first.
	[Fact]
	public async Task ACreateWithAKey_LooksFirstAndMarksTheText()
	{
		using GitLabStubHost host = new(new StubReply(GitLabItems.Me), new StubReply("[]"), Created);

		GitLabCreateIssueResultV1 result = await CreateAsync(host, Keyed("It broke")).ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
		Assert.Equal("https://gitlab.com/api/v4/user", host.Sent[0].Address.AbsoluteUri);
		Assert.Equal(SEARCH, host.Sent[1].Address.AbsoluteUri);
		Assert.Equal("It broke\n\n" + GitLabItems.Mark(), Description(host.Sent[2]));
	}

	[Fact]
	public async Task ARepeatedRun_FindsTheIssueOfTheFirst()
	{
		using GitLabStubHost host = new(new StubReply(GitLabItems.Me), new StubReply("[]"), Created);
		await CreateAsync(host, Keyed()).ConfigureAwait(true);
		host.Replies.Add(new StubReply(GitLabItems.Me));
		host.Replies.Add(new StubReply(GitLabItems.List(GitLabItems.Issue(6, Description(host.Sent[2])))));

		GitLabCreateIssueResultV1 result = await CreateAsync(host, Keyed()).ConfigureAwait(true);

		Assert.Equal((6, "https://gitlab.com/group/project/-/issues/6", "opened", true),
			(result.Iid, result.Url, result.State, result.AlreadyExisted));

		// Each run asks for the user, and the second run creates nothing
		Assert.Equal(5, host.Sent.Count);
		Assert.Single(host.Sent, static sent => sent.Method == HttpMethod.Post);
		Assert.Equal(2, host.Sent.Count(static sent => sent.Address.AbsolutePath == "/api/v4/user"));
	}

	[Fact]
	public async Task AMarkerThatDoesNotName_TheKeyOrIsFromAnotherUser_DoesNotCount()
	{
		string list = GitLabItems.List(
			GitLabItems.Issue(1, GitLabItems.Mark(), GitLabItems.OTHER),
			GitLabItems.Issue(2, GitLabItems.Mark("another-key")),
			GitLabItems.Issue(3, "gb-idem- without its comment"),
			GitLabItems.Issue(4));
		using GitLabStubHost host = new(new StubReply(GitLabItems.Me), new StubReply(list), Created);

		GitLabCreateIssueResultV1 result = await CreateAsync(host, Keyed()).ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
		Assert.Equal(6, result.Iid);
	}

	[Fact]
	public async Task AnIssueOnALaterPage_IsFound()
	{
		using GitLabStubHost host = new(
			new StubReply(GitLabItems.Me),
			new StubReply(GitLabItems.List(GitLabItems.Issue(2)), Headers: ("Link", $"""<{ISSUES}?page=2>; rel="next" """)),
			new StubReply(GitLabItems.List(GitLabItems.Issue(1, "Old text\r\n\r\n" + GitLabItems.Mark() + "\r\nEdited later"))));

		GitLabCreateIssueResultV1 result = await CreateAsync(host, Keyed()).ConfigureAwait(true);

		Assert.True(result.AlreadyExisted);
		Assert.Equal(1, result.Iid);
	}

	// Text of workflow input cannot claim a key: what looks like a marker in it is broken.
	[Fact]
	public async Task AMarkerInTheInput_IsBroken()
	{
		using GitLabStubHost host = new(Created);

		await CreateAsync(host, new("gitlab", PROJECT, "Title", "x " + GitLabItems.Mark("another-key"))).ConfigureAwait(true);

		Assert.DoesNotContain("gb-idem-", Description(Assert.Single(host.Sent))!, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AUserThatCannotBeAsked_FailsBeforeAnythingIsCreated()
	{
		using GitLabStubHost host = new(new StubReply(GitLabReplies.SCOPE, HttpStatusCode.Forbidden), Created);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(host, Keyed())).ConfigureAwait(true);

		Assert.Contains("who it is", failure.Message, StringComparison.Ordinal);
		Assert.Contains("403", failure.Message, StringComparison.Ordinal);
		Assert.Single(host.Sent);
	}

	[Theory]
	[InlineData("", "Title", null, "bug")]
	[InlineData("..", "Title", null, "bug")]
	[InlineData(PROJECT, " ", null, "bug")]
	[InlineData(PROJECT, "Title", "", "bug")]
	[InlineData(PROJECT, "Title", "   ", "bug")]
	[InlineData(PROJECT, "Title", null, "bug,ops")]
	public async Task AnUnusableInput_FailsWithoutARequest(string project, string title, string? key, string label)
	{
		using GitLabStubHost host = new(Created);

		await Assert.ThrowsAsync<StepFailureException>(
			() => CreateAsync(host, new("gitlab", project, title, Labels: [label], IdempotencyKey: key))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task AnIssue_IsRead()
	{
		using GitLabStubHost host = new(new StubReply(GitLabItems.Issue(6, "It broke").ToJsonString()));

		GitLabGetIssueResultV1 result = await ReadAsync(host, 6).ConfigureAwait(true);

		Assert.Equal((6, "opened", "Found a bug", "It broke"), (result.Iid, result.State, result.Title, result.Description));
		Assert.Equal(["bug"], result.Labels);
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Get, sent.Method);
		Assert.Equal(ISSUES + "/6", sent.Address.AbsoluteUri);
	}

	[Fact]
	public async Task ALargeIssue_IsBounded()
	{
		JsonObject issue = GitLabItems.Issue(1, new string('d', 100_000));
		issue["title"] = new string('t', 5000);
		issue["labels"] = new JsonArray([.. Enumerable.Range(0, 500).Select(static _ => (JsonNode)new string('l', 1000))]);
		using GitLabStubHost host = new(new StubReply(issue.ToJsonString()));

		GitLabGetIssueResultV1 result = await ReadAsync(host, 1).ConfigureAwait(true);

		Assert.Equal(65_536, result.Description!.Length);
		Assert.Equal(1024, result.Title!.Length);
		Assert.Equal(100, result.Labels.Count);
		Assert.All(result.Labels, static label => Assert.Equal(256, label.Length));
	}

	[Theory]
	[InlineData("""{"iid":1,"state":"opened"}""")]
	[InlineData("""{"iid":1,"web_url":"https://gitlab.com/g/p/-/issues/1"}""")]
	[InlineData("""{"web_url":"https://gitlab.com/g/p/-/issues/1","state":"opened"}""")]
	public async Task AnAnswerWithoutNumberAddressOrState_Fails(string body)
	{
		using GitLabStubHost host = new(new StubReply(body));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host, 1)).ConfigureAwait(true);

		Assert.Contains("without its result", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("closed", """{"state_event":"close"}""")]
	[InlineData("opened", """{"state_event":"reopen"}""")]
	public async Task AnUpdate_SendsOnlyWhatChanges(string state, string body)
	{
		using GitLabStubHost host = new(new StubReply(GitLabItems.Issue(3).ToJsonString()));

		GitLabUpdateIssueResultV1 result = await UpdateAsync(host, new("gitlab", PROJECT, 3, State: state)).ConfigureAwait(true);

		Assert.Equal(3, result.Iid);
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Put, sent.Method);
		Assert.Equal(ISSUES + "/3", sent.Address.AbsoluteUri);
		Assert.Equal(body, sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
	}

	// An empty list removes every label, which is not the same as leaving the labels out.
	[Theory]
	[InlineData(new string[0], """{"title":"New","labels":""}""")]
	[InlineData(new[] { "bug", "ops" }, """{"title":"New","labels":"bug,ops"}""")]
	public async Task AnUpdateOfTheLabels_ReplacesThem(string[] labels, string body)
	{
		using GitLabStubHost host = new(new StubReply(GitLabItems.Issue(3).ToJsonString()));

		await UpdateAsync(host, new("gitlab", PROJECT, 3, Title: "New", Labels: labels)).ConfigureAwait(true);

		Assert.Equal(body, Assert.Single(host.Sent).Body);
	}

	[Theory]
	[InlineData(3, "open")]
	[InlineData(3, "Closed")]
	[InlineData(0, "closed")]
	public async Task AnUnusableUpdate_FailsWithoutARequest(long iid, string state)
	{
		using GitLabStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => UpdateAsync(host, new("gitlab", PROJECT, iid, State: state))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static GitLabCreateIssueRequestV1 Keyed(string? description = null)
		=> new("gitlab", PROJECT, "Found a bug", description, IdempotencyKey: GitLabItems.KEY);

	private static string? Description(SentRequest sent) => JsonNode.Parse(sent.Body!)!["description"]?.GetValue<string>();

	private static Task<GitLabCreateIssueResultV1> CreateAsync(GitLabStubHost host, GitLabCreateIssueRequestV1 request)
		=> host.Steps.CreateIssueV1Async(request, GitLabStubHost.Context("GitLab/CreateIssue"), GitLabStubHost.Cancel);

	private static Task<GitLabGetIssueResultV1> ReadAsync(GitLabStubHost host, long iid)
		=> host.Steps.GetIssueV1Async(new("gitlab", PROJECT, iid), GitLabStubHost.Context("GitLab/GetIssue"), GitLabStubHost.Cancel);

	private static Task<GitLabUpdateIssueResultV1> UpdateAsync(GitLabStubHost host, GitLabUpdateIssueRequestV1 request)
		=> host.Steps.UpdateIssueV1Async(request, GitLabStubHost.Context("GitLab/UpdateIssue"), GitLabStubHost.Cancel);
}

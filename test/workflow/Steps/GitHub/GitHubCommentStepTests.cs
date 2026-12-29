// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>
/// Covers <c>GitHub/AddComment</c>. GitHub lists the comments of an issue oldest first, so the search reads the last pages, which it finds from the
/// number of comments that the issue says it has.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitHubCommentStepTests
{
	private const string COMMENTS = "https://api.github.com/repos/octocat/Hello-World/issues/1/comments";

	private static StubReply Created => new(GitHubItems.Comment(900, "Done").ToJsonString(), HttpStatusCode.Created);

	[Fact]
	public async Task ACommentWithoutAKey_IsOnlyPosted()
	{
		using GitHubStubHost host = new(Created);

		GitHubAddCommentResultV1 result = await AddAsync(host, key: null).ConfigureAwait(true);

		Assert.Equal((900, "https://github.com/octocat/Hello-World/issues/1#issuecomment-900", false), (result.Id, result.Url, result.AlreadyExisted));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(COMMENTS, sent.Address.AbsoluteUri);
		Assert.Equal("""{"body":"Done"}""", sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
	}

	[Fact]
	public async Task ACommentWithAKey_LooksFirstAndMarksTheText()
	{
		using GitHubStubHost host = new(new StubReply(GitHubItems.Me), new StubReply(GitHubItems.Commented(0)), new StubReply("[]"), Created);

		GitHubAddCommentResultV1 result = await AddAsync(host).ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
		Assert.Equal(COMMENTS + "?per_page=100&page=1", host.Sent[2].Address.AbsoluteUri);
		Assert.Equal("Done\n\n" + GitHubItems.Mark(), JsonNode.Parse(host.Sent[3].Body!)!["body"]!.GetValue<string>());
	}

	[Fact]
	public async Task TheCommentOfAnEarlierRun_IsFound()
	{
		using GitHubStubHost host = new(
			new StubReply(GitHubItems.Me), new StubReply(GitHubItems.Commented(1)),
			new StubReply(GitHubItems.List(GitHubItems.Comment(5, "Done\n\n" + GitHubItems.Mark()))));

		GitHubAddCommentResultV1 result = await AddAsync(host).ConfigureAwait(true);

		Assert.Equal((5, "https://github.com/octocat/Hello-World/issues/1#issuecomment-5", true), (result.Id, result.Url, result.AlreadyExisted));
		Assert.DoesNotContain(host.Sent, static sent => sent.Method == HttpMethod.Post);
	}

	[Fact]
	public async Task TheMarkerOfAnotherAccount_DoesNotCount()
	{
		using GitHubStubHost host = new(
			new StubReply(GitHubItems.Me), new StubReply(GitHubItems.Commented(1)),
			new StubReply(GitHubItems.List(GitHubItems.Comment(5, GitHubItems.Mark(), GitHubItems.User(GitHubItems.OTHER)))), Created);

		GitHubAddCommentResultV1 result = await AddAsync(host).ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
		Assert.Equal(900, result.Id);
	}

	// 450 comments are five pages, of which the last three are read.
	[Fact]
	public async Task ALongThread_IsSearchedOnItsLastPages()
	{
		using GitHubStubHost host = new(
			new StubReply(GitHubItems.Me), new StubReply(GitHubItems.Commented(450)),
			new StubReply(GitHubItems.CommentPage(1000, 100)), new StubReply(GitHubItems.CommentPage(2000, 100)),
			new StubReply(GitHubItems.CommentPage(3000, 50)), Created);

		GitHubAddCommentResultV1 result = await AddAsync(host).ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
		Assert.Equal(
			[COMMENTS + "?per_page=100&page=3", COMMENTS + "?per_page=100&page=4", COMMENTS + "?per_page=100&page=5"],
			host.Sent.Skip(2).Take(3).Select(static sent => sent.Address.AbsoluteUri));
	}

	// The number of comments can lag behind the list, so a full page is followed by the next one.
	[Fact]
	public async Task ACountThatLags_DoesNotHideTheNewestComment()
	{
		using GitHubStubHost host = new(
			new StubReply(GitHubItems.Me), new StubReply(GitHubItems.Commented(100)),
			new StubReply(GitHubItems.CommentPage(1000, 100)),
			new StubReply(GitHubItems.List(GitHubItems.Comment(5, GitHubItems.Mark()))));

		GitHubAddCommentResultV1 result = await AddAsync(host).ConfigureAwait(true);

		Assert.True(result.AlreadyExisted);
		Assert.Equal(5, result.Id);
	}

	// However the pages look, the search ends.
	[Fact]
	public async Task TheSearch_ReadsABoundedNumberOfPages()
	{
		using GitHubStubHost host = new(
			new StubReply(GitHubItems.Me), new StubReply(GitHubItems.Commented(0)),
			new StubReply(GitHubItems.CommentPage(1, 100)), new StubReply(GitHubItems.CommentPage(1, 100)),
			new StubReply(GitHubItems.CommentPage(1, 100)), new StubReply(GitHubItems.CommentPage(1, 100)), Created);

		await AddAsync(host).ConfigureAwait(true);

		Assert.Equal(4, host.Sent.Count(static sent => sent.Address.Query.Contains("page=", StringComparison.Ordinal)));
		Assert.Equal(HttpMethod.Post, host.Sent[^1].Method);
	}

	[Theory]
	[InlineData(0, "Done")]
	[InlineData(1, "")]
	[InlineData(1, "  ")]
	public async Task AnUnusableInput_FailsWithoutARequest(long number, string body)
	{
		using GitHubStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.AddCommentV1Async(
			new("github", "octocat", "Hello-World", number, body), GitHubStubHost.Context("GitHub/AddComment"), GitHubStubHost.Cancel))
			.ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static Task<GitHubAddCommentResultV1> AddAsync(GitHubStubHost host, string? key = GitHubItems.KEY)
		=> host.Steps.AddCommentV1Async(
			new("github", "octocat", "Hello-World", 1, "Done", key), GitHubStubHost.Context("GitHub/AddComment"), GitHubStubHost.Cancel);
}

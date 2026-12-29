// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using GoldBull.Workflow.Steps.GitHub.Internal;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>
/// Covers how the client reads a list. GitHub names the next page in the <c>Link</c> header with the relation <c>next</c>, gives at most 100 items on
/// a page, and writes the link with the path <c>repositories/{id}</c> rather than the one that was asked for.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitHubClientPagingTests
{
	private const string PATH = "repos/octocat/Hello-World/issues?state=all";

	private const string ADDRESS = "https://api.github.com/repos/octocat/Hello-World/issues";

	[Fact]
	public async Task APageWithoutANextLink_EndsTheList()
	{
		using GitHubStubHost host = new(new StubReply(
			GitHubReplies.Page(1, 2), Headers: ("Link", """<https://api.github.com/repositories/1/issues?page=1>; rel="prev" """)));

		GitHubReply<IReadOnlyList<IssueReply>> list = await ListAsync(host, 300).ConfigureAwait(true);

		Assert.Equal(new long[] { 1, 2 }, list.Body.Select(static issue => issue.Number));
		Assert.False(list.Truncated);
		Assert.Equal(ADDRESS + "?state=all&per_page=100", Assert.Single(host.Sent).Address.AbsoluteUri);
	}

	// Only the query of the link is followed, so the path limits of a connection still hold.
	[Fact]
	public async Task ANextLink_IsReadAtTheSamePathWithItsQuery()
	{
		using GitHubStubHost host = new(
			Linked(GitHubReplies.Page(1, 2), "state=all&per_page=100&page=2"), new StubReply(GitHubReplies.Page(3, 2)));

		GitHubReply<IReadOnlyList<IssueReply>> list = await ListAsync(host, 300).ConfigureAwait(true);

		Assert.Equal(new long[] { 1, 2, 3, 4 }, list.Body.Select(static issue => issue.Number));
		Assert.False(list.Truncated);
		Assert.Equal(ADDRESS + "?state=all&per_page=100&page=2", host.Sent[1].Address.AbsoluteUri);
	}

	[Fact]
	public async Task ALinkToAnotherHost_IsNotFollowedThere()
	{
		using GitHubStubHost host = new(
			new StubReply(GitHubReplies.Page(1, 1), Headers: ("Link", """<https://example.com/steal?page=2>; rel="next" """)),
			new StubReply(GitHubReplies.Page(2, 1)));

		await ListAsync(host, 300).ConfigureAwait(true);

		Assert.Equal(ADDRESS + "?page=2", host.Sent[1].Address.AbsoluteUri);
	}

	[Fact]
	public async Task ALaterPage_IsNotReadPastTheLimitOfPages()
	{
		using GitHubStubHost host = new(
			Linked(GitHubReplies.Page(1, 1), "page=2"), Linked(GitHubReplies.Page(2, 1), "page=3"), Linked(GitHubReplies.Page(3, 1), "page=4"),
			Linked(GitHubReplies.Page(4, 1), "page=5"));

		GitHubReply<IReadOnlyList<IssueReply>> list = await ListAsync(host, 300).ConfigureAwait(true);

		Assert.Equal(3, host.Sent.Count);
		Assert.Equal(3, list.Body.Count);
		Assert.True(list.Truncated);
	}

	// Whatever a caller asks for, one list holds no more than 300 items.
	[Fact]
	public async Task TheNumberOfItems_IsBounded()
	{
		using GitHubStubHost host = new(
			Linked(GitHubReplies.Page(1, 200), "page=2"), Linked(GitHubReplies.Page(201, 200), "page=3"));

		GitHubReply<IReadOnlyList<IssueReply>> list = await ListAsync(host, int.MaxValue).ConfigureAwait(true);

		Assert.Equal(300, list.Body.Count);
		Assert.Equal(2, host.Sent.Count);
		Assert.True(list.Truncated);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(30)]
	public async Task ASmallLimit_AsksForNoMoreOnAPage(int maxItems)
	{
		using GitHubStubHost host = new(Linked(GitHubReplies.Page(1, maxItems), "page=2"));

		GitHubReply<IReadOnlyList<IssueReply>> list = await ListAsync(host, maxItems).ConfigureAwait(true);

		Assert.Equal(maxItems, list.Body.Count);
		Assert.True(list.Truncated);
		Assert.EndsWith(
			string.Create(CultureInfo.InvariantCulture, $"&per_page={maxItems}"), Assert.Single(host.Sent).Address.AbsoluteUri,
			StringComparison.Ordinal);
	}

	// A search stops at the item it looks for, so that no further page is read.
	[Fact]
	public async Task TheItemThatIsLookedFor_EndsTheReading()
	{
		using GitHubStubHost host = new(Linked(GitHubReplies.Page(1, 3), "page=2"));

		GitHubReply<IReadOnlyList<IssueReply>> list = await host.Client.ListAsync(
			GitHubReplies.Call(), PATH, GitHubReplies.Issues, 300, static issue => issue.Number == 2, GitHubStubHost.Cancel).ConfigureAwait(true);

		Assert.Equal(new long[] { 1, 2 }, list.Body.Select(static issue => issue.Number));
		Assert.Single(host.Sent);
	}

	[Fact]
	public async Task APageThatIsNamedAgain_IsNotReadTwice()
	{
		using GitHubStubHost host = new(Linked(GitHubReplies.Page(1, 1), "page=2"), Linked(GitHubReplies.Page(2, 1), "page=2"));

		GitHubReply<IReadOnlyList<IssueReply>> list = await ListAsync(host, 300).ConfigureAwait(true);

		Assert.Equal(2, host.Sent.Count);
		Assert.True(list.Truncated);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public async Task ALimitThatIsNotAboveZero_IsRefused(int maxItems)
	{
		using GitHubStubHost host = new();

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ListAsync(host, maxItems)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static StubReply Linked(string body, string query)
		=> new(body, Headers: ("Link", $"""
			<https://api.github.com/repositories/1/issues?{query}>; rel="next", <https://api.github.com/repositories/1/issues?page=9>; rel="last"
			"""));

	private static Task<GitHubReply<IReadOnlyList<IssueReply>>> ListAsync(GitHubStubHost host, int maxItems)
		=> host.Client.ListAsync(GitHubReplies.Call(), PATH, GitHubReplies.Issues, maxItems, until: null, GitHubStubHost.Cancel);
}

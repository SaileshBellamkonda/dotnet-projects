// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using GoldBull.Workflow.Steps.GitLab.Internal;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>
/// Covers the reading of a list. GitLab names the next page in a <c>Link</c> header with <c>rel="next"</c>, for offset and for keyset pagination,
/// and writes a project by its id there.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitLabClientPagingTests
{
	private const string PATH = "projects/group%2Fproject/issues?state=all";

	private const string ADDRESS = "https://gitlab.com/api/v4/projects/group%2Fproject/issues";

	[Fact]
	public async Task APageWithoutANextLink_EndsTheList()
	{
		using GitLabStubHost host = new(new StubReply(
			GitLabReplies.Page(1, 2), Headers: ("Link", """<https://gitlab.com/api/v4/projects/42/issues?page=1>; rel="prev" """)));

		GitLabReply<IReadOnlyList<IssueReply>> list = await ListAsync(host, 300).ConfigureAwait(true);

		Assert.Equal(new long[] { 1, 2 }, list.Body.Select(static issue => issue.Iid));
		Assert.False(list.Truncated);
		Assert.Equal(ADDRESS + "?state=all&per_page=100", Assert.Single(host.Sent).Address.AbsoluteUri);
	}

	// Only the query of the link is followed, so the path limits of a connection still hold.
	[Fact]
	public async Task ANextLink_IsReadAtTheSamePathWithItsQuery()
	{
		using GitLabStubHost host = new(
			Linked(GitLabReplies.Page(1, 2), "state=all&per_page=100&page=2"), new StubReply(GitLabReplies.Page(3, 2)));

		GitLabReply<IReadOnlyList<IssueReply>> list = await ListAsync(host, 300).ConfigureAwait(true);

		Assert.Equal(new long[] { 1, 2, 3, 4 }, list.Body.Select(static issue => issue.Iid));
		Assert.False(list.Truncated);
		Assert.Equal(ADDRESS + "?state=all&per_page=100&page=2", host.Sent[1].Address.AbsoluteUri);
	}

	[Fact]
	public async Task ALinkToAnotherHost_IsNotFollowedThere()
	{
		using GitLabStubHost host = new(
			new StubReply(GitLabReplies.Page(1, 1), Headers: ("Link", """<https://example.com/steal?page=2>; rel="next" """)),
			new StubReply(GitLabReplies.Page(2, 1)));

		await ListAsync(host, 300).ConfigureAwait(true);

		Assert.Equal(ADDRESS + "?page=2", host.Sent[1].Address.AbsoluteUri);
	}

	[Fact]
	public async Task ALaterPage_IsNotReadPastTheLimitOfPages()
	{
		using GitLabStubHost host = new(
			Linked(GitLabReplies.Page(1, 1), "page=2"), Linked(GitLabReplies.Page(2, 1), "page=3"), Linked(GitLabReplies.Page(3, 1), "page=4"),
			Linked(GitLabReplies.Page(4, 1), "page=5"));

		GitLabReply<IReadOnlyList<IssueReply>> list = await ListAsync(host, 300).ConfigureAwait(true);

		Assert.Equal(3, host.Sent.Count);
		Assert.Equal(3, list.Body.Count);
		Assert.True(list.Truncated);
	}

	// Whatever a caller asks for, one list holds no more than 300 items.
	[Fact]
	public async Task TheNumberOfItems_IsBounded()
	{
		using GitLabStubHost host = new(
			Linked(GitLabReplies.Page(1, 200), "page=2"), Linked(GitLabReplies.Page(201, 200), "page=3"));

		GitLabReply<IReadOnlyList<IssueReply>> list = await ListAsync(host, int.MaxValue).ConfigureAwait(true);

		Assert.Equal(300, list.Body.Count);
		Assert.Equal(2, host.Sent.Count);
		Assert.True(list.Truncated);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(30)]
	public async Task ASmallLimit_AsksForNoMoreOnAPage(int maxItems)
	{
		using GitLabStubHost host = new(Linked(GitLabReplies.Page(1, maxItems), "page=2"));

		GitLabReply<IReadOnlyList<IssueReply>> list = await ListAsync(host, maxItems).ConfigureAwait(true);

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
		using GitLabStubHost host = new(Linked(GitLabReplies.Page(1, 3), "page=2"));

		GitLabReply<IReadOnlyList<IssueReply>> list = await host.Client.ListAsync(
			GitLabReplies.Call(), PATH, GitLabReplies.Issues, 300, static issue => issue.Iid == 2, GitLabStubHost.Cancel).ConfigureAwait(true);

		Assert.Equal(new long[] { 1, 2 }, list.Body.Select(static issue => issue.Iid));
		Assert.Single(host.Sent);
	}

	[Fact]
	public async Task APageThatIsNamedAgain_IsNotReadTwice()
	{
		using GitLabStubHost host = new(Linked(GitLabReplies.Page(1, 1), "page=2"), Linked(GitLabReplies.Page(2, 1), "page=2"));

		GitLabReply<IReadOnlyList<IssueReply>> list = await ListAsync(host, 300).ConfigureAwait(true);

		Assert.Equal(2, host.Sent.Count);
		Assert.True(list.Truncated);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public async Task ALimitThatIsNotAboveZero_IsRefused(int maxItems)
	{
		using GitLabStubHost host = new();

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ListAsync(host, maxItems)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static StubReply Linked(string body, string query)
		=> new(body, Headers: ("Link", $"""
			<https://gitlab.com/api/v4/projects/42/issues?{query}>; rel="next", <https://gitlab.com/api/v4/projects/42/issues?page=9>; rel="last"
			"""));

	private static Task<GitLabReply<IReadOnlyList<IssueReply>>> ListAsync(GitLabStubHost host, int maxItems)
		=> host.Client.ListAsync(GitLabReplies.Call(), PATH, GitLabReplies.Issues, maxItems, until: null, GitLabStubHost.Cancel);
}

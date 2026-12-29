// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Steps.AzureDevOps.Internal;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>
/// Covers the reading of a list. Azure DevOps gives the items in <c>value</c> and names the next page in the header
/// <c>x-ms-continuationtoken</c>, which the next request sends back as <c>continuationToken</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureDevOpsClientPagingTests
{
	private const string PATH = "web/_apis/git/refs?filter=heads";

	private const string ADDRESS = "https://dev.azure.com/fabrikam/web/_apis/git/refs?filter=heads&api-version=7.1";

	[Fact]
	public async Task APageWithoutAToken_EndsTheList()
	{
		using AzureDevOpsStubHost host = new(new StubReply(AzureDevOpsReplies.Page(1, 2)));

		AzureDevOpsReply<IReadOnlyList<PullRequestReply>> list = await ListAsync(host, 300).ConfigureAwait(true);

		Assert.Equal(new long[] { 1, 2 }, list.Body.Select(static item => item.PullRequestId));
		Assert.False(list.Truncated);
		Assert.Equal(ADDRESS, Assert.Single(host.Sent).Address.AbsoluteUri);
	}

	// The token is escaped, so that what the service sends cannot add to the query.
	[Fact]
	public async Task AToken_IsSentBackWithTheNextRequest()
	{
		using AzureDevOpsStubHost host = new(
			Continued(AzureDevOpsReplies.Page(1, 2), "a b&filter=tags"), new StubReply(AzureDevOpsReplies.Page(3, 2)));

		AzureDevOpsReply<IReadOnlyList<PullRequestReply>> list = await ListAsync(host, 300).ConfigureAwait(true);

		Assert.Equal(new long[] { 1, 2, 3, 4 }, list.Body.Select(static item => item.PullRequestId));
		Assert.False(list.Truncated);
		Assert.Equal(ADDRESS + "&continuationToken=a%20b%26filter%3Dtags", host.Sent[1].Address.AbsoluteUri);
	}

	[Fact]
	public async Task ALaterPage_IsNotReadPastTheLimitOfPages()
	{
		using AzureDevOpsStubHost host = new(
			Continued(AzureDevOpsReplies.Page(1, 1), "2"), Continued(AzureDevOpsReplies.Page(2, 1), "3"),
			Continued(AzureDevOpsReplies.Page(3, 1), "4"), Continued(AzureDevOpsReplies.Page(4, 1), "5"));

		AzureDevOpsReply<IReadOnlyList<PullRequestReply>> list = await ListAsync(host, 300).ConfigureAwait(true);

		Assert.Equal(3, host.Sent.Count);
		Assert.Equal(3, list.Body.Count);
		Assert.True(list.Truncated);
	}

	// Whatever a caller asks for, one list holds no more than 300 items.
	[Fact]
	public async Task TheNumberOfItems_IsBounded()
	{
		using AzureDevOpsStubHost host = new(
			Continued(AzureDevOpsReplies.Page(1, 200), "2"), Continued(AzureDevOpsReplies.Page(201, 200), "3"));

		AzureDevOpsReply<IReadOnlyList<PullRequestReply>> list = await ListAsync(host, int.MaxValue).ConfigureAwait(true);

		Assert.Equal(300, list.Body.Count);
		Assert.Equal(2, host.Sent.Count);
		Assert.True(list.Truncated);
	}

	[Theory]
	[InlineData(2, false)]
	[InlineData(1, true)]
	public async Task ASmallLimit_CutsThePage(int maxItems, bool truncated)
	{
		using AzureDevOpsStubHost host = new(new StubReply(AzureDevOpsReplies.Page(1, 2)));

		AzureDevOpsReply<IReadOnlyList<PullRequestReply>> list = await ListAsync(host, maxItems).ConfigureAwait(true);

		Assert.Equal(maxItems, list.Body.Count);
		Assert.Equal(truncated, list.Truncated);
	}

	// A search stops at the item it looks for, so that no further page is read.
	[Fact]
	public async Task TheItemThatIsLookedFor_EndsTheReading()
	{
		using AzureDevOpsStubHost host = new(Continued(AzureDevOpsReplies.Page(1, 3), "2"));

		AzureDevOpsReply<IReadOnlyList<PullRequestReply>> list = await host.Client.ListAsync(
			AzureDevOpsReplies.Call(), PATH, AzureDevOpsReplies.PullRequests, 300, static item => item.PullRequestId == 2,
			AzureDevOpsStubHost.Cancel).ConfigureAwait(true);

		Assert.Equal(new long[] { 1, 2 }, list.Body.Select(static item => item.PullRequestId));
		Assert.Single(host.Sent);
	}

	[Fact]
	public async Task ATokenThatIsNamedAgain_IsNotReadTwice()
	{
		using AzureDevOpsStubHost host = new(Continued(AzureDevOpsReplies.Page(1, 1), "2"), Continued(AzureDevOpsReplies.Page(2, 1), "2"));

		AzureDevOpsReply<IReadOnlyList<PullRequestReply>> list = await ListAsync(host, 300).ConfigureAwait(true);

		Assert.Equal(2, host.Sent.Count);
		Assert.True(list.Truncated);
	}

	[Theory]
	[InlineData("{}")]
	[InlineData("[]")]
	public async Task APageWithoutItsItems_Fails(string body)
	{
		using AzureDevOpsStubHost host = new(new StubReply(body));

		await Assert.ThrowsAsync<StepFailureException>(() => ListAsync(host, 300)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public async Task ALimitThatIsNotAboveZero_IsRefused(int maxItems)
	{
		using AzureDevOpsStubHost host = new();

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ListAsync(host, maxItems)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static StubReply Continued(string body, string token) => new(body, Headers: ("x-ms-continuationtoken", token));

	private static Task<AzureDevOpsReply<IReadOnlyList<PullRequestReply>>> ListAsync(AzureDevOpsStubHost host, int maxItems)
		=> host.Client.ListAsync(
			AzureDevOpsReplies.Call(), PATH, AzureDevOpsReplies.PullRequests, maxItems, until: null, AzureDevOpsStubHost.Cancel);
}

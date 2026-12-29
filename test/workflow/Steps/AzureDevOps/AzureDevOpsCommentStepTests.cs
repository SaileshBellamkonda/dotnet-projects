// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>
/// Covers <c>AzureDevOps/AddWorkItemComment</c> over the comments of a work item, which are in preview. A comment takes its format in the query,
/// and the list names the next page in its body. A comment with a key ends with a line that names it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureDevOpsCommentStepTests
{
	private const string PROJECT = "web";

	private const string COMMENTS = "https://dev.azure.com/fabrikam/web/_apis/wit/workItems/7/comments";

	private const string ADD = COMMENTS + "?format=html&api-version=7.1-preview.4";

	private const string LIST = COMMENTS + "?$top=200&order=desc&api-version=7.1-preview.4";

	private static StubReply Added => new(AzureDevOpsItems.Comment(50, "added").ToJsonString());

	private static string Marked => "Done<br><br>" + AzureDevOpsItems.Mark();

	[Fact]
	public async Task ACommentWithoutAKey_IsOnlyAdded()
	{
		using AzureDevOpsStubHost host = new(Added);

		AzureDevOpsAddWorkItemCommentResultV1 result = await AddAsync(host, "<b>Done</b> & @<d291b0c4>\nreally").ConfigureAwait(true);

		Assert.Equal((50, false), (result.CommentId, result.AlreadyExisted));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(ADD, sent.Address.AbsoluteUri);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.Equal("&lt;b&gt;Done&lt;/b&gt; &amp; @&lt;d291b0c4&gt;<br>really", Text(sent));
	}

	// The documentation names the number of a comment both id and commentId.
	[Fact]
	public async Task ACommentNamedById_IsRead()
	{
		using AzureDevOpsStubHost host = new(new StubReply("""{"id":51,"text":"Done"}"""));

		AzureDevOpsAddWorkItemCommentResultV1 result = await AddAsync(host, "Done").ConfigureAwait(true);

		Assert.Equal(51, result.CommentId);
	}

	[Fact]
	public async Task ACommentWithAKey_LooksFirstAndEndsWithTheLineOfTheKey()
	{
		using AzureDevOpsStubHost host = new(
			new StubReply(AzureDevOpsItems.CONNECTION_DATA), new StubReply(AzureDevOpsItems.Comments(null)), Added);

		AzureDevOpsAddWorkItemCommentResultV1 result = await AddAsync(host, "Done", AzureDevOpsItems.KEY).ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
		Assert.Equal(LIST, host.Sent[1].Address.AbsoluteUri);
		Assert.Equal(Marked, Text(host.Sent[2]));
	}

	[Fact]
	public async Task ARepeatedRun_FindsTheCommentOfTheFirst()
	{
		using AzureDevOpsStubHost host = new(
			new StubReply(AzureDevOpsItems.CONNECTION_DATA),
			new StubReply(AzureDevOpsItems.Comments(null, AzureDevOpsItems.Comment(50, Marked))));

		AzureDevOpsAddWorkItemCommentResultV1 result = await AddAsync(host, "Done", AzureDevOpsItems.KEY).ConfigureAwait(true);

		Assert.Equal((50, true), (result.CommentId, result.AlreadyExisted));
		Assert.DoesNotContain(host.Sent, static sent => sent.Method == HttpMethod.Post);
	}

	[Fact]
	public async Task ALineOfAnotherUserOrKey_DoesNotCount()
	{
		string page = AzureDevOpsItems.Comments(
			null,
			AzureDevOpsItems.Comment(1, Marked, AzureDevOpsItems.OTHER),
			AzureDevOpsItems.Comment(2, AzureDevOpsItems.Mark("another-key")),
			AzureDevOpsItems.Comment(3, "no line at all"));
		using AzureDevOpsStubHost host = new(new StubReply(AzureDevOpsItems.CONNECTION_DATA), new StubReply(page), Added);

		AzureDevOpsAddWorkItemCommentResultV1 result = await AddAsync(host, "Done", AzureDevOpsItems.KEY).ConfigureAwait(true);

		Assert.Equal((50, false), (result.CommentId, result.AlreadyExisted));
	}

	[Fact]
	public async Task ACommentOnALaterPage_IsFound()
	{
		using AzureDevOpsStubHost host = new(
			new StubReply(AzureDevOpsItems.CONNECTION_DATA),
			new StubReply(AzureDevOpsItems.Comments("next/2", AzureDevOpsItems.Comment(9, "newer"))),
			new StubReply(AzureDevOpsItems.Comments(null, AzureDevOpsItems.Comment(8, Marked))));

		AzureDevOpsAddWorkItemCommentResultV1 result = await AddAsync(host, "Done", AzureDevOpsItems.KEY).ConfigureAwait(true);

		Assert.Equal((8, true), (result.CommentId, result.AlreadyExisted));
		Assert.Equal(LIST + "&continuationToken=next%2F2", host.Sent[2].Address.AbsoluteUri);
	}

	// Three pages are read at most, and a page that was named before is not read again.
	[Theory]
	[InlineData(new[] { "a", "b", "c", "d" }, 3)]
	[InlineData(new[] { "a", "a" }, 2)]
	public async Task TheSearch_IsBounded(string[] tokens, int pages)
	{
		using AzureDevOpsStubHost host = new(new StubReply(AzureDevOpsItems.CONNECTION_DATA));
		host.Replies.AddRange(tokens.Take(pages).Select(static token => new StubReply(AzureDevOpsItems.Comments(token))));
		host.Replies.Add(Added);

		await AddAsync(host, "Done", AzureDevOpsItems.KEY).ConfigureAwait(true);

		Assert.Equal(pages + 2, host.Sent.Count);
		Assert.Equal(HttpMethod.Post, host.Sent[^1].Method);
	}

	// Text of workflow input cannot claim a key: what looks like a line of one is broken.
	[Fact]
	public async Task ALineOfAKeyInTheInput_IsBroken()
	{
		using AzureDevOpsStubHost host = new(Added);

		await AddAsync(host, "x " + AzureDevOpsItems.Mark("another-key").ToUpperInvariant()).ConfigureAwait(true);

		Assert.DoesNotContain("gb-idem-", Text(Assert.Single(host.Sent)), StringComparison.OrdinalIgnoreCase);
	}

	[Theory]
	[InlineData(7, " ", null)]
	[InlineData(0, "Done", null)]
	[InlineData(7, "Done", " ")]
	public async Task AnUnusableInput_FailsWithoutARequest(long workItemId, string text, string? key)
	{
		using AzureDevOpsStubHost host = new(Added);

		await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.AddWorkItemCommentV1Async(
			new("azuredevops", PROJECT, workItemId, text, key), AzureDevOpsStubHost.Context("AzureDevOps/AddWorkItemComment"),
			AzureDevOpsStubHost.Cancel)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static string Text(SentRequest sent) => (string)JsonNode.Parse(sent.Body!)!["text"]!;

	private static Task<AzureDevOpsAddWorkItemCommentResultV1> AddAsync(AzureDevOpsStubHost host, string text, string? key = null)
		=> host.Steps.AddWorkItemCommentV1Async(
			new("azuredevops", PROJECT, 7, text, key), AzureDevOpsStubHost.Context("AzureDevOps/AddWorkItemComment"), AzureDevOpsStubHost.Cancel);
}

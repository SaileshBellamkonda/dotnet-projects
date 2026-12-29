// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Utils.Markers;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>
/// Covers <c>Jira/AddComment</c>. A comment of the platform API has no hidden text, so the marker of a key is a property of the comment. The list
/// of the comments of an issue does not give properties; <c>comment/list</c> with <c>expand=properties</c> does, for the ids it is asked for.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JiraCommentStepTests
{
	private const string KEY = "order-7";

	private static readonly string _marker = IdempotencyMarker.For(KEY);

	private static StubReply Myself => new(JiraIssueReplies.MYSELF);

	private static StubReply Added => new("""{"id":"10100","self":"https://your-domain.atlassian.net/rest/api/3/issue/10012/comment/10100"}""", HttpStatusCode.Created);

	[Fact]
	public async Task AComment_IsAddedAsADocument()
	{
		using JiraStubHost host = new(Added);

		JiraAddCommentResultV1 result = await AddAsync(host, new JiraAddCommentRequestV1("jira", "OPS-12", "Done\n[~accountid:1]"))
			.ConfigureAwait(true);

		Assert.Equal(("10100", false), (result.CommentId, result.AlreadyExisted));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(JiraStubHost.BASE_ADDRESS + "rest/api/3/issue/OPS-12/comment", sent.Address.AbsoluteUri);
		Assert.Equal(
			"""{"body":{"type":"doc","version":1,"content":[{"type":"paragraph","content":[{"type":"text","text":"Done"},{"type":"hardBreak"},{"type":"text","text":"[~accountid:1]"}]}]}}""",
			sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.Equal("Jira/AddComment", Assert.Single(host.ClientSteps));
	}

	[Fact]
	public async Task WithAKey_AndNoCommentOfTheAccount_TheCommentGetsTheProperty()
	{
		using JiraStubHost host = new(
			Myself, new StubReply($$$"""{"comments":[{"id":"9","author":{"accountId":"{{{JiraIssueReplies.OTHER}}}"} }]}"""), Added);

		JiraAddCommentResultV1 result = await AddAsync(host, Request()).ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
		Assert.Equal(3, host.Sent.Count);
		Assert.Equal(
			JiraStubHost.BASE_ADDRESS + "rest/api/3/issue/OPS-12/comment?orderBy=-created&maxResults=100", host.Sent[1].Address.AbsoluteUri);
		Assert.EndsWith($$$""","properties":[{"key":"{{{_marker}}}","value":"{{{_marker}}}"}]}""", host.Sent[2].Body, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ARepeat_ReturnsTheCommentAndAddsNothing()
	{
		using JiraStubHost host = new(Myself, Own(11, 12), new StubReply(Listed((11, "other"), (12, _marker))));

		JiraAddCommentResultV1 result = await AddAsync(host, Request()).ConfigureAwait(true);

		Assert.Equal(("12", true), (result.CommentId, result.AlreadyExisted));
		Assert.Equal(3, host.Sent.Count);
		Assert.Equal(HttpMethod.Post, host.Sent[2].Method);
		Assert.Equal(JiraStubHost.BASE_ADDRESS + "rest/api/3/comment/list?expand=properties", host.Sent[2].Address.AbsoluteUri);
		Assert.Equal("""{"ids":[11,12]}""", host.Sent[2].Body);
	}

	// Another user can put the property on a comment of their own, which the list of the comments already leaves out; the properties are checked
	// for the author again.
	[Fact]
	public async Task AMarkerOfAnotherAccount_DoesNotCount()
	{
		string listed = $$$"""{"values":[{"id":"11","author":{"accountId":"{{{JiraIssueReplies.OTHER}}}"},"properties":[{"key":"{{{_marker}}}"} ]} ]}""";
		using JiraStubHost host = new(Myself, Own(11), new StubReply(listed), Added);

		JiraAddCommentResultV1 result = await AddAsync(host, Request()).ConfigureAwait(true);

		Assert.Equal(("10100", false), (result.CommentId, result.AlreadyExisted));
	}

	[Theory]
	[InlineData("""{}""", null)]
	[InlineData(null, """{}""")]
	public async Task ASearchWithoutItsResult_AddsNothing(string? comments, string? listed)
	{
		using JiraStubHost host = new(Myself, comments is null ? Own(11) : new StubReply(comments), new StubReply(listed ?? "{}"), Added);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => AddAsync(host, Request())).ConfigureAwait(true);

		Assert.Contains("without its result", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(host.Sent, static sent => sent.Method == HttpMethod.Post && sent.Address.AbsolutePath.EndsWith("/comment", StringComparison.Ordinal));
	}

	[Fact]
	public async Task AnAnswerWithoutTheComment_Fails()
	{
		using JiraStubHost host = new(new StubReply("{}", HttpStatusCode.Created));

		await Assert.ThrowsAsync<StepFailureException>(
			() => AddAsync(host, new JiraAddCommentRequestV1("jira", "OPS-12", "Done"))).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("OPS-12", " ", null)]
	[InlineData("OPS-12", "Done", " ")]
	[InlineData("OPS-12/comment", "Done", null)]
	public async Task ACommentThatCannotBeUsed_SendsNothing(string issue, string text, string? key)
	{
		using JiraStubHost host = new(Added);

		await Assert.ThrowsAsync<StepFailureException>(
			() => AddAsync(host, new JiraAddCommentRequestV1("jira", issue, text, key))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static JiraAddCommentRequestV1 Request() => new("jira", "OPS-12", "Done", KEY);

	// The comments of the issue, all of the account of the connection
	private static StubReply Own(params int[] ids)
		=> new("""{"comments":[""" + string.Join(',', ids.Select(static id => string.Create(
			CultureInfo.InvariantCulture, $$$"""{"id":"{{{id}}}","author":{"accountId":"{{{JiraIssueReplies.ME}}}"} }"""))) + "]}");

	// The answer of comment/list, with the property of each comment
	private static string Listed(params (int Id, string Property)[] comments)
		=> """{"values":[""" + string.Join(',', comments.Select(static comment => string.Create(
			CultureInfo.InvariantCulture,
			$$$"""{"id":"{{{comment.Id}}}","author":{"accountId":"{{{JiraIssueReplies.ME}}}"},"properties":[{"key":"{{{comment.Property}}}","value":"x"} ]}"""))) + "]}";

	private static Task<JiraAddCommentResultV1> AddAsync(JiraStubHost host, JiraAddCommentRequestV1 request)
		=> host.Steps.AddCommentV1Async(request, JiraStubHost.Context("Jira/AddComment"), JiraStubHost.Cancel);
}

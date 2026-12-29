// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json;

using GoldBull.Utils.Markers;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>
/// Covers <c>JiraServiceDesk/AddComment</c> and <c>JiraServiceDesk/Transition</c>. A comment is one that only agents see unless the input makes it
/// public. The service desk API takes no property, so the label of an idempotency key is written onto a comment after it is added.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JiraServiceDeskActionTests
{
	private const string KEY = "order-7";

	private const string COMMENTS = JiraStubHost.BASE_ADDRESS + "rest/servicedeskapi/request/HELP-12/comment";

	private const string TRANSITIONS = JiraStubHost.BASE_ADDRESS + "rest/servicedeskapi/request/HELP-12/transition";

	private static readonly string _marker = IdempotencyMarker.For(KEY);

	private static StubReply Added => new(JiraServiceDeskReplies.COMMENT, HttpStatusCode.Created);

	private static StubReply Done => new(string.Empty, HttpStatusCode.NoContent);

	[Fact]
	public async Task AComment_IsInternalUnlessTheInputSaysOtherwise()
	{
		using JiraStubHost host = new(Added);

		JiraServiceDeskAddCommentResultV1 result = await CommentAsync(host, Comment()).ConfigureAwait(true);

		Assert.Equal(("1000", false, false), (result.CommentId, result.Public, result.AlreadyExisted));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(COMMENTS, sent.Address.AbsoluteUri);
		Assert.Equal("""{"body":"done","public":false}""", sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.DoesNotContain("X-ExperimentalApi", sent.Headers, StringComparison.OrdinalIgnoreCase);
		Assert.Equal("JiraServiceDesk/AddComment", Assert.Single(host.ClientSteps));
	}

	[Fact]
	public async Task APublicComment_IsSentAsOne()
	{
		using JiraStubHost host = new(new StubReply(JiraServiceDeskReplies.PUBLIC_COMMENT, HttpStatusCode.Created));

		JiraServiceDeskAddCommentResultV1 result = await CommentAsync(host, Comment() with { Public = true }).ConfigureAwait(true);

		Assert.True(result.Public);
		Assert.Equal("""{"body":"done","public":true}""", Assert.Single(host.Sent).Body);
	}

	[Fact]
	public async Task TheText_IsSentWithItsMarkupEscaped()
	{
		using JiraStubHost host = new(Added);

		_ = await CommentAsync(host, Comment() with { Text = "[~accountid:42] {code}" }).ConfigureAwait(true);

		using JsonDocument body = JsonDocument.Parse(Assert.Single(host.Sent).Body!);
		Assert.Equal(@"\[\~accountid:42\] \{code\}", body.RootElement.GetProperty("body").GetString());
	}

	// The customer may already read it, which the workflow must not take for an internal comment.
	[Fact]
	public async Task AnInternalCommentThatJiraMadePublic_FailsTheStep()
	{
		using JiraStubHost host = new(new StubReply(JiraServiceDeskReplies.PUBLIC_COMMENT, HttpStatusCode.Created));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => CommentAsync(host, Comment())).ConfigureAwait(true);

		Assert.Contains("comment '1000'", failure.Message, StringComparison.Ordinal);
		Assert.Contains("customer", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task WithAKey_TheCommentGetsItsPropertyAfterItIsAdded()
	{
		using JiraStubHost host = new(
			new StubReply(JiraIssueReplies.MYSELF), new StubReply("""{"comments":[]}"""), Added, new StubReply(string.Empty, HttpStatusCode.Created));

		JiraServiceDeskAddCommentResultV1 result = await CommentAsync(host, Comment(KEY)).ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
		Assert.Equal(
			[
				(HttpMethod.Get, JiraStubHost.BASE_ADDRESS + "rest/api/3/myself"),
				(HttpMethod.Get, JiraStubHost.BASE_ADDRESS + "rest/api/3/issue/HELP-12/comment?orderBy=-created&maxResults=100"),
				(HttpMethod.Post, COMMENTS),
				(HttpMethod.Put, JiraStubHost.BASE_ADDRESS + "rest/api/3/comment/1000/properties/" + _marker),
			],
			host.Sent.Select(static sent => (sent.Method, sent.Address.AbsoluteUri)));
		Assert.Equal($"\"{_marker}\"", host.Sent[3].Body);
	}

	[Fact]
	public async Task ARepeat_ReturnsTheCommentAndAddsNone()
	{
		using JiraStubHost host = new(
			new StubReply(JiraIssueReplies.MYSELF), new StubReply(JiraServiceDeskReplies.COMMENTS), new StubReply(JiraServiceDeskReplies.Listed(_marker)));

		// The comment is internal, which the result says also when this run asks for a public one
		JiraServiceDeskAddCommentResultV1 result = await CommentAsync(host, Comment(KEY) with { Public = true }).ConfigureAwait(true);

		Assert.Equal(("1000", false, true), (result.CommentId, result.Public, result.AlreadyExisted));
		Assert.DoesNotContain(host.Sent, static sent => sent.Address.AbsolutePath.Contains("servicedeskapi", StringComparison.Ordinal));
	}

	// Failing the step would add the comment a second time on a retry.
	[Fact]
	public async Task APropertyThatCannotBeWritten_LeavesTheStepDone()
	{
		using JiraStubHost host = new(
			new StubReply(JiraIssueReplies.MYSELF), new StubReply("""{"comments":[]}"""), Added, new StubReply("{}", HttpStatusCode.Forbidden));

		JiraServiceDeskAddCommentResultV1 result = await CommentAsync(host, Comment(KEY)).ConfigureAwait(true);

		Assert.Equal(("1000", false), (result.CommentId, result.AlreadyExisted));
	}

	[Fact]
	public async Task AnEmptyText_IsRefusedWithoutACall()
	{
		using JiraStubHost host = new(Added);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => CommentAsync(host, Comment() with { Text = " " })).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task ACommentThatFailsAtTheServer_IsNotSentAgain()
	{
		using JiraStepsServer server = new(JiraStepsServer.Reply("500 Internal Server Error", """{"errorMessage":"broken"}"""));
		using JiraConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.ServiceDesk.AddCommentV1Async(
			Comment(), JiraStubHost.Context("JiraServiceDesk/AddComment"), JiraConnectionHost.Cancel)).ConfigureAwait(true);

		Assert.Contains("broken", failure.Message, StringComparison.Ordinal);
		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task ATransition_IsFoundByNameAndTheNewStatusIsRead()
	{
		using JiraStubHost host = new(
			new StubReply(JiraServiceDeskReplies.FIRST_TRANSITIONS), new StubReply(JiraServiceDeskReplies.LAST_TRANSITIONS), Done,
			new StubReply(JiraServiceDeskReplies.REQUEST));

		JiraServiceDeskTransitionResultV1 result = await MoveAsync(host, "reopen").ConfigureAwait(true);

		Assert.Equal(("HELP-12", "Waiting for support"), (result.IssueKey, result.Status));
		Assert.Equal(
			[
				(HttpMethod.Get, TRANSITIONS + "?start=0&limit=100"),
				(HttpMethod.Get, TRANSITIONS + "?start=2&limit=100"),
				(HttpMethod.Post, TRANSITIONS),
				(HttpMethod.Get, JiraStubHost.BASE_ADDRESS + "rest/servicedeskapi/request/HELP-12"),
			],
			host.Sent.Select(static sent => (sent.Method, sent.Address.AbsoluteUri)));
		Assert.Equal("""{"id":"3"}""", host.Sent[2].Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, host.Sent[2].RetryMode);
		Assert.All(host.ClientSteps, static step => Assert.Equal("JiraServiceDesk/Transition", step));
	}

	// The request has moved: a failure would make a retry look for a transition that is no longer there.
	[Fact]
	public async Task AStatusThatCannotBeRead_LeavesTheTransitionDone()
	{
		using JiraStubHost host = new(
			new StubReply(JiraServiceDeskReplies.LAST_TRANSITIONS), Done, new StubReply("{}", HttpStatusCode.Forbidden));

		JiraServiceDeskTransitionResultV1 result = await MoveAsync(host, "3").ConfigureAwait(true);

		Assert.Equal(("HELP-12", null), (result.IssueKey, result.Status));
	}

	[Fact]
	public async Task AnUnknownTransition_ListsThoseThereAreAndMovesNothing()
	{
		using JiraStubHost host = new(new StubReply(JiraServiceDeskReplies.LAST_TRANSITIONS));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => MoveAsync(host, "Resolve")).ConfigureAwait(true);

		Assert.Contains("no transition 'Resolve'", failure.Message, StringComparison.Ordinal);
		Assert.Contains("Reopen (3)", failure.Message, StringComparison.Ordinal);
		Assert.Single(host.Sent);
	}

	// A page that says more follow and holds none would be asked for again and again.
	[Fact]
	public async Task AnEmptyPageOfTransitions_EndsTheList()
	{
		using JiraStubHost host = new(new StubReply("""{"isLastPage":false,"values":[]}"""));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => MoveAsync(host, "Resolve")).ConfigureAwait(true);

		Assert.Contains("It can make: none", failure.Message, StringComparison.Ordinal);
		Assert.Single(host.Sent);
	}

	private static JiraServiceDeskAddCommentRequestV1 Comment(string? key = null)
		=> new(JiraReplies.CONNECTION, "HELP-12", "done", IdempotencyKey: key);

	private static Task<JiraServiceDeskAddCommentResultV1> CommentAsync(JiraStubHost host, JiraServiceDeskAddCommentRequestV1 request)
		=> host.ServiceDesk.AddCommentV1Async(request, JiraStubHost.Context("JiraServiceDesk/AddComment"), JiraStubHost.Cancel);

	private static Task<JiraServiceDeskTransitionResultV1> MoveAsync(JiraStubHost host, string transition)
		=> host.ServiceDesk.TransitionV1Async(
			new JiraServiceDeskTransitionRequestV1(JiraReplies.CONNECTION, "HELP-12", transition),
			JiraStubHost.Context("JiraServiceDesk/Transition"), JiraStubHost.Cancel);
}

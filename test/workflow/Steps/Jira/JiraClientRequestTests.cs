// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Workflow.Steps.Jira.Internal;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>
/// Covers what <c>JiraClient</c> sends and reads. Jira Cloud takes an e-mail address and an API token as <c>Basic</c> at the address of the site,
/// and a token of a service account as <c>Bearer</c> at <c>https://api.atlassian.com/ex/jira/{cloudId}/</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JiraClientRequestTests
{
	[Fact]
	public async Task ARead_SendsTheHeadersAndReadsTheBody()
	{
		using JiraStubHost host = new();

		JiraReply<IssueReply> reply = await ReadAsync(host).ConfigureAwait(true);

		Assert.Equal(new IssueReply("OPS-12", new IssueFields("Found a bug")), reply.Body);
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Get, sent.Method);
		Assert.Equal(JiraStubHost.BASE_ADDRESS + JiraReplies.ISSUE_PATH, sent.Address.AbsoluteUri);
		Assert.Contains("Accept: application/json", sent.Headers, StringComparison.Ordinal);
		Assert.Contains("User-Agent: GoldBull.Workflow.Steps.Jira", sent.Headers, StringComparison.Ordinal);
		Assert.Equal(ConnectionRetryMode.Default, sent.RetryMode);
		Assert.Equal("Jira/GetIssue", Assert.Single(host.ClientSteps));
	}

	// A write is repeated by the connection only when Jira refuses it for its rate, and has no idempotency key that would allow more.
	[Fact]
	public async Task AWrite_SendsJsonAndAllowsARepeatForTheRateOnly()
	{
		using JiraStubHost host = new(new StubReply(JiraReplies.ISSUE, HttpStatusCode.Created));

		JiraReply<IssueReply?> reply = await CreateAsync(host).ConfigureAwait(true);

		Assert.Equal("OPS-12", reply.Body?.Key);
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal("""{"summary":"Found a bug"}""", sent.Body);
		Assert.Equal("application/json", sent.ContentType);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.Null(sent.IdempotencyKey);
	}

	// Jira answers a change and a transition with status 204 and no body.
	[Fact]
	public async Task AWriteWithoutABodyInTheAnswer_GivesNoBody()
	{
		using JiraStubHost host = new(new StubReply(string.Empty, HttpStatusCode.NoContent));

		JiraReply<IssueReply?> reply = await CreateAsync(host).ConfigureAwait(true);

		Assert.Null(reply.Body);
	}

	[Theory]
	[InlineData("")]
	[InlineData("null")]
	[InlineData("<html>Bad gateway</html>")]
	public async Task AReadWithoutItsResult_Fails(string body)
	{
		using JiraStubHost host = new(new StubReply(body));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host)).ConfigureAwait(true);

		Assert.Equal("Jira/GetIssue through the connection 'jira' got an answer without its result.", failure.Message);
	}

	[Fact]
	public async Task AStepThatTheConnectionDoesNotAdmit_IsNotSent()
	{
		using JiraStubHost host = new() { AllowedSteps = ["Jira/CreateIssue"] };

		await Assert.ThrowsAsync<StepFailureException>(() => ReadAsync(host)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Theory]
	[InlineData("OPS-12", "OPS-12")]
	[InlineData("10012", "10012")]
	[InlineData("OPS-12?expand=names#x", "OPS-12%3Fexpand%3Dnames%23x")]
	public void AValue_IsOneSegmentOfThePath(string value, string segment)
		=> Assert.Equal(segment, JiraPaths.Segment(value));

	// A key of Jira holds no slash, so a value with one can only be meant to reach another resource.
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData(".")]
	[InlineData("..")]
	[InlineData("OPS-12/comment")]
	[InlineData("OPS-12\\comment")]
	public void AValueThatIsNotOneSegment_IsRefused(string value)
		=> Assert.ThrowsAny<ArgumentException>(() => JiraPaths.Segment(value));

	[Theory]
	[InlineData("rest/api/3/issue/../myself")]
	[InlineData("https://example.com/rest/api/3/myself")]
	public async Task APathThatLeavesTheBaseAddress_IsNotSent(string path)
	{
		using JiraStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.Client.GetAsync(
			JiraReplies.Call(), path, JiraReplies.Issue, JiraStubHost.Cancel)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task AnEmailAndAnApiToken_AreSentAsBasic()
	{
		using JiraStepsServer server = new(JiraStepsServer.Reply("200 OK", JiraReplies.ISSUE));
		using JiraConnectionHost host = new(server.Address);

		await host.ReadAsync().ConfigureAwait(true);

		string sent = Assert.Single(server.Messages);
		Assert.StartsWith("GET /rest/api/3/issue/OPS-12 HTTP/1.1", sent, StringComparison.Ordinal);
		Assert.Contains("Authorization: Basic " + JiraConnectionHost.BASIC, sent, StringComparison.Ordinal);
	}

	// The gateway has the id of the site in the path of the base address, which every request keeps.
	[Fact]
	public async Task ATokenAtTheGateway_IsSentAsBearerBelowTheBaseAddress()
	{
		using JiraStepsServer server = new(JiraStepsServer.Reply("200 OK", JiraReplies.ISSUE));
		using JiraConnectionHost host = new(
			server.Address + "ex/jira/11111111-2222-3333-4444-555555555555/",
			("Auth:Kind", "Bearer"),
			("Auth:Token", "secret:config:Keys:token"));

		await host.ReadAsync().ConfigureAwait(true);

		string sent = Assert.Single(server.Messages);
		Assert.StartsWith(
			"GET /ex/jira/11111111-2222-3333-4444-555555555555/rest/api/3/issue/OPS-12 HTTP/1.1", sent, StringComparison.Ordinal);
		Assert.Contains("Authorization: Bearer " + JiraConnectionHost.TOKEN, sent, StringComparison.Ordinal);
	}

	private static Task<JiraReply<IssueReply>> ReadAsync(JiraStubHost host)
		=> host.Client.GetAsync(JiraReplies.Call(), JiraReplies.ISSUE_PATH, JiraReplies.Issue, JiraStubHost.Cancel);

	private static Task<JiraReply<IssueReply?>> CreateAsync(JiraStubHost host)
		=> host.Client.SendAsync(
			JiraReplies.Call(), HttpMethod.Post, "rest/api/3/issue", new IssueBody("Found a bug"),
			JiraReplies.NewIssue, JiraReplies.Issue, JiraStubHost.Cancel);
}

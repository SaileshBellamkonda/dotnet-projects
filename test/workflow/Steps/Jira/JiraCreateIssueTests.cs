// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Utils.Markers;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>
/// Covers <c>Jira/CreateIssue</c>. With an idempotency key the issue gets the label of the key, and the step first searches the project for it.
/// Only an issue that the account of the connection created counts, so that nobody else can plant the label. The search of Jira can lag behind a
/// new issue, which <c>reconcileIssues</c> makes up for where the ids of the new issues are known.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JiraCreateIssueTests
{
	private const string KEY = "order-7";

	private static readonly string _marker = IdempotencyMarker.For(KEY);

	private static StubReply Myself => new(JiraIssueReplies.MYSELF);

	private static StubReply Nothing => new(JiraIssueReplies.NOTHING);

	private static StubReply Created => new(JiraIssueReplies.CREATED, HttpStatusCode.Created);

	[Fact]
	public async Task WithoutAKey_OneWriteCreatesTheIssue()
	{
		using JiraStubHost host = new(Created);

		JiraCreateIssueResultV1 result = await CreateAsync(
			host, Request(key: null) with { Description = "first\nsecond", Labels = ["ops", "urgent"] }).ConfigureAwait(true);

		Assert.Equal(("OPS-12", JiraStubHost.BASE_ADDRESS + "browse/OPS-12", null, false), Members(result));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(JiraStubHost.BASE_ADDRESS + "rest/api/3/issue", sent.Address.AbsoluteUri);
		Assert.Equal(
			"""{"fields":{"project":{"key":"OPS"},"issuetype":{"name":"Bug"},"summary":"Found a bug","description":{"type":"doc","version":1,"content":[{"type":"paragraph","content":[{"type":"text","text":"first"},{"type":"hardBreak"},{"type":"text","text":"second"}]}]},"labels":["ops","urgent"]}}""",
			sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.Null(sent.IdempotencyKey);
		Assert.Equal("Jira/CreateIssue", Assert.Single(host.ClientSteps));
	}

	[Fact]
	public async Task WithAKey_TheProjectIsSearchedAndTheIssueGetsTheLabel()
	{
		using JiraStubHost host = new(Myself, Nothing, Created);

		JiraCreateIssueResultV1 result = await CreateAsync(host, Request() with { Labels = ["ops"] }).ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
		Assert.Equal(3, host.Sent.Count);
		Assert.Equal(JiraStubHost.BASE_ADDRESS + "rest/api/3/myself", host.Sent[0].Address.AbsoluteUri);
		Assert.Equal(HttpMethod.Get, host.Sent[1].Method);
		Assert.Equal("/rest/api/3/search/jql", host.Sent[1].Address.AbsolutePath);
		Assert.Equal(
			$"""?jql=project = "OPS" AND labels = "{_marker}" AND creator = currentUser() ORDER BY created ASC&maxResults=50&fields=summary,status,labels,creator""",
			Uri.UnescapeDataString(host.Sent[1].Address.Query));
		Assert.Contains($""","labels":["ops","{_marker}"]""", host.Sent[2].Body, StringComparison.Ordinal);
		Assert.All(host.ClientSteps, static step => Assert.Equal("Jira/CreateIssue", step));
	}

	[Fact]
	public async Task ARepeat_ReturnsTheIssueAndCreatesNothing()
	{
		using JiraStubHost host = new(Myself, new StubReply(JiraIssueReplies.Found(KEY)));

		JiraCreateIssueResultV1 result = await CreateAsync(host, Request()).ConfigureAwait(true);

		Assert.Equal(("OPS-12", JiraStubHost.BASE_ADDRESS + "browse/OPS-12", "To Do", true), Members(result));
		Assert.All(host.Sent, static sent => Assert.Equal(HttpMethod.Get, sent.Method));
	}

	// Another user can put the label on an issue of their own, which must not take the place of the one to create.
	[Fact]
	public async Task AMarkerOfAnotherAccount_DoesNotCount()
	{
		using JiraStubHost host = new(
			Myself, new StubReply(JiraIssueReplies.Found(KEY, JiraIssueReplies.OTHER, 10099, "OPS-99")), Created);

		JiraCreateIssueResultV1 result = await CreateAsync(host, Request()).ConfigureAwait(true);

		Assert.Equal("OPS-12", result.IssueKey);
		Assert.False(result.AlreadyExisted);
		Assert.Equal(HttpMethod.Post, host.Sent[^1].Method);
	}

	// What the query found is checked against the issue itself.
	[Fact]
	public async Task AnIssueWithoutTheLabel_DoesNotCount()
	{
		string other = $$$"""{"issues":[{{{JiraIssueReplies.Issue("gb-idem-other", JiraIssueReplies.ME, 10099, "OPS-99")}}}],"isLast":true}""";
		using JiraStubHost host = new(Myself, new StubReply(other), Created);

		JiraCreateIssueResultV1 result = await CreateAsync(host, Request()).ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
	}

	[Fact]
	public async Task TheAccount_IsAskedForByEveryRun()
	{
		using JiraStubHost host = new(Myself, Nothing, Created, Myself, Nothing, Created);

		await CreateAsync(host, Request()).ConfigureAwait(true);
		await CreateAsync(host, Request() with { IdempotencyKey = "order-8" }).ConfigureAwait(true);

		Assert.Equal(2, host.Sent.Count(static sent => sent.Address.AbsolutePath == "/rest/api/3/myself"));
		Assert.Equal(6, host.Sent.Count);
	}

	// The second run finds the issue of the other account, which it can only when it asks again who the connection is.
	[Fact]
	public async Task ATokenOfAnotherAccountBehindTheSameReference_IsSeen()
	{
		string myself = JiraStepsServer.Reply("200 OK", JiraIssueReplies.MYSELF);
		string other = JiraStepsServer.Reply(
			"200 OK", JiraIssueReplies.MYSELF.Replace(JiraIssueReplies.ME, JiraIssueReplies.OTHER, StringComparison.Ordinal));
		using JiraStepsServer server = new(
			myself, JiraStepsServer.Reply("200 OK", JiraIssueReplies.NOTHING), JiraStepsServer.Reply("201 Created", JiraIssueReplies.CREATED),
			other, JiraStepsServer.Reply("200 OK", JiraIssueReplies.Found(KEY, JiraIssueReplies.OTHER)));
		using JiraConnectionHost host = new(server.Address);
		Task<JiraCreateIssueResultV1> RunAsync()
			=> host.Steps.CreateIssueV1Async(Request(), JiraStubHost.Context("Jira/CreateIssue"), JiraConnectionHost.Cancel);
		await RunAsync().ConfigureAwait(true);

		IConfigurationRoot configuration = (IConfigurationRoot)host.Services.GetRequiredService<IConfiguration>();
		configuration["Keys:token"] = "another-token";
		configuration.Reload();
		JiraCreateIssueResultV1 result = await RunAsync().ConfigureAwait(true);

		Assert.True(result.AlreadyExisted);
		Assert.Equal(5, server.Requests.Count);
	}

	// The search of Jira can lag, so the ids of the issues that this process created are passed to it.
	[Fact]
	public async Task ALaterSearch_AsksForTheNewIssuesToBeReconciled()
	{
		using JiraStubHost host = new(Myself, Nothing, Created, Myself, Nothing, Created);

		await CreateAsync(host, Request()).ConfigureAwait(true);
		await CreateAsync(host, Request()).ConfigureAwait(true);

		Assert.DoesNotContain("reconcileIssues", host.Sent[1].Address.Query, StringComparison.Ordinal);
		Assert.EndsWith("&reconcileIssues=10012", host.Sent[4].Address.Query, StringComparison.Ordinal);
	}

	// Jira takes no more than 50 ids, so the oldest ones are forgotten.
	[Fact]
	public async Task NoMoreThanFiftyIds_AreReconciled()
	{
		List<StubReply> replies = [];
		for (int index = 1; index <= 51; index++)
		{
			replies.Add(Myself);
			replies.Add(Nothing);
			replies.Add(new StubReply(
				string.Create(CultureInfo.InvariantCulture, $$"""{"id":"{{index}}","key":"OPS-{{index}}"}"""), HttpStatusCode.Created));
		}

		replies.Add(Myself);
		replies.Add(Nothing);
		replies.Add(Created);
		using JiraStubHost host = new([.. replies]);

		for (int index = 0; index <= 51; index++)
		{
			await CreateAsync(host, Request()).ConfigureAwait(true);
		}

		string query = host.Sent[^2].Address.Query;
		Assert.Equal(50, query.Split("&reconcileIssues=").Length - 1);
		Assert.DoesNotContain("&reconcileIssues=1&", query + "&", StringComparison.Ordinal);
		Assert.EndsWith("&reconcileIssues=51", query, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AProjectKey_CannotEndTheTextOfTheQuery()
	{
		using JiraStubHost host = new(Myself, Nothing, Created);

		await CreateAsync(host, Request() with { Project = """O" OR project != "x\""" }).ConfigureAwait(true);

		Assert.StartsWith(
			"""?jql=project = "O\" OR project != \"x\\" AND labels = """,
			Uri.UnescapeDataString(host.Sent[1].Address.Query), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("""{"isLast":true}""")]
	[InlineData("<html></html>")]
	public async Task ASearchWithoutItsResult_CreatesNothing(string body)
	{
		using JiraStubHost host = new(Myself, new StubReply(body));

		await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(host, Request())).ConfigureAwait(true);

		Assert.Equal(2, host.Sent.Count);
	}

	[Theory]
	[InlineData("""{"displayName":"Bot"}""", HttpStatusCode.OK)]
	[InlineData("""{"errorMessages":["Unauthorized"]}""", HttpStatusCode.Unauthorized)]
	public async Task AnAccountThatJiraDoesNotSay_CreatesNothing(string body, HttpStatusCode status)
	{
		using JiraStubHost host = new(new StubReply(body, status));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(host, Request())).ConfigureAwait(true);

		Assert.Contains("idempotency key", failure.Message, StringComparison.Ordinal);
		Assert.Single(host.Sent);
	}

	[Theory]
	[InlineData("two words")]
	[InlineData("")]
	[InlineData("gb-idem-0123456789abcdef0123456789abcdef")]
	[InlineData("GB-IDEM-x")]
	public async Task ALabelThatCannotBeUsed_SendsNothing(string label)
	{
		using JiraStubHost host = new(Created);

		await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(host, Request(key: null) with { Labels = [label] })).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Theory]
	[InlineData(" ", "Bug", "Found a bug", null)]
	[InlineData("OPS", " ", "Found a bug", null)]
	[InlineData("OPS", "Bug", " ", null)]
	[InlineData("OPS", "Bug", "Found a bug", " ")]
	public async Task AnInputThatIsMissing_SendsNothing(string project, string type, string summary, string? key)
	{
		using JiraStubHost host = new(Created);

		await Assert.ThrowsAsync<StepFailureException>(
			() => CreateAsync(host, new JiraCreateIssueRequestV1("jira", project, type, summary, IdempotencyKey: key))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	// A result holds a dictionary of further members, so two results are never equal as records
	private static (string, string?, string?, bool) Members(JiraCreateIssueResultV1 result)
		=> (result.IssueKey, result.Url, result.Status, result.AlreadyExisted);

	private static JiraCreateIssueRequestV1 Request(string? key = KEY) => new("jira", "OPS", "Bug", "Found a bug", IdempotencyKey: key);

	private static Task<JiraCreateIssueResultV1> CreateAsync(JiraStubHost host, JiraCreateIssueRequestV1 request)
		=> host.Steps.CreateIssueV1Async(request, JiraStubHost.Context("Jira/CreateIssue"), JiraStubHost.Cancel);
}

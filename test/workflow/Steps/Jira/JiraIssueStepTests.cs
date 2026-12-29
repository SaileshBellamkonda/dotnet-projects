// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>
/// Covers <c>Jira/GetIssue</c>, <c>Jira/UpdateIssue</c> and <c>Jira/SearchIssues</c>. The description of an issue is a document of the Atlassian
/// Document Format, a change with <c>returnIssue</c> answers with the issue, and <c>search/jql</c> pages with <c>nextPageToken</c>, which the last
/// page leaves out.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JiraIssueStepTests
{
	private const string BROWSE = JiraStubHost.BASE_ADDRESS + "browse/OPS-12";

	[Fact]
	public async Task AnIssue_IsReadWithoutTheLabelOfAKey()
	{
		using JiraStubHost host = new(new StubReply(JiraIssueReplies.ISSUE));

		JiraGetIssueResultV1 result = await GetAsync(host).ConfigureAwait(true);

		Assert.Equal("OPS-12", result.IssueKey);
		Assert.Equal(BROWSE, result.Url);
		Assert.Equal("Found a bug", result.Summary);
		Assert.Equal("first\nsecond", result.Description);
		Assert.Equal("Bug", result.IssueType);
		Assert.Equal("To Do", result.Status);
		Assert.Equal(["ops", "urgent"], result.Labels);
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(
			JiraStubHost.BASE_ADDRESS + "rest/api/3/issue/OPS-12?fields=summary,description,issuetype,status,labels", sent.Address.AbsoluteUri);
		Assert.Equal(ConnectionRetryMode.Default, sent.RetryMode);
		Assert.Equal("Jira/GetIssue", Assert.Single(host.ClientSteps));
	}

	// The gateway gives no address of the site, so no address of the issue can be written.
	[Fact]
	public async Task AnIssueThroughTheGateway_HasNoAddress()
	{
		using JiraStubHost host = new(new StubReply(JiraIssueReplies.ISSUE))
		{
			Address = "https://api.atlassian.com/ex/jira/11111111-2222-3333-4444-555555555555/",
		};

		JiraGetIssueResultV1 result = await GetAsync(host).ConfigureAwait(true);

		Assert.Null(result.Url);
	}

	[Fact]
	public async Task ALongIssue_IsCut()
	{
		string labels = string.Join(',', Enumerable.Range(0, 150).Select(static index => string.Create(CultureInfo.InvariantCulture, $"\"l{index}\"")));
		string text = new('x', 40_000);
		string issue = $$$"""
			{"key":"OPS-12","fields":{"summary":"{{{text}}}","labels":[{{{labels}}}],
			"description":{"type":"doc","version":1,"content":[{"type":"paragraph","content":[{"type":"text","text":"{{{text}}}"} ]} ]} } }
			""";
		using JiraStubHost host = new(new StubReply(issue));

		JiraGetIssueResultV1 result = await GetAsync(host).ConfigureAwait(true);

		Assert.Equal(256, result.Summary.Length);
		Assert.Equal(32_767, result.Description?.Length);
		Assert.Equal(100, result.Labels.Count);
		Assert.Null(result.IssueType);
		Assert.Null(result.Status);
	}

	[Theory]
	[InlineData("""{"fields":{"summary":"no key"}}""")]
	[InlineData("""{"key":"OPS-12"}""")]
	public async Task AnIssueWithoutItsKeyOrFields_Fails(string body)
	{
		using JiraStubHost host = new(new StubReply(body));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => GetAsync(host)).ConfigureAwait(true);

		Assert.Contains("without its result", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("OPS-12/comment")]
	[InlineData("..")]
	[InlineData(" ")]
	public async Task AKeyThatIsNotOneSegment_SendsNothing(string key)
	{
		using JiraStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.GetIssueV1Async(
			new JiraGetIssueRequestV1("jira", key), cancellationToken: JiraStubHost.Cancel)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task AChange_SendsOnlyWhatItNames()
	{
		using JiraStubHost host = new(new StubReply(JiraIssueReplies.ISSUE));

		JiraUpdateIssueResultV1 result = await UpdateAsync(host, new JiraUpdateIssueRequestV1("jira", "10012", Summary: "New title"))
			.ConfigureAwait(true);

		Assert.Equal(("OPS-12", BROWSE), (result.IssueKey, result.Url));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Put, sent.Method);
		Assert.Equal(JiraStubHost.BASE_ADDRESS + "rest/api/3/issue/10012?returnIssue=true", sent.Address.AbsoluteUri);
		Assert.Equal("""{"fields":{"summary":"New title"}}""", sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
	}

	// New labels replace the old ones, and the label of an idempotency key stays, so that a later create still finds the issue.
	[Fact]
	public async Task NewLabels_KeepTheLabelOfAKey()
	{
		using JiraStubHost host = new(new StubReply(JiraIssueReplies.ISSUE), new StubReply(string.Empty, HttpStatusCode.NoContent));

		JiraUpdateIssueResultV1 result = await UpdateAsync(
			host, new JiraUpdateIssueRequestV1("jira", "OPS-12", Description: "changed", Labels: ["new"])).ConfigureAwait(true);

		Assert.Equal(("OPS-12", BROWSE), (result.IssueKey, result.Url));
		Assert.Equal(JiraStubHost.BASE_ADDRESS + "rest/api/3/issue/OPS-12?fields=labels", host.Sent[0].Address.AbsoluteUri);
		Assert.Equal(
			"""{"fields":{"description":{"type":"doc","version":1,"content":[{"type":"paragraph","content":[{"type":"text","text":"changed"}]}]},"labels":["new","gb-idem-0123456789abcdef0123456789abcdef"]}}""",
			host.Sent[1].Body);
	}

	// Without the labels there are, a change could take the label of a key away.
	[Fact]
	public async Task LabelsThatCannotBeRead_ChangeNothing()
	{
		using JiraStubHost host = new(new StubReply("""{"key":"OPS-12"}"""));

		await Assert.ThrowsAsync<StepFailureException>(
			() => UpdateAsync(host, new JiraUpdateIssueRequestV1("jira", "OPS-12", Labels: []))).ConfigureAwait(true);

		Assert.Single(host.Sent);
	}

	[Theory]
	[InlineData(" ", null)]
	[InlineData(null, "gb-idem-x")]
	public async Task AChangeThatCannotBeUsed_SendsNothing(string? summary, string? label)
	{
		using JiraStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => UpdateAsync(
			host, new JiraUpdateIssueRequestV1("jira", "OPS-12", summary, Labels: label is null ? null : [label]))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task ASearch_IsReadOnePageAtATime()
	{
		string first = """{"issues":[{"id":"1","key":"OPS-1","fields":{"summary":"one","status":{"name":"Done"}}},{"id":"2","key":"OPS-2","fields":{}}],"nextPageToken":"CAEaAggD+/=","isLast":false}""";
		string last = """{"issues":[{"id":"3","key":"OPS-3","fields":{"summary":"three"}}],"isLast":true}""";
		using JiraStubHost host = new(new StubReply(first), new StubReply(last));

		JiraSearchIssuesResultV1 page = await SearchAsync(host, new JiraSearchIssuesRequestV1("jira", "project = OPS", 2)).ConfigureAwait(true);
		JiraSearchIssuesResultV1 next = await SearchAsync(
			host, new JiraSearchIssuesRequestV1("jira", "project = OPS", 2, page.NextPageToken)).ConfigureAwait(true);

		Assert.Equal(
			[
				new JiraIssueSummaryV1("OPS-1", JiraStubHost.BASE_ADDRESS + "browse/OPS-1", "one", "Done"),
				new JiraIssueSummaryV1("OPS-2", JiraStubHost.BASE_ADDRESS + "browse/OPS-2", string.Empty, Status: null),
			],
			page.Issues);
		Assert.Equal("CAEaAggD+/=", page.NextPageToken);
		Assert.Equal("OPS-3", Assert.Single(next.Issues).IssueKey);
		Assert.Null(next.NextPageToken);
		Assert.Equal(HttpMethod.Get, host.Sent[0].Method);
		Assert.Equal(
			JiraStubHost.BASE_ADDRESS + "rest/api/3/search/jql?jql=project%20%3D%20OPS&maxResults=2&fields=summary,status",
			host.Sent[0].Address.AbsoluteUri);
		Assert.EndsWith("&nextPageToken=CAEaAggD%2B%2F%3D", host.Sent[1].Address.AbsoluteUri, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(50, 50)]
	[InlineData(5000, 100)]
	public async Task APage_HoldsAtMostAHundredIssues(int asked, int sent)
	{
		string issues = string.Join(',', Enumerable.Range(1, 120).Select(
			static index => string.Create(CultureInfo.InvariantCulture, $$"""{"key":"OPS-{{index}}"}""")));
		using JiraStubHost host = new(new StubReply($$$"""{"issues":[{{{issues}}}],"isLast":true}"""));

		JiraSearchIssuesResultV1 page = await SearchAsync(host, new JiraSearchIssuesRequestV1("jira", "project = OPS", asked))
			.ConfigureAwait(true);

		Assert.Equal(sent, page.Issues.Count);
		Assert.Contains(
			string.Create(CultureInfo.InvariantCulture, $"&maxResults={sent}&"), Assert.Single(host.Sent).Address.Query, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(" ", 10)]
	[InlineData("project = OPS", 0)]
	[InlineData("project = OPS", -1)]
	public async Task ASearchThatCannotBeUsed_SendsNothing(string jql, int most)
	{
		using JiraStubHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(
			() => SearchAsync(host, new JiraSearchIssuesRequestV1("jira", jql, most))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	// A token that is cut would ask for another page than the next one, so a too long one fails the step.
	[Theory]
	[InlineData("""{"isLast":true}""")]
	[InlineData("""{"issues":[{"fields":{}}],"isLast":true}""")]
	[InlineData(null)]
	public async Task ASearchWithoutItsResult_Fails(string? body)
	{
		using JiraStubHost host = new(new StubReply(body ?? $$"""{"issues":[],"nextPageToken":"{{new string('t', 5000)}}"}"""));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => SearchAsync(host, new JiraSearchIssuesRequestV1("jira", "project = OPS"))).ConfigureAwait(true);

		Assert.Contains("without its result", failure.Message, StringComparison.Ordinal);
	}

	private static Task<JiraGetIssueResultV1> GetAsync(JiraStubHost host)
		=> host.Steps.GetIssueV1Async(new JiraGetIssueRequestV1("jira", "OPS-12"), JiraStubHost.Context("Jira/GetIssue"), JiraStubHost.Cancel);

	private static Task<JiraUpdateIssueResultV1> UpdateAsync(JiraStubHost host, JiraUpdateIssueRequestV1 request)
		=> host.Steps.UpdateIssueV1Async(request, JiraStubHost.Context("Jira/UpdateIssue"), JiraStubHost.Cancel);

	private static Task<JiraSearchIssuesResultV1> SearchAsync(JiraStubHost host, JiraSearchIssuesRequestV1 request)
		=> host.Steps.SearchIssuesV1Async(request, JiraStubHost.Context("Jira/SearchIssues"), JiraStubHost.Cancel);
}

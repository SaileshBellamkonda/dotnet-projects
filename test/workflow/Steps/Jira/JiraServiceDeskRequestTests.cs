// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Utils.Markers;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>
/// Covers <c>JiraServiceDesk/CreateRequest</c> and <c>JiraServiceDesk/GetRequest</c>. The description goes as a document, which Jira does not read
/// as markup. With an idempotency key the request gets the label of the service desk and the key in the call that creates it, so the request type
/// has to take labels; only a request that the account of the connection created counts.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JiraServiceDeskRequestTests
{
	private const string KEY = "order-7";

	// A key names a request of one service desk
	private static readonly string _marker = IdempotencyMarker.For("1/" + KEY);

	private static StubReply Myself => new(JiraIssueReplies.MYSELF);

	private static StubReply Nothing => new(JiraIssueReplies.NOTHING);

	private static StubReply Fields => new(JiraServiceDeskReplies.FIELDS);

	private static StubReply Created => new(JiraServiceDeskReplies.REQUEST, HttpStatusCode.Created);

	[Fact]
	public async Task WithoutAKey_OneWriteCreatesTheRequest()
	{
		using JiraStubHost host = new(Created);

		JiraServiceDeskCreateRequestResultV1 result = await CreateAsync(
			host, Request(key: null) with { Description = "[~accountid:42] *now*" }).ConfigureAwait(true);

		Assert.Equal(("HELP-12", JiraServiceDeskReplies.AGENT_URL, "Waiting for support", false), Members(result));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(JiraStubHost.BASE_ADDRESS + "rest/servicedeskapi/request", sent.Address.AbsoluteUri);
		Assert.Equal(
			"""{"serviceDeskId":"1","requestTypeId":"25","requestFieldValues":{"summary":"New mouse","description":{"type":"doc","version":1,"content":[{"type":"paragraph","content":[{"type":"text","text":"[~accountid:42] *now*"}]}]}},"isAdfRequest":true}""",
			sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
		Assert.DoesNotContain("X-ExperimentalApi", sent.Headers, StringComparison.OrdinalIgnoreCase);
		Assert.Equal("JiraServiceDesk/CreateRequest", Assert.Single(host.ClientSteps));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public async Task WithoutADescription_NoDocumentIsSent(string? description)
	{
		using JiraStubHost host = new(Created);

		_ = await CreateAsync(host, Request(key: null) with { Description = description }).ConfigureAwait(true);

		Assert.Equal(
			"""{"serviceDeskId":"1","requestTypeId":"25","requestFieldValues":{"summary":"New mouse"}}""", Assert.Single(host.Sent).Body);
	}

	[Fact]
	public async Task WithAKey_TheRequestsAreSearchedAndTheNewOneGetsTheLabel()
	{
		using JiraStubHost host = new(Myself, Nothing, Fields, Created);

		JiraServiceDeskCreateRequestResultV1 result = await CreateAsync(host, Request()).ConfigureAwait(true);

		Assert.False(result.AlreadyExisted);
		Assert.Equal(
			[
				JiraStubHost.BASE_ADDRESS + "rest/api/3/myself",
				"/rest/api/3/search/jql",
				JiraStubHost.BASE_ADDRESS + "rest/servicedeskapi/servicedesk/1/requesttype/25/field",
				JiraStubHost.BASE_ADDRESS + "rest/servicedeskapi/request",
			],
			host.Sent.Select((sent, index) => index == 1 ? sent.Address.AbsolutePath : sent.Address.AbsoluteUri));
		Assert.Equal(
			$"""?jql=labels = "{_marker}" AND creator = currentUser() ORDER BY created ASC&maxResults=50&fields=labels,creator""",
			Uri.UnescapeDataString(host.Sent[1].Address.Query));
		Assert.Contains($""","labels":["{_marker}"]""", host.Sent[3].Body, StringComparison.Ordinal);
		Assert.All(host.ClientSteps, static step => Assert.Equal("JiraServiceDesk/CreateRequest", step));
	}

	// Without the field, Jira cannot put the label on the request, and a repeat would create a second one.
	[Fact]
	public async Task WithAKey_ARequestTypeWithoutLabelsIsRefusedBeforeTheWrite()
	{
		using JiraStubHost host = new(Myself, Nothing, new StubReply(JiraServiceDeskReplies.FIELDS_WITHOUT_LABELS), Created);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => CreateAsync(host, Request())).ConfigureAwait(true);

		Assert.Contains("Labels", failure.Message, StringComparison.Ordinal);
		Assert.Contains("request type '25'", failure.Message, StringComparison.Ordinal);
		Assert.All(host.Sent, static sent => Assert.Equal(HttpMethod.Get, sent.Method));
	}

	[Fact]
	public async Task ARepeat_ReturnsTheRequestAndCreatesNothing()
	{
		using JiraStubHost host = new(
			Myself, new StubReply(JiraIssueReplies.Found("1/" + KEY, issueKey: "HELP-12")), new StubReply(JiraServiceDeskReplies.REQUEST));

		JiraServiceDeskCreateRequestResultV1 result = await CreateAsync(host, Request()).ConfigureAwait(true);

		Assert.Equal(("HELP-12", JiraServiceDeskReplies.AGENT_URL, "Waiting for support", true), Members(result));
		Assert.Equal(JiraStubHost.BASE_ADDRESS + "rest/servicedeskapi/request/HELP-12", host.Sent[2].Address.AbsoluteUri);
		Assert.All(host.Sent, static sent => Assert.Equal(HttpMethod.Get, sent.Method));
	}

	// Another user can put the label on a request of their own, which must not take the place of the one to create.
	[Fact]
	public async Task AMarkerOfAnotherAccount_DoesNotCount()
	{
		using JiraStubHost host = new(
			Myself, new StubReply(JiraIssueReplies.Found("1/" + KEY, JiraIssueReplies.OTHER, 10099, "HELP-99")), Fields, Created);

		JiraServiceDeskCreateRequestResultV1 result = await CreateAsync(host, Request()).ConfigureAwait(true);

		Assert.Equal(("HELP-12", false), (result.IssueKey, result.AlreadyExisted));
	}

	[Theory]
	[InlineData("", "25", "New mouse")]
	[InlineData("1", " ", "New mouse")]
	[InlineData("1", "25", "")]
	public async Task AMissingInput_IsRefusedWithoutACall(string serviceDesk, string requestType, string summary)
	{
		using JiraStubHost host = new(Created);
		JiraServiceDeskCreateRequestRequestV1 request = new(JiraReplies.CONNECTION, serviceDesk, requestType, summary);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(host, request)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	// With the service desk in front of it, a blank key would still make a label, the same for every run.
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	public async Task ABlankKey_IsRefusedWithoutACall(string key)
	{
		using JiraStubHost host = new(Created);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => CreateAsync(host, Request(key))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task AnAnswerWithoutAKey_IsNoResult()
	{
		using JiraStubHost host = new(new StubReply("""{"issueId":"10012"}""", HttpStatusCode.Created));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => CreateAsync(host, Request(key: null))).ConfigureAwait(true);

		Assert.Contains("without its result", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task GetRequest_ReadsTheRequest()
	{
		using JiraStubHost host = new(new StubReply(JiraServiceDeskReplies.REQUEST));

		JiraServiceDeskGetRequestResultV1 result = await GetAsync(host).ConfigureAwait(true);

		Assert.Equal(
			("HELP-12", JiraServiceDeskReplies.AGENT_URL, "New mouse", "first\nsecond", "Waiting for support", "25"),
			(result.IssueKey, result.Url, result.Summary, result.Description, result.Status, result.RequestTypeId));
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Get, sent.Method);
		Assert.Equal(JiraStubHost.BASE_ADDRESS + "rest/servicedeskapi/request/HELP-12", sent.Address.AbsoluteUri);
		Assert.Equal("JiraServiceDesk/GetRequest", Assert.Single(host.ClientSteps));
	}

	[Fact]
	public async Task GetRequest_ReadsADescriptionThatIsADocument()
	{
		using JiraStubHost host = new(new StubReply("""
			{"issueKey":"HELP-12","requestFieldValues":[
				{"fieldId":"summary","value":"From the fields"},
				{"fieldId":"description","value":{"type":"doc","version":1,"content":[{"type":"paragraph","content":[{"type":"text","text":"a document"}]}]}}]}
			"""));

		JiraServiceDeskGetRequestResultV1 result = await GetAsync(host).ConfigureAwait(true);

		// Without the links of the answer, the address is made from that of the connection
		Assert.Equal(
			(JiraStubHost.BASE_ADDRESS + "browse/HELP-12", "From the fields", "a document", null, null),
			(result.Url, result.Summary, result.Description, result.Status, result.RequestTypeId));
	}

	[Fact]
	public async Task GetRequest_AKeyThatIsAPathIsRefused()
	{
		using JiraStubHost host = new(new StubReply(JiraServiceDeskReplies.REQUEST));

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.ServiceDesk.GetRequestV1Async(
			new JiraServiceDeskGetRequestRequestV1(JiraReplies.CONNECTION, "../10012"),
			JiraStubHost.Context("JiraServiceDesk/GetRequest"), JiraStubHost.Cancel)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task GetRequest_TheSecretOfTheConnectionIsTakenOutOfTheResult()
	{
		using JiraStepsServer server = new(JiraStepsServer.Reply("200 OK", $$$"""
			{"issueKey":"HELP-12","summary":"{{{JiraConnectionHost.TOKEN}}}","currentStatus":{"status":"{{{JiraConnectionHost.BASIC}}}"},
				"requestFieldValues":[{"fieldId":"description","value":"{{{JiraConnectionHost.TOKEN}}}"}],
				"_links":{"agent":"https://a.example/{{{JiraConnectionHost.TOKEN}}}"}}
			"""));
		using JiraConnectionHost host = new(server.Address);

		JiraServiceDeskGetRequestResultV1 result = await host.ServiceDesk.GetRequestV1Async(
			new JiraServiceDeskGetRequestRequestV1(JiraReplies.CONNECTION, "HELP-12"),
			JiraStubHost.Context("JiraServiceDesk/GetRequest"), JiraConnectionHost.Cancel).ConfigureAwait(true);

		Assert.Equal(
			("[redacted]", "[redacted]", "[redacted]", "https://a.example/[redacted]"),
			(result.Summary, result.Description, result.Status, result.Url));
	}

	private static JiraServiceDeskCreateRequestRequestV1 Request(string? key = KEY)
		=> new(JiraReplies.CONNECTION, "1", "25", "New mouse", IdempotencyKey: key);

	private static (string, string?, string?, bool) Members(JiraServiceDeskCreateRequestResultV1 result)
		=> (result.IssueKey, result.Url, result.Status, result.AlreadyExisted);

	private static Task<JiraServiceDeskCreateRequestResultV1> CreateAsync(JiraStubHost host, JiraServiceDeskCreateRequestRequestV1 request)
		=> host.ServiceDesk.CreateRequestV1Async(request, JiraStubHost.Context("JiraServiceDesk/CreateRequest"), JiraStubHost.Cancel);

	private static Task<JiraServiceDeskGetRequestResultV1> GetAsync(JiraStubHost host)
		=> host.ServiceDesk.GetRequestV1Async(
			new JiraServiceDeskGetRequestRequestV1(JiraReplies.CONNECTION, "HELP-12"),
			JiraStubHost.Context("JiraServiceDesk/GetRequest"), JiraStubHost.Cancel);
}

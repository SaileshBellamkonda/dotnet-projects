// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

using GoldBull.Workflow.Steps.Jira.Internal;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>
/// A service can send a secret of its connection back, as it is or as the header held it. It leaves no result, no failure and no log.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JiraRedactionTests
{
	private const string TOKEN = JiraConnectionHost.TOKEN;

	private const string BASIC = JiraConnectionHost.BASIC;

	private const string ECHO_HEADER = $"X-Echo: {TOKEN}";

	private const string REDACTED = "[redacted]";

	[Theory]
	[InlineData(TOKEN)]
	[InlineData(BASIC)]
	public async Task ASecretInABody_IsRedactedInWhatAResultTakes(string echoed)
	{
		using JiraStepsServer server = new(JiraStepsServer.Reply("200 OK", JiraReplies.Summarized("see " + echoed), ECHO_HEADER));
		using JiraConnectionHost host = new(server.Address);

		JiraReply<IssueReply> reply = await host.ReadAsync().ConfigureAwait(true);

		Assert.Equal($"see {REDACTED}", reply.Text(reply.Body.Fields?.Summary));
		AssertNotLogged(host);
	}

	// A secret that stands across the place of the cut is taken out before the text is cut.
	[Fact]
	public async Task ASecretAcrossTheCut_LeavesNoHalf()
	{
		using JiraStepsServer server = new(JiraStepsServer.Reply("200 OK", JiraReplies.Summarized(new string('x', 250) + TOKEN)));
		using JiraConnectionHost host = new(server.Address);

		JiraReply<IssueReply> reply = await host.ReadAsync().ConfigureAwait(true);

		Assert.DoesNotContain("zq9", reply.Text(reply.Body.Fields?.Summary), StringComparison.Ordinal);
	}

	// Each shape of an error answer of Jira.
	[Theory]
	[InlineData("401 Unauthorized", $$"""{"errorMessages":["got {{TOKEN}} as Basic {{BASIC}}"]}""")]
	[InlineData("400 Bad Request", $$$"""{"errors":{"{{{TOKEN}}}":"got Basic {{{BASIC}}}"}}""")]
	[InlineData("500 Internal Server Error", $$"""{"errorMessage":"got {{TOKEN}}"}""")]
	[InlineData("403 Forbidden", $$"""{"message":"got {{BASIC}}"}""")]
	public async Task ASecretInAnErrorAnswer_IsRedactedInTheFailureAndTheLog(string status, string body)
	{
		using JiraStepsServer server = new(JiraStepsServer.Reply(status, body, ECHO_HEADER));
		using JiraConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		AssertHidden(failure);
		Assert.Contains(REDACTED, failure.Message, StringComparison.Ordinal);
		Assert.Contains(host.Logs, static entry => entry.Contains(REDACTED, StringComparison.Ordinal));
		AssertNotLogged(host);
	}

	// The limit that a refusal names is a header, which the failure quotes.
	[Fact]
	public async Task ASecretInTheHeaderOfARateRefusal_IsRedacted()
	{
		using JiraStepsServer server = new(JiraStepsServer.Reply(
			"429 Too Many Requests", JiraReplies.LIMIT, "Retry-After: 3600", $"RateLimit-Reason: {TOKEN}"));
		using JiraConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		AssertHidden(failure);
		Assert.Contains(REDACTED, failure.Message, StringComparison.Ordinal);
		AssertNotLogged(host);
	}

	[Fact]
	public async Task ASecretInTheAnswerToACredentialThatIsNotTaken_IsNotQuoted()
	{
		using JiraStepsServer server = new(JiraStepsServer.Reply(
			"200 OK", JiraReplies.Summarized(TOKEN), ECHO_HEADER, "X-Seraph-LoginReason: AUTHENTICATED_FAILED"));
		using JiraConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		AssertHidden(failure);
		AssertNotLogged(host);
	}

	// The HTTP client quotes a header line it cannot read, which the service can fill with what it was sent.
	[Fact]
	public async Task ASecretInAFailureOfTheTransport_IsRedacted()
	{
		using JiraStepsServer server = new($"HTTP/1.1 200 OK\r\nBad Header {TOKEN}\r\n\r\n");
		using JiraConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(host.CreateAsync).ConfigureAwait(true);

		AssertHidden(failure);
		Assert.Contains(host.Logs, static entry => entry.Contains(REDACTED, StringComparison.Ordinal));
		AssertNotLogged(host);
	}

	// Every text of an issue that the steps return, sent back as the secret itself. A secret that a document splits in two is whole again in the text.
	[Fact]
	public async Task ASecretInAnIssue_LeavesNoResultOfTheSteps()
	{
		string issue = $$$"""
			{"id":"1","key":"OPS-12","fields":{"summary":"{{{TOKEN}}}","issuetype":{"name":"{{{BASIC}}}"},"status":{"name":"{{{TOKEN}}}"},
			"labels":["{{{TOKEN}}}"],"description":{"type":"doc","version":1,"content":[{"type":"paragraph","content":[
				{"type":"text","text":"{{{TOKEN[..4]}}}"},{"type":"text","text":"{{{TOKEN[4..]}}}","marks":[{"type":"strong"} ]} ]} ]} } }
			""";
		string found = $$$"""{"issues":[{{{issue}}}],"isLast":true}""";
		using JiraStepsServer server = new(
			JiraStepsServer.Reply("200 OK", issue, ECHO_HEADER), JiraStepsServer.Reply("200 OK", found, ECHO_HEADER));
		using JiraConnectionHost host = new(server.Address);

		JiraGetIssueResultV1 read = await host.Steps.GetIssueV1Async(
			new JiraGetIssueRequestV1("jira", "OPS-12"), JiraStubHost.Context("Jira/GetIssue"), JiraConnectionHost.Cancel).ConfigureAwait(true);
		JiraSearchIssuesResultV1 searched = await host.Steps.SearchIssuesV1Async(
			new JiraSearchIssuesRequestV1("jira", "project = OPS"), JiraStubHost.Context("Jira/SearchIssues"), JiraConnectionHost.Cancel).ConfigureAwait(true);

		Assert.Equal(REDACTED, read.Summary);
		Assert.Equal(REDACTED, read.Description);
		Assert.Equal(REDACTED, read.IssueType);
		Assert.Equal(REDACTED, read.Status);
		Assert.Equal([REDACTED], read.Labels);
		Assert.Equal(REDACTED, Assert.Single(searched.Issues).Summary);
		AssertHidden(JsonSerializer.Serialize(read));
		AssertHidden(JsonSerializer.Serialize(searched));
		AssertNotLogged(host);
	}

	// The names of the transitions are quoted by the failure of one that the issue cannot make.
	[Fact]
	public async Task ASecretInTheTransitions_LeavesNoResultOrFailureOfTheSteps()
	{
		string transitions = $$$"""{"transitions":[{"id":"11","name":"{{{TOKEN}}}","to":{"name":"{{{BASIC}}}"} } ]}""";
		using JiraStepsServer server = new(JiraStepsServer.Reply("200 OK", transitions, ECHO_HEADER));
		using JiraConnectionHost host = new(server.Address);

		JiraListTransitionsResultV1 listed = await host.Steps.ListTransitionsV1Async(
			new JiraListTransitionsRequestV1("jira", "OPS-12"), JiraStubHost.Context("Jira/ListTransitions"), JiraConnectionHost.Cancel)
			.ConfigureAwait(true);
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.TransitionV1Async(
			new JiraTransitionRequestV1("jira", "OPS-12", "Close"), JiraStubHost.Context("Jira/Transition"), JiraConnectionHost.Cancel))
			.ConfigureAwait(true);

		Assert.Equal(new JiraAvailableTransitionV1("11", REDACTED, REDACTED), Assert.Single(listed.Transitions));
		Assert.Contains($"It can make: {REDACTED} (11).", failure.Message, StringComparison.Ordinal);
		AssertHidden(failure);
		AssertNotLogged(host);
	}

	private static void AssertHidden(string text)
	{
		Assert.DoesNotContain(TOKEN, text, StringComparison.Ordinal);
		Assert.DoesNotContain(BASIC, text, StringComparison.Ordinal);
	}

	// The failure details are what the history keeps, and ToString shows the inner exceptions.
	private static void AssertHidden(StepFailureException failure)
	{
		AssertHidden(failure.ToString());
		AssertHidden(JsonSerializer.Serialize(failure.FailureDetails));
	}

	private static void AssertNotLogged(JiraConnectionHost host)
	{
		foreach (string entry in host.Logs)
		{
			AssertHidden(entry);
		}
	}
}

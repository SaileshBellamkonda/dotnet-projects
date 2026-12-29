// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>
/// Covers <c>Jira/ListTransitions</c> and <c>Jira/Transition</c>. Jira lists the transitions that the account can make from the status of the
/// issue, and takes one by its id, with status 204.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JiraTransitionStepTests
{
	private const string TRANSITIONS = """
		{"expand":"transitions","transitions":[
			{"id":"11","name":"Start","to":{"name":"In Progress"},"isAvailable":true},
			{"id":"21","name":"Close","to":{"name":"Done"}},
			{"id":"31","name":"close","to":{"name":"Rejected"}},
			{"id":"41","name":"Hidden","to":{"name":"Nowhere"},"isAvailable":false}]}
		""";

	private static StubReply Listed => new(TRANSITIONS);

	private static StubReply Moved => new(string.Empty, HttpStatusCode.NoContent);

	[Fact]
	public async Task TheTransitions_AreListed()
	{
		using JiraStubHost host = new(Listed);

		JiraListTransitionsResultV1 result = await ListAsync(host).ConfigureAwait(true);

		Assert.Equal(
			[
				new JiraAvailableTransitionV1("11", "Start", "In Progress"),
				new JiraAvailableTransitionV1("21", "Close", "Done"),
				new JiraAvailableTransitionV1("31", "close", "Rejected"),
			],
			result.Transitions);
		SentRequest sent = Assert.Single(host.Sent);
		Assert.Equal(HttpMethod.Get, sent.Method);
		Assert.Equal(JiraStubHost.BASE_ADDRESS + "rest/api/3/issue/OPS-12/transitions", sent.Address.AbsoluteUri);
		Assert.Equal("Jira/ListTransitions", Assert.Single(host.ClientSteps));
	}

	[Fact]
	public async Task ALongList_IsCutToAHundred()
	{
		string transitions = string.Join(',', Enumerable.Range(1, 120).Select(
			static id => string.Create(CultureInfo.InvariantCulture, $$"""{"id":"{{id}}"}""")));
		using JiraStubHost host = new(new StubReply($$$"""{"transitions":[{{{transitions}}}]}"""));

		JiraListTransitionsResultV1 result = await ListAsync(host).ConfigureAwait(true);

		Assert.Equal(100, result.Transitions.Count);
		Assert.Equal(new JiraAvailableTransitionV1("1", string.Empty, ToStatus: null), result.Transitions[0]);
	}

	[Theory]
	[InlineData("{}")]
	[InlineData("""{"transitions":[{"name":"no id"}]}""")]
	public async Task AListWithoutItsResult_Fails(string body)
	{
		using JiraStubHost host = new(new StubReply(body));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => ListAsync(host)).ConfigureAwait(true);

		Assert.Contains("without its result", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("11", "11", "In Progress")]
	[InlineData("start", "11", "In Progress")]
	[InlineData("31", "31", "Rejected")]
	public async Task ATransition_IsNamedByItsIdOrName(string named, string id, string status)
	{
		using JiraStubHost host = new(Listed, Moved);

		JiraTransitionResultV1 result = await MoveAsync(host, named).ConfigureAwait(true);

		Assert.Equal(("OPS-12", status), (result.IssueKey, result.Status));
		Assert.Equal(2, host.Sent.Count);
		SentRequest sent = host.Sent[1];
		Assert.Equal(HttpMethod.Post, sent.Method);
		Assert.Equal(JiraStubHost.BASE_ADDRESS + "rest/api/3/issue/OPS-12/transitions", sent.Address.AbsoluteUri);
		Assert.Equal($$$"""{"transition":{"id":"{{{id}}}"} }""".Replace(" ", string.Empty, StringComparison.Ordinal), sent.Body);
		Assert.Equal(ConnectionRetryMode.RateLimitOnly, sent.RetryMode);
	}

	// What the issue can make is named, so that the input can be put right.
	[Theory]
	[InlineData("Reopen")]
	[InlineData("Hidden")]
	[InlineData("41")]
	public async Task ATransitionThatTheIssueCannotMake_FailsAndNamesThoseItCan(string named)
	{
		using JiraStubHost host = new(Listed, Moved);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => MoveAsync(host, named)).ConfigureAwait(true);

		Assert.Equal(
			$"Jira/Transition through the connection 'jira' found no transition '{named}' that the issue can make. "
				+ "It can make: Start (11), Close (21), close (31).",
			failure.Message);
		Assert.Single(host.Sent);
	}

	[Fact]
	public async Task AnIssueWithoutTransitions_SaysSo()
	{
		using JiraStubHost host = new(new StubReply("""{"transitions":[]}"""));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => MoveAsync(host, "Close")).ConfigureAwait(true);

		Assert.EndsWith("It can make: none.", failure.Message, StringComparison.Ordinal);
	}

	// Two transitions of one name lead to different statuses, so neither is picked.
	[Fact]
	public async Task ANameOfTwoTransitions_Fails()
	{
		using JiraStubHost host = new(Listed, Moved);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => MoveAsync(host, "Close")).ConfigureAwait(true);

		Assert.Equal(
			"Jira/Transition through the connection 'jira' found more than one transition 'Close'. Give the id: 21, 31.", failure.Message);
		Assert.Single(host.Sent);
	}

	[Theory]
	[InlineData("OPS-12", " ")]
	[InlineData("..", "11")]
	public async Task ATransitionThatCannotBeUsed_SendsNothing(string issue, string named)
	{
		using JiraStubHost host = new(Listed, Moved);

		await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.TransitionV1Async(
			new JiraTransitionRequestV1("jira", issue, named), cancellationToken: JiraStubHost.Cancel)).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	private static Task<JiraListTransitionsResultV1> ListAsync(JiraStubHost host)
		=> host.Steps.ListTransitionsV1Async(
			new JiraListTransitionsRequestV1("jira", "OPS-12"), JiraStubHost.Context("Jira/ListTransitions"), JiraStubHost.Cancel);

	private static Task<JiraTransitionResultV1> MoveAsync(JiraStubHost host, string named)
		=> host.Steps.TransitionV1Async(
			new JiraTransitionRequestV1("jira", "OPS-12", named), JiraStubHost.Context("Jira/Transition"), JiraStubHost.Cancel);
}

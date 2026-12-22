// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests that the list, count, total header and trend routes hand a restricted caller's name patterns to the store.
/// </summary>
/// <remarks>
/// The expectations come from the name restriction rules: the patterns come only from the authorizer, never from the
/// request; an unrestricted caller gets no patterns, so nothing changes for it; a list that is empty selects nothing; a
/// client's own name filter is applied beside the patterns, never instead of them; and a restricted caller is refused on
/// a store that does not declare it applies the patterns, because such a store would answer with everything. The 403
/// answers the same way the name gate does on a route that cannot apply the names.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowNameListRestrictionTests
{
	private const string TREND_QUERY = "from=2026-01-01T00:00:00Z&to=2026-01-01T01:00:00Z&bucket=00:10:00";

	private static readonly string[] _callerPatterns = ["Orders*", "Pay?"];

	private static readonly (string Operation, string Route)[] _routes =
	[
		("Query", "default/workflows"),
		("Count", "default/workflows/counts"),
		("Trend", $"default/workflows/counts/trend?{TREND_QUERY}"),
	];

	[Fact]
	public async Task RestrictedCaller_List_PassesExactlyTheCallersPatterns()
	{
		NameFilteringWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns));

		using HttpResponseMessage response = await host.GetAsync("default/workflows", WorkflowApiPolicies.WORKFLOWS_LIST).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		RecordedNameCall call = Assert.Single(store.Calls);
		Assert.Equal("Query", call.Operation);
		Assert.Equal(_callerPatterns, call.Patterns);
		Assert.False(response.Headers.Contains("X-Total-Count"));
	}

	[Fact]
	public async Task RestrictedCaller_ListWithTotal_PassesThePatternsToThePageAndTheTotal()
	{
		NameFilteringWorkflowStore store = new() { Counts = new Dictionary<WorkflowStatus, long> { [WorkflowStatus.Completed] = 3 } };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns));

		using HttpResponseMessage response = await host.GetAsync("default/workflows?includeTotal=true", WorkflowApiPolicies.WORKFLOWS_LIST).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("3", Assert.Single(response.Headers.GetValues("X-Total-Count")));
		Assert.Equal(["Query", "Count"], store.Calls.Select(static call => call.Operation));
		Assert.All(store.Calls, static call => Assert.Equal(_callerPatterns, call.Patterns));
	}

	[Fact]
	public async Task RestrictedCaller_Count_PassesExactlyTheCallersPatterns()
	{
		NameFilteringWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns));

		using HttpResponseMessage response = await host.GetAsync("default/workflows/counts", WorkflowApiPolicies.WORKFLOWS_LIST).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		RecordedNameCall call = Assert.Single(store.Calls);
		Assert.Equal("Count", call.Operation);
		Assert.Equal(_callerPatterns, call.Patterns);
	}

	[Fact]
	public async Task RestrictedCaller_Trend_PassesExactlyTheCallersPatterns()
	{
		NameFilteringWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns));

		using HttpResponseMessage response = await host.GetAsync($"default/workflows/counts/trend?{TREND_QUERY}", WorkflowApiPolicies.WORKFLOWS_LIST).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		RecordedNameCall call = Assert.Single(store.Calls);
		Assert.Equal("Trend", call.Operation);
		Assert.Equal(_callerPatterns, call.Patterns);
	}

	[Theory]
	[InlineData("*")]
	[InlineData("Orders", "*")]
	public async Task UnrestrictedCaller_PassesNoPatterns_OnEveryRoute(params string[] patterns)
	{
		NameFilteringWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(patterns));

		foreach ((_, string route) in _routes)
		{
			using HttpResponseMessage response = await host.GetAsync(route, WorkflowApiPolicies.WORKFLOWS_LIST).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		}

		Assert.Equal(_routes.Select(static route => route.Operation), store.Calls.Select(static call => call.Operation));
		Assert.All(store.Calls, static call => Assert.Null(call.Patterns));
	}

	[Fact]
	public async Task NoAuthorizerRegistered_PassesNoPatterns_EvenOnAStoreThatCannotApplyThem()
	{
		RecordingWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, authorizer: null);

		foreach ((_, string route) in _routes)
		{
			using HttpResponseMessage response = await host.GetAsync(route, WorkflowApiPolicies.WORKFLOWS_LIST).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		}

		Assert.Equal(_routes.Length, store.Calls.Count);
		Assert.All(store.Calls, static call => Assert.Null(call.Patterns));
	}

	[Fact]
	public async Task RestrictedCaller_ClientNameFilter_IsAppliedBesideThePatterns()
	{
		NameFilteringWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns));

		foreach ((_, string route) in _routes)
		{
			string separator = route.Contains('?', StringComparison.Ordinal) ? "&" : "?";
			using HttpResponseMessage response = await host.GetAsync($"{route}{separator}namePrefix=Secret", WorkflowApiPolicies.WORKFLOWS_LIST).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		}

		Assert.Equal(_routes.Length, store.Calls.Count);
		Assert.All(store.Calls, static call =>
		{
			Assert.Equal("Secret", call.NamePrefix);
			Assert.Equal(_callerPatterns, call.Patterns);
		});
	}

	[Fact]
	public async Task RestrictedCaller_EmptyList_PassesAnEmptyListNotNull_AndAnswersWithNothing()
	{
		NameFilteringWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer());

		foreach ((_, string route) in _routes)
		{
			using HttpResponseMessage response = await host.GetAsync(route, WorkflowApiPolicies.WORKFLOWS_LIST).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		}

		Assert.Equal(_routes.Length, store.Calls.Count);
		Assert.All(store.Calls, static call =>
		{
			Assert.NotNull(call.Patterns);
			Assert.Empty(call.Patterns);
		});
	}

	[Fact]
	public async Task RestrictedCaller_OnAStoreWithoutTheMarker_IsRefusedAndTheStoreIsNeverAsked()
	{
		RecordingWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns));

		foreach ((_, string route) in _routes)
		{
			using HttpResponseMessage response = await host.GetAsync(route, WorkflowApiPolicies.WORKFLOWS_LIST).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		}

		using HttpResponseMessage withTotal = await host.GetAsync("default/workflows?includeTotal=true", WorkflowApiPolicies.WORKFLOWS_LIST).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.Forbidden, withTotal.StatusCode);
		Assert.False(withTotal.Headers.Contains("X-Total-Count"));
		Assert.Empty(store.Calls);
	}

	[Fact]
	public async Task RestrictedCaller_WithAnEmptyList_OnAStoreWithoutTheMarker_IsStillRefused()
	{
		RecordingWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer());

		using HttpResponseMessage response = await host.GetAsync("default/workflows", WorkflowApiPolicies.WORKFLOWS_LIST).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Empty(store.Calls);
	}

	[Fact]
	public async Task RestrictedCaller_CannotWidenThePatterns_ThroughTheRequest()
	{
		NameFilteringWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns));
		Dictionary<string, string> headers = new(StringComparer.Ordinal)
		{
			["X-Workflow-Names"] = "*",
			["X-Allowed-Name-Patterns"] = "*",
		};

		foreach ((_, string route) in _routes)
		{
			string separator = route.Contains('?', StringComparison.Ordinal) ? "&" : "?";
			using HttpResponseMessage response = await host.GetAsync(
				$"{route}{separator}allowedNamePatterns=*&AllowedNamePatterns=*&workflowNames=*",
				WorkflowApiPolicies.WORKFLOWS_LIST,
				headers).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		}

		Assert.Equal(_routes.Length, store.Calls.Count);
		Assert.All(store.Calls, static call => Assert.Equal(_callerPatterns, call.Patterns));
	}
}

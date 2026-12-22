// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.RegularExpressions;

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests that the child list and the recent runs show a restricted caller only allowed names.
/// </summary>
/// <remarks>
/// The expectations come from the name restriction rules: a hidden parent answers as a missing one before its children
/// are read; child rows of other names are cut from the page, never refilled, so a short or empty page with a token is
/// the honest answer; and a name the caller may not see has no runs for them, answered without reading the store.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class WorkflowNameChildrenRunsTests
{
	private const string CHILDREN = "default/workflows/parent/children";
	private const string RUNS = "default/runs?name=Order";

	private static readonly string[] _listAndRead = [WorkflowApiPolicies.WORKFLOWS_LIST, WorkflowApiPolicies.WORKFLOWS_READ];

	private static WorkflowSnapshot Parent(string name) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = "parent", ExecutionId = "e-1" },
		Name = name,
		Status = WorkflowStatus.Running,
	};

	private static WorkflowSnapshot Child(string instanceId, string name) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = "x" },
		Parent = new ParentWorkflowInfo { Instance = new WorkflowInstanceId { InstanceId = "parent", ExecutionId = "e-1" }, TaskScheduleId = 0 },
		Name = name,
		Status = WorkflowStatus.Completed,
		CreatedTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
		LastUpdatedTime = new DateTime(2026, 1, 1, 0, 1, 0, DateTimeKind.Utc),
	};

	private static WorkflowSnapshot Run(string instanceId, string name) => RunFixtures.Snapshot(WorkflowStatus.Completed, instanceId) with { Name = name };

	private static async Task<string[]> ChildIdsAsync(HttpResponseMessage response)
	{
		using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		return [.. body.RootElement.GetProperty("instances").EnumerateArray().Select(static instance => instance.GetProperty("instanceId").GetString()!)];
	}

	[Fact]
	public async Task Children_OfAnAllowedParent_AreCutToTheAllowedNames()
	{
		FakeWorkflowStore store = new()
		{
			Snapshot = Parent("Order"),
			ChildrenResult = new WorkflowQueryResult { Instances = [Child("c-1", "Ship"), Child("c-2", "Secret"), Child("c-3", "Ship")], ContinuationToken = "next" },
		};
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order", "Ship"));

		using HttpResponseMessage response = await host.GetAsync(CHILDREN, _listAndRead).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(["c-1", "c-3"], await ChildIdsAsync(response).ConfigureAwait(true));
		using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal("next", body.RootElement.GetProperty("continuationToken").GetString());
		Assert.Equal(["continuationToken", "instances"], body.RootElement.EnumerateObject().Select(static property => property.Name).Order(StringComparer.Ordinal));
	}

	[Fact]
	public async Task Children_PageThatFiltersToEmpty_KeepsItsToken()
	{
		FakeWorkflowStore store = new()
		{
			Snapshot = Parent("Order"),
			ChildrenResult = new WorkflowQueryResult { Instances = [Child("c-1", "Secret"), Child("c-2", "Secret")], ContinuationToken = "next" },
		};
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order"));

		using HttpResponseMessage response = await host.GetAsync(CHILDREN, _listAndRead).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Empty(await ChildIdsAsync(response).ConfigureAwait(true));
		using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal("next", body.RootElement.GetProperty("continuationToken").GetString());
	}

	[Fact]
	public async Task Children_PageToken_IsPassedToTheStoreUnchanged()
	{
		FakeWorkflowStore store = new() { Snapshot = Parent("Order") };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order"));

		using HttpResponseMessage response = await host.GetAsync($"{CHILDREN}?continuationToken=abc", _listAndRead).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("abc", store.LastChildRead!.Value.ContinuationToken);
	}

	[Fact]
	public async Task Children_OfAHiddenParent_AreAnsweredAsAMissingParent_AndNeverRead()
	{
		FakeWorkflowStore hidden = new() { Snapshot = Parent("Order"), ChildrenResult = new WorkflowQueryResult { Instances = [Child("c-1", "Order")] } };
		FakeWorkflowStore missing = new() { Snapshot = null };
		using WorkflowNameTestHost hiddenHost = new(hidden, new FakeWorkflowNameAuthorizer("Pay*"));
		using WorkflowNameTestHost missingHost = new(missing, new FakeWorkflowNameAuthorizer("Pay*"));

		using HttpResponseMessage hiddenResponse = await hiddenHost.GetAsync(CHILDREN, _listAndRead).ConfigureAwait(true);
		using HttpResponseMessage missingResponse = await missingHost.GetAsync(CHILDREN, _listAndRead).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
		await AssertSameAnswerAsync(missingResponse, hiddenResponse).ConfigureAwait(true);
		Assert.Null(hidden.LastChildRead);
		Assert.Equal(0, hidden.HistoryPageReads);
	}

	[Fact]
	public async Task Children_EmptyList_HidesEverything()
	{
		FakeWorkflowStore store = new() { Snapshot = Parent("Order"), ChildrenResult = new WorkflowQueryResult { Instances = [Child("c-1", "Order")] } };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer());

		using HttpResponseMessage response = await host.GetAsync(CHILDREN, _listAndRead).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Null(store.LastChildRead);
	}

	[Fact]
	public async Task Children_UnrestrictedCaller_GetsEveryChild_WithTheCallsItAlwaysMade()
	{
		FakeWorkflowStore store = new()
		{
			Snapshot = Parent("Order"),
			ChildrenResult = new WorkflowQueryResult { Instances = [Child("c-1", "Ship"), Child("c-2", "Secret")] },
		};
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"));

		using HttpResponseMessage response = await host.GetAsync(CHILDREN, _listAndRead).ConfigureAwait(true);

		Assert.Equal(["c-1", "c-2"], await ChildIdsAsync(response).ConfigureAwait(true));
		Assert.Equal(1, store.StateReads);
		Assert.Equal(1, store.HistoryPageReads);
	}

	[Fact]
	public async Task Runs_OfAnAllowedName_AreListed()
	{
		FakeWorkflowStore store = new() { RecentRuns = [Run("r-1", "Order"), Run("r-2", "Order")] };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Ord*"));

		using HttpResponseMessage response = await host.GetAsync(RUNS, _listAndRead).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(2, body.RootElement.GetProperty("runs").GetArrayLength());
	}

	[Theory]
	[InlineData("Pay*", "Order")]
	[InlineData("order", "Order")]
	[InlineData("Workflow/*", "Workflow/EntityCall")]
	public async Task Runs_OfAHiddenName_AreAnsweredAsANameWithNoRuns_WithoutReadingTheStore(string pattern, string name)
	{
		FakeWorkflowStore hidden = new() { RecentRuns = [Run("r-1", name)] };
		FakeWorkflowStore empty = new() { RecentRuns = [] };
		using WorkflowNameTestHost hiddenHost = new(hidden, new FakeWorkflowNameAuthorizer(pattern));
		using WorkflowNameTestHost emptyHost = new(empty, new FakeWorkflowNameAuthorizer("*"));
		string route = $"default/runs?name={Uri.EscapeDataString(name)}";

		using HttpResponseMessage hiddenResponse = await hiddenHost.GetAsync(route, _listAndRead).ConfigureAwait(true);
		using HttpResponseMessage emptyResponse = await emptyHost.GetAsync(route, _listAndRead).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, emptyResponse.StatusCode);
		await AssertSameAnswerAsync(emptyResponse, hiddenResponse).ConfigureAwait(true);
		Assert.Null(hidden.LastRecentRunsRead);
		Assert.Equal(0, hidden.HistoryPageReads);
	}

	[Theory]
	[InlineData("&limit=1000")]
	[InlineData("&includeHidden=true")]
	public async Task Runs_OfAHiddenName_StayHidden_WhateverTheOtherParametersSay(string extra)
	{
		FakeWorkflowStore store = new() { RecentRuns = [Run("r-1", "Order")] };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Pay*"));

		using HttpResponseMessage response = await host.GetAsync($"{RUNS}{extra}", _listAndRead).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Null(store.LastRecentRunsRead);
	}

	[Fact]
	public async Task Runs_EmptyList_HidesEveryName()
	{
		FakeWorkflowStore store = new() { RecentRuns = [Run("r-1", "Order")] };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer());

		using HttpResponseMessage response = await host.GetAsync(RUNS, _listAndRead).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Null(store.LastRecentRunsRead);
	}

	[Fact]
	public async Task Runs_OfAnAllowedName_DoNotIncludeAnEntityOfAnotherName()
	{
		FakeWorkflowStore store = new()
		{
			RecentRuns = [Run("r-1", "Order"), Run(EntityInstanceId.Format("Counter", "k1"), "Order")],
		};
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order"));

		using HttpResponseMessage response = await host.GetAsync(RUNS, _listAndRead).ConfigureAwait(true);

		using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(1, body.RootElement.GetProperty("runs").GetArrayLength());
	}

	[Fact]
	public async Task Runs_UnrestrictedCaller_IsServedAsBefore()
	{
		FakeWorkflowStore store = new() { RecentRuns = [Run("r-1", "Order")] };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"));

		using HttpResponseMessage response = await host.GetAsync(RUNS, _listAndRead).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(("Order", 25), store.LastRecentRunsRead);
	}

	private static async Task AssertSameAnswerAsync(HttpResponseMessage expected, HttpResponseMessage actual)
	{
		Assert.Equal(expected.StatusCode, actual.StatusCode);
		Assert.Equal(Describe(expected), Describe(actual));
		Assert.Equal(
			WithoutTraceId(await expected.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)),
			WithoutTraceId(await actual.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)));
	}

	private static List<string> Describe(HttpResponseMessage response)
		=> [.. response.Headers.Concat(response.Content.Headers)
			.Where(static header => !string.Equals(header.Key, "Date", StringComparison.OrdinalIgnoreCase))
			.OrderBy(static header => header.Key, StringComparer.OrdinalIgnoreCase)
			.Select(static header => $"{header.Key}: {string.Join(",", header.Value)}")];

	private static string WithoutTraceId(string body) => TraceIdPattern().Replace(body, "\"traceId\":\"\"");

	[GeneratedRegex("\"traceId\":\"[^\"]*\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	private static partial Regex TraceIdPattern();
}

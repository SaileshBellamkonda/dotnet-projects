// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests that the history, log and pending reads of an execution need an execution the caller may see.
/// </summary>
/// <remarks>
/// The expectations come from the name restriction rules: a hidden execution answers exactly as a missing one, and it
/// does so before any history, log or queue data is read, so nothing of it can reach the caller. The execution named by
/// the route is the one checked, so an older execution of an allowed instance can be hidden while the current one is not.
/// An unrestricted caller keeps the calls the routes always made.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class WorkflowNameDetailReadTests
{
	private const string INSTANCE = $"default/workflows/{RunFixtures.INSTANCE_ID}";

	/// <summary>The routes that take an execution, with the store each needs and what shows its data was read.</summary>
	public static TheoryData<string> Routes => ["history", "historyEvent", "logs", "pending", "pendingSteps"];

	private static WorkflowSnapshot Snapshot(string name, string executionId = "e-1", WorkflowStatus status = WorkflowStatus.Running)
		=> RunFixtures.Snapshot(status, executionId: executionId) with { Name = name };

	private static FakeWorkflowStore NewStore(string route, WorkflowSnapshot? snapshot)
	{
		FakeWorkflowStore store = route switch
		{
			"logs" => new FakeLogWorkflowStore(),
			"pending" or "pendingSteps" => new FakeStepQueueWorkflowStore(),
			_ => new FakeWorkflowStore(),
		};
		store.Snapshot = snapshot;
		store.History = RunFixtures.History(ending: null);
		return store;
	}

	private static string Path(string route, string executionId = "e-1") => route switch
	{
		"history" => $"{INSTANCE}/executions/{executionId}/history",
		"historyEvent" => $"{INSTANCE}/executions/{executionId}/history/0",
		"logs" => $"{INSTANCE}/executions/{executionId}/logs",
		"pending" => $"{INSTANCE}/pending",
		"pendingSteps" => $"{INSTANCE}/pending/steps",
		_ => throw new ArgumentOutOfRangeException(nameof(route)),
	};

	private static string Scope(string route) => route == "logs" ? WorkflowApiPolicies.LOGS_READ : WorkflowApiPolicies.WORKFLOWS_READ;

	/// <summary>Reports whether the store was asked for any data of the execution beyond its state.</summary>
	private static bool DataWasRead(FakeWorkflowStore store) => store switch
	{
		FakeLogWorkflowStore logs => logs.LastLogQuery is not null,
		FakeStepQueueWorkflowStore queue => queue.LastStepQueueInstanceId is not null || queue.LastHistoryExecutionId is not null,
		_ => store.LastHistoryExecutionId is not null || store.HistoryPageReads > 0,
	};

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task RestrictedCaller_AllowedExecution_IsServed(string route)
	{
		FakeWorkflowStore store = NewStore(route, Snapshot("Order"));
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Ord*"));

		using HttpResponseMessage response = await host.GetAsync(Path(route), Scope(route)).ConfigureAwait(true);

		Assert.True(DataWasRead(store));
		if (route != "historyEvent")
		{
			Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		}
	}

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task RestrictedCaller_HiddenExecution_IsAnsweredAsAMissingOne_AndNoDataIsRead(string route)
	{
		FakeWorkflowStore hidden = NewStore(route, Snapshot("Order"));
		FakeWorkflowStore missing = NewStore(route, snapshot: null);
		using WorkflowNameTestHost hiddenHost = new(hidden, new FakeWorkflowNameAuthorizer("Pay*"));
		using WorkflowNameTestHost missingHost = new(missing, new FakeWorkflowNameAuthorizer("Pay*"));

		using HttpResponseMessage hiddenResponse = await hiddenHost.GetAsync(Path(route), Scope(route)).ConfigureAwait(true);
		using HttpResponseMessage missingResponse = await missingHost.GetAsync(Path(route), Scope(route)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
		Assert.Equal(missingResponse.StatusCode, hiddenResponse.StatusCode);
		Assert.Equal(Describe(missingResponse), Describe(hiddenResponse));
		Assert.Equal(
			WithoutTraceId(await missingResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)),
			WithoutTraceId(await hiddenResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true)));
		Assert.False(DataWasRead(hidden));
	}

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task RestrictedCaller_EmptyList_HidesEveryExecution(string route)
	{
		FakeWorkflowStore store = NewStore(route, Snapshot("Order"));
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer());

		using HttpResponseMessage response = await host.GetAsync(Path(route), Scope(route)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.False(DataWasRead(store));
	}

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task RestrictedCaller_EntityWithADisallowedEntityName_IsHidden(string route)
	{
		FakeWorkflowStore store = NewStore(route, Snapshot("Order") with { Instance = new WorkflowInstanceId { InstanceId = EntityInstanceId.Format("Counter", "k1"), ExecutionId = "e-1" } });
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order"));

		using HttpResponseMessage response = await host.GetAsync(Path(route), Scope(route)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.False(DataWasRead(store));
	}

	[Theory]
	[MemberData(nameof(Routes))]
	public async Task UnrestrictedCaller_KeepsTheCallsTheRouteAlwaysMade(string route)
	{
		FakeWorkflowStore store = NewStore(route, Snapshot("Anything"));
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"));

		using HttpResponseMessage response = await host.GetAsync(Path(route), Scope(route)).ConfigureAwait(true);

		Assert.True(DataWasRead(store));
		// History is asked for by its own read and logs, empty, ask once whether the execution exists; the pending
		// reads look the instance up once. The restriction adds no lookup.
		int expectedStateReads = route is "history" or "historyEvent" ? 0 : 1;
		Assert.Equal(expectedStateReads, store.StateReads);
		if (route != "historyEvent")
		{
			Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		}
	}

	[Theory]
	[InlineData("history")]
	[InlineData("historyEvent")]
	[InlineData("logs")]
	public async Task RestrictedCaller_ExecutionOfAnAllowedInstance_IsCheckedByItsOwnName(string route)
	{
		FakeWorkflowStore store = NewStore(route, Snapshot("Order", "e-2"));
		store.SnapshotsByExecutionId = new Dictionary<string, WorkflowSnapshot>
		{
			["e-1"] = Snapshot("Payment", "e-1", WorkflowStatus.Completed),
			["e-2"] = Snapshot("Order", "e-2"),
		};
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Order"));

		using HttpResponseMessage older = await host.GetAsync(Path(route, "e-1"), Scope(route)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, older.StatusCode);
		Assert.False(DataWasRead(store));

		using HttpResponseMessage current = await host.GetAsync(Path(route, "e-2"), Scope(route)).ConfigureAwait(true);

		Assert.True(DataWasRead(store));
		if (route != "historyEvent")
		{
			Assert.Equal(HttpStatusCode.OK, current.StatusCode);
		}
	}

	/// <summary>Lists the headers of a response, the clock aside, so that two answers can be compared.</summary>
	private static List<string> Describe(HttpResponseMessage response)
		=> [.. response.Headers.Concat(response.Content.Headers)
			.Where(static header => !string.Equals(header.Key, "Date", StringComparison.OrdinalIgnoreCase))
			.OrderBy(static header => header.Key, StringComparer.OrdinalIgnoreCase)
			.Select(static header => $"{header.Key}: {string.Join(",", header.Value)}")];

	private static string WithoutTraceId(string body) => TraceIdPattern().Replace(body, "\"traceId\":\"\"");

	[GeneratedRegex("\"traceId\":\"[^\"]*\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	private static partial Regex TraceIdPattern();
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.RegularExpressions;

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests that a restricted caller purges only instances whose every execution it may see.
/// </summary>
/// <remarks>
/// The expectations come from the name restriction rules: the server, never the body, hands the store the caller's
/// patterns, and a store that cannot apply them is refused; the store purges an instance only when every execution of it
/// is allowed. When a single purge removes nothing, a restricted caller hears the 409 of a running instance only for an
/// instance it may see whole; any other answers as an instance that is not there. The fake store only reports a count, so
/// these tests prove what the server asks and answers, and the store's own rule is proved against the database.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class WorkflowNamePurgeTests
{
	private const string ONE = "default/workflows/order-1";
	private const string FILTERED = "default/workflows/purge";
	private const string FILTER_BODY = """{"createdTimeFrom":"2026-01-01T00:00:00Z","runtimeStatus":["Completed"]}""";

	private static readonly string[] _callerPatterns = ["Orders*", "Pay?"];

	private static WorkflowSnapshot Existing(string name, WorkflowStatus status = WorkflowStatus.Running, string executionId = "e-1")
		=> RunFixtures.Snapshot(status, "order-1", executionId) with { Name = name };

	[Fact]
	public async Task Single_RestrictedCaller_PassesTheCallersPatterns_AndReportsWhatTheStorePurged()
	{
		NameFilteringWorkflowStore store = new() { PurgeCount = 1 };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns));

		using HttpResponseMessage response = await host.DeleteAsync(ONE, WorkflowApiPolicies.WORKFLOWS_PURGE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(_callerPatterns, store.LastPurgeFilter!.AllowedNamePatterns);
		Assert.Equal(["order-1"], store.LastPurgeFilter.InstanceIds);
		Assert.Equal(0, store.StateReads);
	}

	[Fact]
	public async Task Single_RestrictedCaller_HiddenRunningInstance_Is404_NotTheConflictOfARunningOne()
	{
		NameFilteringWorkflowStore hiddenStore = new() { Snapshot = Existing("Secret") };
		NameFilteringWorkflowStore missingStore = new() { Snapshot = null };
		NameFilteringWorkflowStore allowedStore = new() { Snapshot = Existing("Orders") };
		using WorkflowNameTestHost hiddenHost = new(hiddenStore, new FakeWorkflowNameAuthorizer("Orders"));
		using WorkflowNameTestHost missingHost = new(missingStore, new FakeWorkflowNameAuthorizer("Orders"));
		using WorkflowNameTestHost allowedHost = new(allowedStore, new FakeWorkflowNameAuthorizer("Orders"));

		using HttpResponseMessage hidden = await hiddenHost.DeleteAsync(ONE, WorkflowApiPolicies.WORKFLOWS_PURGE).ConfigureAwait(true);
		using HttpResponseMessage missing = await missingHost.DeleteAsync(ONE, WorkflowApiPolicies.WORKFLOWS_PURGE).ConfigureAwait(true);
		using HttpResponseMessage allowed = await allowedHost.DeleteAsync(ONE, WorkflowApiPolicies.WORKFLOWS_PURGE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, allowed.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
		await AssertSameAnswerAsync(missing, hidden).ConfigureAwait(true);
		Assert.Equal(["Orders"], hiddenStore.LastPurgeFilter!.AllowedNamePatterns);
	}

	[Fact]
	public async Task Single_RestrictedCaller_InstanceWithADisallowedExecution_Is404()
	{
		NameFilteringWorkflowStore mixed = new()
		{
			Snapshot = Existing("Orders", executionId: "e-2"),
			Executions = [Existing("Orders", executionId: "e-2"), Existing("Secret", WorkflowStatus.Completed, "e-1")],
		};
		NameFilteringWorkflowStore whole = new()
		{
			Snapshot = Existing("Orders", executionId: "e-2"),
			Executions = [Existing("Orders", executionId: "e-2"), Existing("Orders", WorkflowStatus.Completed, "e-1")],
		};
		using WorkflowNameTestHost mixedHost = new(mixed, new FakeWorkflowNameAuthorizer("Orders"));
		using WorkflowNameTestHost wholeHost = new(whole, new FakeWorkflowNameAuthorizer("Orders"));

		using HttpResponseMessage mixedResponse = await mixedHost.DeleteAsync(ONE, WorkflowApiPolicies.WORKFLOWS_PURGE).ConfigureAwait(true);
		using HttpResponseMessage wholeResponse = await wholeHost.DeleteAsync(ONE, WorkflowApiPolicies.WORKFLOWS_PURGE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, mixedResponse.StatusCode);
		Assert.Equal(HttpStatusCode.Conflict, wholeResponse.StatusCode);
	}

	[Fact]
	public async Task Single_RestrictedCaller_EmptyList_PassesAnEmptyListAndAnswers404()
	{
		NameFilteringWorkflowStore store = new() { Snapshot = Existing("Orders") };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer());

		using HttpResponseMessage response = await host.DeleteAsync(ONE, WorkflowApiPolicies.WORKFLOWS_PURGE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.NotNull(store.LastPurgeFilter!.AllowedNamePatterns);
		Assert.Empty(store.LastPurgeFilter.AllowedNamePatterns);
	}

	[Fact]
	public async Task Single_RestrictedCaller_OnAStoreWithoutTheMarker_IsRefused_AndNothingIsPurged()
	{
		RecordingWorkflowStore store = new() { PurgeCount = 1 };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns));

		using HttpResponseMessage response = await host.DeleteAsync(ONE, WorkflowApiPolicies.WORKFLOWS_PURGE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Null(store.LastPurgeFilter);
	}

	[Fact]
	public async Task Single_UnrestrictedCaller_IsServedAsBefore_WithOneReadWhenNothingWasPurged()
	{
		RecordingWorkflowStore store = new() { Snapshot = Existing("Secret") };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"));

		using HttpResponseMessage response = await host.DeleteAsync(ONE, WorkflowApiPolicies.WORKFLOWS_PURGE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
		Assert.Null(store.LastPurgeFilter!.AllowedNamePatterns);
		Assert.Equal(1, store.StateReads);
	}

	[Fact]
	public async Task Filtered_RestrictedCaller_PassesTheCallersPatterns_NotWhatTheBodySays()
	{
		NameFilteringWorkflowStore store = new() { PurgeCount = 4 };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns));

		using HttpResponseMessage response = await host.PostAsync(
			FILTERED,
			WorkflowApiPolicies.WORKFLOWS_PURGE,
			"""{"createdTimeFrom":"2026-01-01T00:00:00Z","runtimeStatus":["Completed"],"allowedNamePatterns":["*"]}""").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(4, body.RootElement.GetProperty("deletedInstanceCount").GetInt32());
		Assert.Equal(_callerPatterns, store.LastPurgeFilter!.AllowedNamePatterns);
	}

	[Fact]
	public async Task Filtered_RestrictedCaller_EmptyList_PassesAnEmptyListNotNull()
	{
		NameFilteringWorkflowStore store = new();
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer());

		using HttpResponseMessage response = await host.PostAsync(FILTERED, WorkflowApiPolicies.WORKFLOWS_PURGE, FILTER_BODY).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.NotNull(store.LastPurgeFilter!.AllowedNamePatterns);
		Assert.Empty(store.LastPurgeFilter.AllowedNamePatterns);
	}

	[Fact]
	public async Task Filtered_RestrictedCaller_OnAStoreWithoutTheMarker_IsRefused_AndNothingIsPurged()
	{
		RecordingWorkflowStore store = new() { PurgeCount = 4 };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(_callerPatterns));

		using HttpResponseMessage response = await host.PostAsync(FILTERED, WorkflowApiPolicies.WORKFLOWS_PURGE, FILTER_BODY).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Null(store.LastPurgeFilter);
	}

	[Theory]
	[InlineData("*")]
	[InlineData("Orders", "*")]
	public async Task Filtered_UnrestrictedCaller_PassesNoPatterns_EvenOnAStoreWithoutTheMarker(params string[] patterns)
	{
		RecordingWorkflowStore store = new() { PurgeCount = 2 };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(patterns));

		using HttpResponseMessage response = await host.PostAsync(FILTERED, WorkflowApiPolicies.WORKFLOWS_PURGE, FILTER_BODY).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Null(store.LastPurgeFilter!.AllowedNamePatterns);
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

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.RegularExpressions;

using GoldBull.Workflow.Api.Security;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Tests that bulk control, restart, rerun and the rerun preview act only on executions a restricted caller may see.
/// </summary>
/// <remarks>
/// The expectations come from the name restriction rules: a hidden instance has the outcome of a missing one, decided
/// before anything that depends on what the instance is (a finished status, a conflict), and the client is never called
/// for it. A bulk request reports one outcome per id and sends only for the ids the caller may see; an entity id is
/// rejected by its shape alone, whatever the name inside it. A run again and its preview name an execution, and that
/// execution is the one whose name counts.
/// </remarks>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class WorkflowNameOperationTests
{
	private static readonly string[] _controlAndCreate = [WorkflowApiPolicies.WORKFLOWS_CREATE, WorkflowApiPolicies.WORKFLOWS_CONTROL];
	private static readonly string[] _readAndControl = [WorkflowApiPolicies.WORKFLOWS_READ, WorkflowApiPolicies.WORKFLOWS_CONTROL];

	private static WorkflowSnapshot Existing(string name, WorkflowStatus status = WorkflowStatus.Running, string instanceId = "order-1", string executionId = "e-1")
		=> RunFixtures.Snapshot(status, instanceId, executionId) with { Name = name };

	private static async Task<(string InstanceId, string Outcome)[]> BulkAsync(WorkflowNameTestHost host, string verb, params string[] ids)
	{
		string json = JsonSerializer.Serialize(new { instanceIds = ids, reason = "r" });
		using HttpResponseMessage response = await host.PostAsync($"default/workflows/{verb}", WorkflowApiPolicies.WORKFLOWS_CONTROL, json).ConfigureAwait(false);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
		return [.. body.RootElement.GetProperty("results").EnumerateArray().Select(static item => (item.GetProperty("instanceId").GetString()!, item.GetProperty("outcome").ToString()))];
	}

	[Theory]
	[InlineData("terminate")]
	[InlineData("suspend")]
	[InlineData("resume")]
	public async Task Bulk_RestrictedCaller_MixedList_GivesPerIdOutcomes_AndSendsOnlyForAllowedIds(string verb)
	{
		string entityHidden = EntityInstanceId.Format("Counter", "k1");
		string entityAllowed = EntityInstanceId.Format("Orders", "k1");
		FakeWorkflowStore store = new()
		{
			SnapshotsById = new Dictionary<string, WorkflowSnapshot>
			{
				["allowed"] = Existing("Orders", instanceId: "allowed"),
				["hidden"] = Existing("Secret", instanceId: "hidden"),
				["hidden-done"] = Existing("Secret", WorkflowStatus.Completed, "hidden-done"),
				["allowed-done"] = Existing("Orders", WorkflowStatus.Completed, "allowed-done"),
			},
		};
		FakeWorkflowClient client = new() { SupportsRerun = true };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Orders"), client: client);

		(string InstanceId, string Outcome)[] results = await BulkAsync(host, verb, "allowed", "hidden", "missing", "hidden-done", "allowed-done", entityHidden, entityAllowed).ConfigureAwait(true);

		Assert.Equal(
			[("allowed", "Accepted"), ("hidden", "NotFound"), ("missing", "NotFound"), ("hidden-done", "NotFound"), ("allowed-done", "Finished"), (entityHidden, "Rejected"), (entityAllowed, "Rejected")],
			results);
		Assert.Equal([$"{verb}:allowed:r"], client.Calls);
	}

	[Fact]
	public async Task Bulk_RestrictedCaller_EmptyList_ReadsEveryIdAsMissing_AndSendsNothing()
	{
		FakeWorkflowStore store = new() { SnapshotsById = new Dictionary<string, WorkflowSnapshot> { ["a"] = Existing("Orders", instanceId: "a") } };
		FakeWorkflowClient client = new() { SupportsRerun = true };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(), client: client);

		(string InstanceId, string Outcome)[] results = await BulkAsync(host, "terminate", "a", "b").ConfigureAwait(true);

		Assert.Equal([("a", "NotFound"), ("b", "NotFound")], results);
		Assert.Empty(client.Calls);
	}

	[Fact]
	public async Task Bulk_UnrestrictedCaller_IsServedAsBefore_WithOneReadPerId()
	{
		FakeWorkflowStore store = new()
		{
			SnapshotsById = new Dictionary<string, WorkflowSnapshot>
			{
				["a"] = Existing("Secret", instanceId: "a"),
				["done"] = Existing("Secret", WorkflowStatus.Completed, "done"),
			},
		};
		FakeWorkflowClient client = new() { SupportsRerun = true };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"), client: client);

		(string InstanceId, string Outcome)[] results = await BulkAsync(host, "terminate", "a", "done", "missing").ConfigureAwait(true);

		Assert.Equal([("a", "Accepted"), ("done", "Finished"), ("missing", "NotFound")], results);
		Assert.Equal(3, store.StateReads);
	}

	[Fact]
	public async Task Restart_RestrictedCaller_AllowedFinishedInstance_IsRestarted_WithNoExtraRead()
	{
		FakeWorkflowStore store = new() { Snapshot = Existing("Orders", WorkflowStatus.Completed) };
		FakeWorkflowClient client = new() { SupportsRerun = true };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Orders"), client: client);

		using HttpResponseMessage response = await Restart(host, "order-1").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal("Orders", client.LastStart!.Value.Name);
		Assert.Equal(1, store.StateReads);
	}

	[Fact]
	public async Task Restart_RestrictedCaller_HiddenInstance_Is404NotTheConflictAnAllowedOneGets()
	{
		// Running: an allowed caller restarting it gets a 409, which a hidden instance must not give away.
		FakeWorkflowStore hiddenStore = new() { Snapshot = Existing("Secret") };
		FakeWorkflowStore missingStore = new() { Snapshot = null };
		FakeWorkflowStore allowedStore = new() { Snapshot = Existing("Orders") };
		FakeWorkflowClient hiddenClient = new() { SupportsRerun = true };
		FakeWorkflowClient missingClient = new() { SupportsRerun = true };
		FakeWorkflowClient allowedClient = new() { SupportsRerun = true };
		using WorkflowNameTestHost hiddenHost = new(hiddenStore, new FakeWorkflowNameAuthorizer("Orders"), client: hiddenClient);
		using WorkflowNameTestHost missingHost = new(missingStore, new FakeWorkflowNameAuthorizer("Orders"), client: missingClient);
		using WorkflowNameTestHost allowedHost = new(allowedStore, new FakeWorkflowNameAuthorizer("Orders"), client: allowedClient);

		using HttpResponseMessage hidden = await Restart(hiddenHost, "order-1").ConfigureAwait(true);
		using HttpResponseMessage missing = await Restart(missingHost, "order-1").ConfigureAwait(true);
		using HttpResponseMessage allowed = await Restart(allowedHost, "order-1").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Conflict, allowed.StatusCode);
		Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
		await AssertSameAnswerAsync(missing, hidden).ConfigureAwait(true);
		Assert.Empty(hiddenClient.Calls);
	}

	[Fact]
	public async Task Restart_RestrictedCaller_EmptyList_Is404_AndNothingIsStarted()
	{
		FakeWorkflowStore store = new() { Snapshot = Existing("Orders", WorkflowStatus.Completed) };
		FakeWorkflowClient client = new() { SupportsRerun = true };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(), client: client);

		using HttpResponseMessage response = await Restart(host, "order-1").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Fact]
	public async Task Restart_UnrestrictedCaller_IsServedAsBefore()
	{
		FakeWorkflowStore store = new() { Snapshot = Existing("Secret", WorkflowStatus.Completed) };
		FakeWorkflowClient client = new() { SupportsRerun = true };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"), client: client);

		using HttpResponseMessage response = await Restart(host, "order-1").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal(1, store.StateReads);
	}

	[Theory]
	[InlineData("preview")]
	[InlineData("rerun")]
	public async Task Rerun_RestrictedCaller_AllowedExecution_ReachesTheClient(string kind)
	{
		FakeWorkflowStore store = new() { Snapshot = Existing("Orders", WorkflowStatus.Completed) };
		FakeWorkflowClient client = new() { SupportsRerun = true };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Orders"), client: client);

		using HttpResponseMessage response = await Rerun(host, kind, "e-1").ConfigureAwait(true);

		Assert.Contains(client.Calls, static call => call.StartsWith("plan:", StringComparison.Ordinal) || call.StartsWith("rerun:", StringComparison.Ordinal));
		Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
	}

	[Theory]
	[InlineData("preview")]
	[InlineData("rerun")]
	public async Task Rerun_RestrictedCaller_HiddenInstance_IsAnsweredAsAMissingOne_AndNothingIsRead(string kind)
	{
		FakeWorkflowStore hiddenStore = new() { Snapshot = Existing("Secret", WorkflowStatus.Completed) };
		FakeWorkflowStore missingStore = new() { Snapshot = null };
		FakeWorkflowClient hiddenClient = new() { SupportsRerun = true };
		FakeWorkflowClient missingClient = new() { SupportsRerun = true };
		using WorkflowNameTestHost hiddenHost = new(hiddenStore, new FakeWorkflowNameAuthorizer("Orders"), client: hiddenClient);
		using WorkflowNameTestHost missingHost = new(missingStore, new FakeWorkflowNameAuthorizer("Orders"), client: missingClient);

		using HttpResponseMessage hidden = await Rerun(hiddenHost, kind, "e-1").ConfigureAwait(true);
		using HttpResponseMessage missing = await Rerun(missingHost, kind, "e-1").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
		await AssertSameAnswerAsync(missing, hidden).ConfigureAwait(true);
		Assert.Empty(hiddenClient.Calls);
		Assert.Empty(missingClient.Calls);
	}

	[Theory]
	[InlineData("preview")]
	[InlineData("rerun")]
	public async Task Rerun_RestrictedCaller_HiddenOlderExecutionOfAnAllowedInstance_Is404_AndNothingIsRead(string kind)
	{
		FakeWorkflowStore store = new()
		{
			Snapshot = Existing("Orders", WorkflowStatus.Completed, executionId: "e-2"),
			SnapshotsByExecutionId = new Dictionary<string, WorkflowSnapshot>
			{
				["e-1"] = Existing("Secret", WorkflowStatus.Completed, executionId: "e-1"),
				["e-2"] = Existing("Orders", WorkflowStatus.Completed, executionId: "e-2"),
			},
		};
		FakeWorkflowClient client = new() { SupportsRerun = true };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("Orders"), client: client);

		using HttpResponseMessage older = await Rerun(host, kind, "e-1").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, older.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Theory]
	[InlineData("preview")]
	[InlineData("rerun")]
	public async Task Rerun_RestrictedCaller_EmptyList_Is404(string kind)
	{
		FakeWorkflowStore store = new() { Snapshot = Existing("Orders", WorkflowStatus.Completed) };
		FakeWorkflowClient client = new() { SupportsRerun = true };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer(), client: client);

		using HttpResponseMessage response = await Rerun(host, kind, "e-1").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Empty(client.Calls);
	}

	[Theory]
	[InlineData("preview")]
	[InlineData("rerun")]
	public async Task Rerun_UnrestrictedCaller_IsServed_AfterOneReadOfTheNamedExecution(string kind)
	{
		FakeWorkflowStore store = new() { Snapshot = Existing("Secret", WorkflowStatus.Completed) };
		FakeWorkflowClient client = new() { SupportsRerun = true };
		using WorkflowNameTestHost host = new(store, new FakeWorkflowNameAuthorizer("*"), client: client);

		using HttpResponseMessage response = await Rerun(host, kind, "e-1").ConfigureAwait(true);

		Assert.Single(client.Calls);
		Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);

		// The one read that shows the execution is not the event relay, which no caller may run again.
		Assert.Equal(1, store.StateReads);
	}

	private static Task<HttpResponseMessage> Restart(WorkflowNameTestHost host, string instanceId)
		=> host.PostAsync($"default/workflows/{instanceId}/restart", _controlAndCreate, """{"overrideInput":true,"input":{"a":1}}""");

	private static Task<HttpResponseMessage> Rerun(WorkflowNameTestHost host, string kind, string executionId)
		=> kind == "preview"
			? host.GetAsync($"default/workflows/order-1/rerun/preview?expectedExecutionId={executionId}&sequenceNumber=3", _readAndControl)
			: host.PostAsync("default/workflows/order-1/rerun", WorkflowApiPolicies.WORKFLOWS_CONTROL, $$"""{"expectedExecutionId":"{{executionId}}","sequenceNumber":3}""");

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

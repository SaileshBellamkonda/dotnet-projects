// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Workflow.Api.Endpoints;
using GoldBull.Workflow.Api.Security;
using GoldBull.Workflow.Schedules;

using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// The workflow name rules of the route surface: no route skips them, and every route that applies them shows nothing to
/// a caller whose list of names is empty.
/// </summary>
/// <remarks>
/// <strong>Fail-closed, by test.</strong> A route is either behind the name gate, which refuses a restricted caller, or
/// declares how it handles names. A route added without either fails the first test. A route that declares it applies
/// the names needs a row in <see cref="Rows"/>, which sends it one request as a caller with an empty list and asserts that
/// nothing came back or was done, and the same request as an unrestricted caller, which does see the seeded data, so the
/// empty answer is not just an empty store. A new such route without a row fails the second test.
/// </remarks>
public sealed partial class EndpointPolicyCoverageTests
{
	private const string INSTANCE = "default/workflows/order-42";
	private const string GROUP = "operations";
	private const string TREND_QUERY = "from=2026-01-01T00:00:00Z&to=2026-01-01T01:00:00Z&bucket=00:10:00";
	private const string CLEANUP_BODY = """{"releaseOrphanedLocks":true,"removeEmptyEntities":false}""";
	private const string BULK_BODY = """{"instanceIds":["order-42"],"reason":"r"}""";

	private static readonly string[] _read = [WorkflowApiPolicies.WORKFLOWS_READ];
	private static readonly string[] _list = [WorkflowApiPolicies.WORKFLOWS_LIST, WorkflowApiPolicies.WORKFLOWS_READ];
	private static readonly string[] _control = [WorkflowApiPolicies.WORKFLOWS_CONTROL];
	private static readonly string[] _controlAndCreate = [WorkflowApiPolicies.WORKFLOWS_CREATE, WorkflowApiPolicies.WORKFLOWS_CONTROL];
	private static readonly string[] _readAndControl = [WorkflowApiPolicies.WORKFLOWS_READ, WorkflowApiPolicies.WORKFLOWS_CONTROL];

	private static readonly string[] _scheduleRead = [WorkflowApiPolicies.SCHEDULES_READ];
	private static readonly string[] _scheduleManage = [WorkflowApiPolicies.SCHEDULES_MANAGE];

	/// <summary>The kind of store a row needs, which decides which optional facet the API sees.</summary>
	private enum Kind
	{
		Plain,
		Logs,
		StepQueue,
		Approvals,
		Registry,
		Feed,
		Schedules,
		Connectors,
	}

	/// <summary>What a request did, for the effect of a row to read.</summary>
	private sealed record Probe(HttpStatusCode Status, FakeWorkflowStore Store, FakeWorkflowClient Client, string Body);

	/// <summary>One route that applies the names, how to call it and how to count what the caller got or did.</summary>
	/// <param name="Name">The endpoint name.</param>
	/// <param name="Kind">The store the route needs.</param>
	/// <param name="Method">The HTTP method.</param>
	/// <param name="Route">The route; <c>{approvalId}</c> is the seeded approval.</param>
	/// <param name="Scopes">The scopes the caller holds.</param>
	/// <param name="Body">The JSON body, or <see langword="null"/> for none.</param>
	/// <param name="Effect">How much the caller got or did: zero is nothing, and a caller who sees the seed gets more.</param>
	/// <param name="Unrestricted">The status an unrestricted caller must get, so that the seed is proved visible by a success and not by an error.</param>
	private sealed record Row(string Name, Kind Kind, HttpMethod Method, string Route, IReadOnlyList<string> Scopes, string? Body, Func<Probe, int> Effect, HttpStatusCode Unrestricted);

	private static int Served(Probe probe) => probe.Status is HttpStatusCode.NotFound or HttpStatusCode.Forbidden ? 0 : 1;

	private static int Calls(Probe probe) => probe.Client.Calls.Count;

	private static FakeScheduleWorkflowStore Schedules(Probe probe) => (FakeScheduleWorkflowStore)probe.Store;

	// The seeded schedule is paused and at revision 1, so each write raises the revision and a resume has work to do.
	private static int Changes(Probe probe) => (int)(Schedules(probe).Schedules["nightly"].Revision - 1);

	private static int Patterns(IReadOnlyList<string>? patterns) => patterns is null ? 1 : patterns.Count;

	private static int JsonLength(Probe probe)
		=> probe.Status == HttpStatusCode.OK ? JsonDocument.Parse(probe.Body).RootElement.GetArrayLength() : 0;

	private static Row Get(string name, string route, IReadOnlyList<string> scopes, Func<Probe, int>? effect = null, Kind kind = Kind.Plain)
		=> new(name, kind, HttpMethod.Get, route, scopes, null, effect ?? Served, HttpStatusCode.OK);

	private static Row Post(string name, string route, IReadOnlyList<string> scopes, HttpStatusCode unrestricted, string body, Func<Probe, int>? effect = null, Kind kind = Kind.Plain)
		=> new(name, kind, HttpMethod.Post, route, scopes, body, effect ?? Calls, unrestricted);

	private static readonly Row[] _rows =
	[
		// Handed to the store as a list of names, which the store applies.
		Get("ListWorkflows", "default/workflows", [WorkflowApiPolicies.WORKFLOWS_LIST], static probe => Patterns(probe.Store.LastQuery?.AllowedNamePatterns)),
		Get("CountWorkflows", "default/workflows/counts", [WorkflowApiPolicies.WORKFLOWS_LIST], static probe => Patterns(probe.Store.LastCountQuery?.AllowedNamePatterns)),
		Get("GetWorkflowTrend", $"default/workflows/counts/trend?{TREND_QUERY}", [WorkflowApiPolicies.WORKFLOWS_LIST], static probe => Patterns(probe.Store.LastTrendQuery?.AllowedNamePatterns)),
		Get("ListEntities", "default/entities", [WorkflowApiPolicies.ENTITIES_READ], static probe => Patterns(probe.Store.LastEntityQuery?.AllowedNamePatterns)),
		Post("ListEntitiesForCleanup", "default/entities/cleanup", [WorkflowApiPolicies.ENTITIES_CLEAN], HttpStatusCode.OK, CLEANUP_BODY, static probe => Patterns(probe.Store.LastCleanupRequest?.AllowedNamePatterns)),
		Post("ApplyEntityCleanup", "default/entities/cleanup/apply", [WorkflowApiPolicies.ENTITIES_CLEAN], HttpStatusCode.OK, """{"instanceIds":["@Counter@k1"]}""", static probe => Patterns(probe.Store.LastApplyEntityCleanupRequest?.AllowedNamePatterns)),
		Post("PurgeWorkflows", "default/workflows/purge", [WorkflowApiPolicies.WORKFLOWS_PURGE], HttpStatusCode.OK, """{"createdTimeFrom":"2026-01-01T00:00:00Z","runtimeStatus":["Completed"]}""", static probe => Patterns(probe.Store.LastPurgeFilter?.AllowedNamePatterns)),
		Get("ListApprovals", "default/approvals", [WorkflowApiPolicies.APPROVALS_READ], static probe => Patterns(((FakeApprovalWorkflowStore)probe.Store).LastApprovalQuery?.AllowedNamePatterns), Kind.Approvals),

		// Answered from the name alone, or a read of the one instance, which a caller who may not see it gets as missing.
		Get("ListWorkflowRuns", "default/runs?name=Order", _list, static probe => probe.Store.LastRecentRunsRead is null ? 0 : 1),
		Get("GetWorkflow", INSTANCE, _read),
		Get("ListWorkflowExecutions", $"{INSTANCE}/executions", _read),
		Get("GetWorkflowHistory", $"{INSTANCE}/executions/e-1/history", _read),
		Get("GetWorkflowHistoryEvent", $"{INSTANCE}/executions/e-1/history/0", _read),
		Get("ListChildWorkflows", $"{INSTANCE}/children", _list),
		Get("GetWorkflowPending", $"{INSTANCE}/pending", _read, kind: Kind.StepQueue),
		Get("GetWorkflowPendingSteps", $"{INSTANCE}/pending/steps", _read, kind: Kind.StepQueue),
		Get("GetWorkflowLogs", $"{INSTANCE}/executions/e-1/logs", [WorkflowApiPolicies.LOGS_READ], kind: Kind.Logs),
		Get("GetEntity", "default/entities/Counter/k1", [WorkflowApiPolicies.ENTITIES_READ]),
		Get("GetEntityBacklog", "default/entities/Counter/backlog/k1", [WorkflowApiPolicies.ENTITIES_READ]),
		Get("GetApproval", "default/approvals/{approvalId}", [WorkflowApiPolicies.APPROVALS_READ], kind: Kind.Approvals),
		Get("PreviewRerunWorkflow", $"{INSTANCE}/rerun/preview?expectedExecutionId=e-1&sequenceNumber=2", _readAndControl, static probe => probe.Client.Calls.Count),
		Get("WatchWorkflowEvents", $"{INSTANCE}/events", _read, kind: Kind.Feed),

		// Carried out through the client, which a caller who may not see the instance never reaches; the single purge hands the names to the store.
		Post("StartWorkflow", "default/workflows", [WorkflowApiPolicies.WORKFLOWS_CREATE], HttpStatusCode.Created, """{"name":"Order"}"""),
		Post("TerminateWorkflow", $"{INSTANCE}/terminate", _control, HttpStatusCode.Accepted, """{"reason":"why"}"""),
		Post("RewindWorkflow", $"{INSTANCE}/rewind", _control, HttpStatusCode.Accepted, """{"reason":"why"}"""),
		Post("SuspendWorkflow", $"{INSTANCE}/suspend", _control, HttpStatusCode.Accepted, """{"reason":"why"}"""),
		Post("ResumeWorkflow", $"{INSTANCE}/resume", _control, HttpStatusCode.Accepted, """{"reason":"why"}"""),
		Post("RaiseWorkflowEvent", $"{INSTANCE}/raiseEvent/go", [WorkflowApiPolicies.WORKFLOWS_RAISE_EVENT], HttpStatusCode.Accepted, """{"a":1}"""),
		Post("RestartWorkflow", $"{INSTANCE}/restart", _controlAndCreate, HttpStatusCode.Created, """{"overrideInput":true,"input":{"a":1}}"""),
		Post("RerunWorkflow", $"{INSTANCE}/rerun", _control, HttpStatusCode.Accepted, """{"expectedExecutionId":"e-1","sequenceNumber":2}"""),
		Post("TerminateWorkflows", "default/workflows/terminate", _control, HttpStatusCode.OK, BULK_BODY),
		Post("SuspendWorkflows", "default/workflows/suspend", _control, HttpStatusCode.OK, BULK_BODY),
		Post("ResumeWorkflows", "default/workflows/resume", _control, HttpStatusCode.OK, BULK_BODY),
		Post("SignalEntity", "default/entities/Counter/signal/k1", [WorkflowApiPolicies.ENTITIES_SIGNAL], HttpStatusCode.Accepted, """{"operation":"add"}"""),
		Post("ForceReleaseEntityLock", "default/entities/Counter/forceReleaseLock/k1", [WorkflowApiPolicies.ENTITIES_CONTROL], HttpStatusCode.Accepted, "{}"),
		new("PurgeWorkflow", Kind.Plain, HttpMethod.Delete, INSTANCE, [WorkflowApiPolicies.WORKFLOWS_PURGE], null, static probe => Patterns(probe.Store.LastPurgeFilter?.AllowedNamePatterns), HttpStatusCode.OK),
		Post("DecideApproval", "default/approvals/{approvalId}/decision", [WorkflowApiPolicies.APPROVALS_DECIDE], HttpStatusCode.Accepted, """{"decision":"Approve"}""", static probe => ((FakeApprovalWorkflowStore)probe.Store).Resolutions.Count, Kind.Approvals),

		// The registry lists only what the names allow.
		Get("ListWorkers", "default/workers", [WorkflowApiPolicies.WORKERS_READ], JsonLengthOfWorkers, Kind.Registry),
		Get("ListDefinitions", "default/definitions", [WorkflowApiPolicies.WORKFLOWS_CREATE], JsonLength, Kind.Registry),

		// A schedule is judged by the workflow name stored with it: the list by the store, one schedule by the route.
		Get("ListSchedules", "default/schedules", _scheduleRead, static probe => Patterns(Schedules(probe).LastScheduleQuery?.AllowedNamePatterns), Kind.Schedules),
		Get("GetSchedule", "default/schedules/nightly", _scheduleRead, kind: Kind.Schedules),
		Get("PreviewSchedule", "default/schedules/nightly/preview?count=3", _scheduleRead, kind: Kind.Schedules),
		Post("CreateSchedule", "default/schedules", _scheduleManage, HttpStatusCode.Created, """{"id":"hourly","workflowName":"Order","cron":"0 * * * *"}""", static probe => Schedules(probe).Schedules.Count - 1, Kind.Schedules),
		new("UpdateSchedule", Kind.Schedules, HttpMethod.Put, "default/schedules/nightly", _scheduleManage, """{"revision":1,"definition":{"id":"nightly","workflowName":"Order","interval":"00:05:00"}}""", Changes, HttpStatusCode.OK),
		new("DeleteSchedule", Kind.Schedules, HttpMethod.Delete, "default/schedules/nightly", _scheduleManage, null, static probe => 1 - Schedules(probe).Schedules.Count, HttpStatusCode.NoContent),
		Post("PauseSchedule", "default/schedules/nightly/pause", _scheduleManage, HttpStatusCode.OK, "{}", Changes, Kind.Schedules),
		Post("ResumeSchedule", "default/schedules/nightly/resume", _scheduleManage, HttpStatusCode.OK, "{}", Changes, Kind.Schedules),
		Post("TriggerSchedule", "default/schedules/nightly/trigger", _scheduleManage, HttpStatusCode.OK, "{}", static probe => Schedules(probe).Started.Count, Kind.Schedules),
		Post("BackfillSchedule", "default/schedules/nightly/backfill", _scheduleManage, HttpStatusCode.OK, """{"from":"2020-01-01T00:00:00Z","to":"2020-01-02T00:00:00Z"}""", static probe => Schedules(probe).Started.Count, Kind.Schedules),

		// A connector is judged by every step name its operations run as, so an empty list sees and changes none.
		Get("ListConnectors", "default/connectors", [WorkflowApiPolicies.CONNECTORS_READ], JsonLength, Kind.Connectors),
		Get("GetConnector", "default/connectors/crm/versions/1", [WorkflowApiPolicies.CONNECTORS_READ], kind: Kind.Connectors),
		Post("ValidateConnector", "default/connectors/validate", [WorkflowApiPolicies.CONNECTORS_PUBLISH], HttpStatusCode.OK, ConnectorTestHost.Document(), Served, Kind.Connectors),
		Post("PublishConnector", "default/connectors/crm", [WorkflowApiPolicies.CONNECTORS_PUBLISH], HttpStatusCode.Created, ConnectorTestHost.Document(version: 2), static probe => ((ConnectorRowStore)probe.Store).Writes, Kind.Connectors),
		Post("RetireConnector", "default/connectors/crm/versions/1/retire", [WorkflowApiPolicies.CONNECTORS_PUBLISH], HttpStatusCode.OK, "{}", static probe => ((ConnectorRowStore)probe.Store).Writes, Kind.Connectors),
		Post("BlockConnector", "default/connectors/crm/versions/1/block", [WorkflowApiPolicies.CONNECTORS_PUBLISH], HttpStatusCode.OK, "{}", static probe => ((ConnectorRowStore)probe.Store).Writes, Kind.Connectors),
		Post("TestConnector", "default/connectors/crm/versions/1/operations/get/test", [WorkflowApiPolicies.CONNECTORS_PUBLISH, WorkflowApiPolicies.WORKFLOWS_CREATE], HttpStatusCode.Created, """{"connection":"crm"}""", kind: Kind.Connectors),
	];

	/// <summary>Counts the definitions the workers listed carry, so that a worker kept but emptied of names counts for nothing.</summary>
	private static int JsonLengthOfWorkers(Probe probe)
		=> probe.Status != HttpStatusCode.OK
			? 0
			: JsonDocument.Parse(probe.Body).RootElement.EnumerateArray().Sum(static worker => worker.GetProperty("definitions").GetArrayLength());

	/// <summary>The names of the rows, so that each is one test case.</summary>
	public static TheoryData<string> RowNames => [.. _rows.Select(static row => row.Name)];

	private static FakeWorkflowStore NewStore(Kind kind, bool finished, out string approvalId)
	{
		approvalId = string.Empty;
		WorkflowSnapshot order = RunFixtures.Snapshot(finished ? WorkflowStatus.Completed : WorkflowStatus.Running);
		FakeWorkflowStore store;
		switch (kind)
		{
			case Kind.Logs:
				store = new FakeLogWorkflowStore { Logs = RunFixtures.Logs() };
				break;
			case Kind.StepQueue:
				store = new FakeStepQueueWorkflowStore();
				break;
			case Kind.Approvals:
				NameFilteringApprovalWorkflowStore approvals = new();
				approvalId = approvals.Open(GROUP);
				store = approvals;
				break;
			case Kind.Registry:
				store = new FakeWorkerRegistryWorkflowStore
				{
					Workers = [FakeWorkerRegistryWorkflowStore.Worker("w-1", definitions: [new WorkflowDefinitionDescriptor { Kind = WorkflowDefinitionKind.Workflow, Name = "Order" }])],
				};
				break;
			case Kind.Connectors:
				store = new ConnectorRowStore();
				break;
			case Kind.Feed:
				store = new FakeChangeFeedWorkflowStore();
				break;
			case Kind.Schedules:
				NameFilteringScheduleWorkflowStore schedules = new();
				_ = schedules.Seed("nightly", paused: true);
				store = schedules;
				break;
			default:
				store = new NameFilteringWorkflowStore();
				break;
		}

		store.Snapshot = order;
		store.SnapshotsByExecutionId = new Dictionary<string, WorkflowSnapshot> { ["e-1"] = order };
		store.Executions = [order];
		store.History = RunFixtures.History(ending: null);
		store.Entity = new WorkflowEntityMetadata
		{
			InstanceId = EntityInstanceId.Format("Counter", "k1"),
			LastModifiedTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
			State = "1",
			LockedBy = "holder",
		};
		store.EmptyEntities = [EntityInstanceId.Format("Counter", "k1")];
		store.PurgeCount = 1;

		return store;
	}

	private static async Task<Probe> RunAsync(Row row, FakeWorkflowNameAuthorizer authorizer)
	{
		// A restart and a purge need an instance that has finished.
		FakeWorkflowStore store = NewStore(row.Kind, row.Name is "RestartWorkflow" or "PurgeWorkflow", out string approvalId);
		FakeWorkflowClient client = new() { SupportsRerun = true, PlanHistory = RunFixtures.History(WorkflowStatus.Completed) };
		using WorkflowNameTestHost host = new(store, authorizer, row.Kind == Kind.Approvals ? [GROUP] : null, client);

		using HttpResponseMessage response = await host.SendAsync(row.Method, row.Route.Replace("{approvalId}", approvalId, StringComparison.Ordinal), row.Scopes, body: row.Body).ConfigureAwait(false);
		string body = row.Name == "WatchWorkflowEvents" ? string.Empty : await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

		return new Probe(response.StatusCode, store, client, body);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EveryRoute_IsBehindTheNameGate_OrDeclaresHowItHandlesNames()
	{
		using WorkflowApiFactory factory = new(UnsecuredSettingsWithEveryPlane());

		List<RouteEndpoint> endpoints = [.. factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
			.OfType<RouteEndpoint>()
			.Where(static endpoint => endpoint.RoutePattern.RawText?.TrimStart('/').StartsWith("v1/api", StringComparison.Ordinal) == true
				|| endpoint.RoutePattern.RawText?.Contains("openapi", StringComparison.OrdinalIgnoreCase) == true)];
		Assert.Contains(endpoints, static endpoint => endpoint.RoutePattern.RawText!.Contains("/store/", StringComparison.Ordinal));
		Assert.Contains(endpoints, static endpoint => endpoint.RoutePattern.RawText!.Contains("/admin/", StringComparison.Ordinal));
		Assert.Contains(endpoints, static endpoint => endpoint.RoutePattern.RawText!.Contains("/approvals", StringComparison.Ordinal));
		Assert.Contains(endpoints, static endpoint => endpoint.RoutePattern.RawText!.Contains("openapi", StringComparison.OrdinalIgnoreCase));

		List<string> undeclared = [.. endpoints
			.Where(static endpoint => endpoint.Metadata.GetMetadata<WorkflowNameTreatmentMetadata>() is null && endpoint.Metadata.GetMetadata<WorkflowNameGateMarker>() is null)
			.Select(static endpoint => $"{string.Join(",", endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])} {endpoint.RoutePattern.RawText}")];

		Assert.True(undeclared.Count == 0, $"Routes behind neither the name gate nor a declared name treatment:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", undeclared)}");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EveryRouteThatAppliesTheNames_HasARowInTheEmptyListProof()
	{
		using WorkflowApiFactory factory = new(UnsecuredSettingsWithEveryPlane());

		List<RouteEndpoint> enforcing = [.. ApiEndpoints(factory)
			// A webhook has no caller with names: its configuration names the only workflow it can reach.
			.Where(static endpoint => endpoint.Metadata.GetMetadata<WorkflowNameTreatmentMetadata>()?.Treatment == WorkflowNameTreatment.EnforcedByHandler
				&& endpoint.Metadata.GetMetadata<WebhookEndpointMarker>() is null)];
		List<string> names = [.. enforcing.Select(static endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName ?? $"(unnamed) {endpoint.RoutePattern.RawText}")];
		string[] rowNames = [.. _rows.Select(static row => row.Name)];

		Assert.NotEmpty(enforcing);
		Assert.Equal(rowNames.Length, rowNames.Distinct(StringComparer.Ordinal).Count());
		string[] missing = [.. names.Except(rowNames, StringComparer.Ordinal)];
		string[] stale = [.. rowNames.Except(names, StringComparer.Ordinal)];
		Assert.True(missing.Length == 0, $"Routes that apply the names but have no row in the empty-list proof:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", missing)}");
		Assert.True(stale.Length == 0, $"Rows of the empty-list proof for routes that do not apply the names:{Environment.NewLine}  {string.Join($"{Environment.NewLine}  ", stale)}");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartWithAnEntityShapedId_IsRefusedToACallerWhoMaySeeNoEntityName_AndServedToAnUnrestrictedOne()
	{
		const string body = """{"name":"Order","instanceId":"@Counter@k1"}""";
		Row row = Post("StartWorkflowAtAnEntityAddress", "default/workflows", [WorkflowApiPolicies.WORKFLOWS_CREATE], HttpStatusCode.Created, body);

		Probe unrestricted = await RunAsync(row, new FakeWorkflowNameAuthorizer("*")).ConfigureAwait(true);
		Probe empty = await RunAsync(row, new FakeWorkflowNameAuthorizer()).ConfigureAwait(true);
		Probe nameOnly = await RunAsync(row, new FakeWorkflowNameAuthorizer("Order")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, unrestricted.Status);
		Assert.Equal(HttpStatusCode.Forbidden, empty.Status);
		Assert.Empty(empty.Client.Calls);
		// The workflow name is allowed, the entity name is not: the address is the entity's, so the start is refused.
		Assert.Equal(HttpStatusCode.Forbidden, nameOnly.Status);
		Assert.Empty(nameOnly.Client.Calls);
	}

	[Theory]
	[MemberData(nameof(RowNames))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RouteThatAppliesTheNames_GivesACallerWithAnEmptyList_Nothing(string name)
	{
		Row row = _rows.Single(candidate => candidate.Name == name);

		Probe unrestricted = await RunAsync(row, new FakeWorkflowNameAuthorizer("*")).ConfigureAwait(true);
		Probe empty = await RunAsync(row, new FakeWorkflowNameAuthorizer()).ConfigureAwait(true);

		// The seed is there for a caller who may see it, so an empty answer is not an empty store.
		Assert.True(unrestricted.Status == row.Unrestricted, $"{name}: the unrestricted caller got {(int)unrestricted.Status} where {(int)row.Unrestricted} was declared, so the seed was not proved visible by a success.");
		Assert.True(row.Effect(unrestricted) > 0, $"{name}: the unrestricted caller saw nothing ({unrestricted.Status}), so the proof proves nothing.");
		Assert.True(row.Effect(empty) == 0, $"{name}: a caller with an empty list of names got a result or caused an effect ({empty.Status}).");
	}
}

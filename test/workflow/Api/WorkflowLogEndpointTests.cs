// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Contracts;
using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

using Refit;

using WorkflowLogEntryResponse = GoldBull.Workflow.Api.Client.WorkflowLogEntryResponse;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the log read: what the step and level filters ask the store for, reading on from a cursor, and what a store
/// that keeps no logs answers.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowLogEndpointTests
{
	private const string ROUTE = "/v1/api/default/workflows/inst-1/executions/e-1/logs";
	private const string ISSUER = "https://issuer.test";
	private const string AUDIENCE = "workflow-api-tests";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Logs_FilteredByStepAndLevel_ReturnsOnlyThose()
	{
		FakeLogWorkflowStore store = new()
		{
			Logs =
			[
				Entry(1, "workflow", WorkflowLogLevel.Error),
				Entry(2, "charging", WorkflowLogLevel.Information, taskId: 4),
				Entry(3, "declined", WorkflowLogLevel.Error, taskId: 4),
			],
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		ApiResponse<IReadOnlyList<WorkflowLogEntryResponse>> response = await api
			.GetWorkflowLogsAsync("default", "inst-1", "e-1", taskId: 4, level: "warning", cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		WorkflowLogEntryResponse entry = Assert.Single(response.Content!);
		Assert.Equal("declined", entry.Message);
		Assert.Equal("Error", entry.Level);
		Assert.Equal(4, entry.TaskId);
		Assert.Equal("Charge", entry.StepName);
		Assert.Equal(3, entry.SequenceNumber);
		Assert.Equal("inst-1", store.LastLogQuery!.InstanceId);
		Assert.Equal("e-1", store.LastLogQuery.ExecutionId);
		Assert.Equal(WorkflowLogLevel.Warning, store.LastLogQuery.MinimumLevel);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Logs_ReadAPageAtATime_ContinueFromTheCursor()
	{
		// The execution exists, so a page past the last entry is empty rather than not found.
		FakeLogWorkflowStore store = new()
		{
			Logs = [Entry(1, "one"), Entry(2, "two"), Entry(3, "three")],
			Snapshot = new WorkflowSnapshot
			{
				Instance = new WorkflowInstanceId { InstanceId = "inst-1", ExecutionId = "e-1" },
				Name = "Order",
				Version = "1.0",
				Status = WorkflowStatus.Running,
				CreatedTime = DateTime.UtcNow,
				LastUpdatedTime = DateTime.UtcNow,
			},
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		ApiResponse<IReadOnlyList<WorkflowLogEntryResponse>> first = await api
			.GetWorkflowLogsAsync("default", "inst-1", "e-1", pageSize: 2, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Equal(["one", "two"], first.Content!.Select(static entry => entry.Message));
		Assert.True(first.Headers!.TryGetValues("X-Next-Sequence", out IEnumerable<string>? next));
		Assert.Equal("2", Assert.Single(next!));

		ApiResponse<IReadOnlyList<WorkflowLogEntryResponse>> second = await api
			.GetWorkflowLogsAsync("default", "inst-1", "e-1", afterSequence: 2, pageSize: 2, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// A page shorter than asked for still says where to continue: the store may have lowered the page size.
		Assert.Equal("three", Assert.Single(second.Content!).Message);
		Assert.Equal("3", Assert.Single(second.Headers!.GetValues("X-Next-Sequence")));
		Assert.Equal(2, store.LastLogQuery!.AfterSequence);

		ApiResponse<IReadOnlyList<WorkflowLogEntryResponse>> third = await api
			.GetWorkflowLogsAsync("default", "inst-1", "e-1", afterSequence: 3, pageSize: 2, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.Empty(third.Content!);
		Assert.False(third.Headers!.Contains("X-Next-Sequence"));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Logs_OfAStoreThatKeepsNone_Are501(bool declaresTheFacet)
	{
		// A store without the facet, and a proxy that has it but fronts one without.
		FakeWorkflowStore store = declaresTheFacet ? new FakeLogWorkflowStore { Logs = null } : new FakeWorkflowStore();

		Assert.Equal(HttpStatusCode.NotImplemented, await StatusOfAsync(store, ROUTE).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(ROUTE, HttpStatusCode.NotFound)]
	[InlineData("/v1/api/nowhere/workflows/inst-1/executions/e-1/logs", HttpStatusCode.NotFound)]
	[InlineData(ROUTE + "?level=loud", HttpStatusCode.BadRequest)]
	[InlineData(ROUTE + "?level=42", HttpStatusCode.BadRequest)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Logs_ForAnUnknownExecutionHubOrLevel_AreRefused(string path, HttpStatusCode expected)
		=> Assert.Equal(expected, await StatusOfAsync(new FakeLogWorkflowStore(), path).ConfigureAwait(true));

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Entrypoint_ReportsWhetherLogsAreKept(bool declaresTheFacet)
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(declaresTheFacet ? new FakeLogWorkflowStore() : new FakeWorkflowStore());
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		using JsonDocument document = JsonDocument.Parse(
			await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

		Assert.Equal(declaresTheFacet, document.RootElement.GetProperty("features").GetProperty(WorkflowApiFeatures.WORKFLOW_LOGS).GetBoolean());

		// The client's copy is what a UI looks the flag up by.
		Assert.Equal(WorkflowApiFeatures.WORKFLOW_LOGS, WorkflowApiFeatureNames.WORKFLOW_LOGS);
	}

	[Theory]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_READ, HttpStatusCode.Forbidden)]
	[InlineData(WorkflowApiPolicies.LOGS_READ, HttpStatusCode.OK)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Logs_NeedTheirOwnScope_AndTheEntrypointSaysWhetherTheCallerHasIt(string scope, HttpStatusCode expected)
	{
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndLocalJwtSigningKey(
			new FakeLogWorkflowStore { Logs = [Entry(1, "one")] }, signingKey, ISSUER, AUDIENCE);
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
			"Bearer", JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, [WorkflowApiPolicies.DISCOVERY_READ, scope]));

		using HttpResponseMessage logs = await http.GetAsync(new Uri(ROUTE, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage entrypoint = await http.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, logs.StatusCode);
		Assert.Equal(HttpStatusCode.OK, entrypoint.StatusCode);
		using JsonDocument document = JsonDocument.Parse(
			await entrypoint.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(
			expected == HttpStatusCode.OK,
			document.RootElement.GetProperty("authorized").GetProperty(WorkflowApiPolicyNames.LOGS_READ).GetBoolean());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StorePlane_Append_ReachesTheStore_WithItsEntriesAndLimits()
	{
		FakeLogWorkflowStore store = new();

		HttpStatusCode status = await AppendAsync(store, Append(maxEntryBytes: 100, maxEntriesPerExecution: 50)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, status);
		Assert.Equal("e-1", store.LastAppend!.ExecutionId);
		Assert.Equal(100, store.LastAppend.MaxEntryBytes);
		Assert.Equal(50, store.LastAppend.MaxEntriesPerExecution);
		WorkflowLogEntry entry = Assert.Single(store.LastAppend.Entries);
		Assert.Equal("charging", entry.Message);
		Assert.Equal(4, entry.TaskId);
		Assert.Equal(WorkflowLogLevel.Warning, entry.Level);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StorePlane_Append_AskingForMoreThanTheCaps_IsCutToThemNotRefused()
	{
		FakeLogWorkflowStore store = new();

		HttpStatusCode status = await AppendAsync(store, Append(maxEntryBytes: (32 * 1024) + 1, maxEntriesPerExecution: int.MaxValue)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NoContent, status);
		Assert.Equal(32 * 1024, store.LastAppend!.MaxEntryBytes);
		Assert.Equal(10_000, store.LastAppend.MaxEntriesPerExecution);
		Assert.Single(store.LastAppend.Entries);
	}

	[Theory]
	[InlineData(true, 0, HttpStatusCode.BadRequest)]
	[InlineData(false, 100, HttpStatusCode.NotImplemented)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StorePlane_Append_WithoutLimitsOrAStoreThatKeepsLogs_IsRefused(bool declaresTheFacet, int maxEntryBytes, HttpStatusCode expected)
	{
		FakeWorkflowStore store = declaresTheFacet ? new FakeLogWorkflowStore() : new FakeWorkflowStore();

		Assert.Equal(expected, await AppendAsync(store, Append(maxEntryBytes)).ConfigureAwait(true));
	}

	/// <summary>Posts an append to a host that maps the store plane.</summary>
	private static async Task<HttpStatusCode> AppendAsync(FakeWorkflowStore store, WorkflowLogAppendRequest request)
	{
		Dictionary<string, string?> settings = WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableStore"] = "true";
		using WorkflowApiFactory factory = new(settings);
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.PostAsJsonAsync(
			new Uri("/v1/api/default/store/logs", UriKind.Relative), request, TestContext.Current.CancellationToken).ConfigureAwait(false);
		return response.StatusCode;
	}

	private static WorkflowLogAppendRequest Append(int maxEntryBytes, int maxEntriesPerExecution = WorkflowLogLimits.DEFAULT_MAX_ENTRIES_PER_EXECUTION) => new()
	{
		InstanceId = "inst-1",
		ExecutionId = "e-1",
		Entries = [Entry(0, "charging", WorkflowLogLevel.Warning, taskId: 4)],
		MaxEntryBytes = maxEntryBytes,
		MaxEntriesPerExecution = maxEntriesPerExecution,
	};

	/// <summary>Reads a path and returns only its status.</summary>
	private static async Task<HttpStatusCode> StatusOfAsync(FakeWorkflowStore store, string path)
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage response = await http.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(false);
		return response.StatusCode;
	}

	private static WorkflowLogEntry Entry(long sequenceNumber, string message, WorkflowLogLevel level = WorkflowLogLevel.Information, int? taskId = null) => new()
	{
		SequenceNumber = sequenceNumber,
		Timestamp = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
		Level = level,
		Category = "Payments",
		Message = message,
		TaskId = taskId,
		StepName = taskId is null ? null : "Charge",
	};
}

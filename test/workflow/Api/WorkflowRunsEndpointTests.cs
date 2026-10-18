// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.Workflow.Api.Contracts;
using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.IdentityModel.Tokens;

using Refit;

using WorkflowRunResponse = GoldBull.Workflow.Api.Client.WorkflowRunResponse;
using WorkflowRunsResponse = GoldBull.Workflow.Api.Client.WorkflowRunsResponse;
using WorkflowRunStepResponse = GoldBull.Workflow.Api.Client.WorkflowRunStepResponse;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the recent runs of a workflow: the steps each asked for and how each name's latest call stands, how many runs
/// and events are read, and who may read them.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowRunsEndpointTests
{
	private const string ISSUER = "https://issuer.test/";
	private const string AUDIENCE = "workflow-api-tests";
	private const string ROUTE = "/v1/api/default/runs";

	[Fact]
	public async Task Runs_ListEachStepNameOnce_WithHowItsLatestCallStands()
	{
		FakeWorkflowStore store = new()
		{
			RecentRuns = [Run("newer", WorkflowStatus.Running), Run("older", WorkflowStatus.Failed)],
			HistoriesById = new Dictionary<string, IReadOnlyList<WorkflowHistoryEnvelope>>(StringComparer.Ordinal)
			{
				["newer"] = History(Scheduled(0, "Reserve"), Scheduled(1, "Charge"), Completed(0), Failed(1), Scheduled(2, "Charge")),
				["older"] = History(Scheduled(0, "Charge"), Failed(0)),
			},
		};
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		ApiResponse<WorkflowRunsResponse> response = await api
			.ListWorkflowRunsAsync("default", "Order", cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);
		Assert.Equal("Order", response.Content!.Name);
		Assert.Equal(["newer", "older"], response.Content.Runs.Select(static run => run.InstanceId));
		WorkflowRunResponse newer = response.Content.Runs[0];
		Assert.Equal("e-newer", newer.ExecutionId);
		Assert.Equal("Running", newer.Status);
		Assert.False(newer.IsTruncated);
		WorkflowRunStepResponse[] steps =
		[
			new() { Name = "Reserve", State = "Completed" },
			new() { Name = "Charge", State = "Scheduled" },
		];
		Assert.Equal(steps, newer.Steps);
		Assert.Equal([new WorkflowRunStepResponse { Name = "Charge", State = "Failed" }], response.Content.Runs[1].Steps);
	}

	[Theory]
	[InlineData("", 25)]
	[InlineData("&limit=0", 25)]
	[InlineData("&limit=3", 3)]
	[InlineData("&limit=1000", 100)]
	public async Task Runs_AreAskedForByNameAndAClampedLimit(string limit, int expected)
	{
		FakeWorkflowStore store = new();

		using HttpResponseMessage response = await GetAsync(store, $"{ROUTE}?name=Order{limit}").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(("Order", expected), store.LastRecentRunsRead);
	}

	[Theory]
	[InlineData("", false, 1)]
	[InlineData("&includeHidden=false", false, 1)]
	[InlineData("&includeHidden=true", true, 2)]
	public async Task Runs_LeaveHiddenInstancesOutUnlessAskedFor(string parameter, bool included, int returned)
	{
		FakeWorkflowStore store = new()
		{
			RecentRuns = [Run("visible", WorkflowStatus.Completed), Run("hidden", WorkflowStatus.Completed) with { IsHidden = true }],
		};

		using HttpResponseMessage response = await GetAsync(store, $"{ROUTE}?name=Order{parameter}").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(included, store.LastRecentRunsIncludeHidden);
		using JsonDocument document = JsonDocument.Parse(
			await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(returned, document.RootElement.GetProperty("runs").GetArrayLength());
	}

	[Theory]
	[InlineData(ROUTE)]
	[InlineData(ROUTE + "?name=%20")]
	public async Task Runs_WithoutAName_Are400_AndNeverReachTheStore(string path)
	{
		FakeWorkflowStore store = new();

		using HttpResponseMessage response = await GetAsync(store, path).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Null(store.LastRecentRunsRead);
	}

	[Fact]
	public async Task ALongHistory_IsReadFromItsStart_AndSaysItWasCut()
	{
		// A thousand events are read; the step asked for after them is not seen.
		FakeWorkflowStore store = new()
		{
			RecentRuns = [Run("long", WorkflowStatus.Running)],
			History = History([Scheduled(0, "First"), .. Enumerable.Repeat("{\"eventType\":\"TurnStarted\",\"eventId\":-1}", 999), Scheduled(1, "Late")]),
		};

		using HttpResponseMessage response = await GetAsync(store, ROUTE + "?name=Order").ConfigureAwait(true);

		using JsonDocument document = JsonDocument.Parse(
			await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		JsonElement run = Assert.Single(document.RootElement.GetProperty("runs").EnumerateArray());
		Assert.True(run.GetProperty("isTruncated").GetBoolean());
		Assert.Equal("First", Assert.Single(run.GetProperty("steps").EnumerateArray()).GetProperty("name").GetString());
	}

	[Fact]
	public async Task AStoreWithoutTheFacet_Is501_AndReportsNoRuns()
	{
		IWorkflowStore store = DispatchProxy.Create<IWorkflowStore, ForwardingStore>();
		((ForwardingStore)(object)store).Target = new FakeWorkflowStore();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
			services => services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store)));
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage runs = await http.GetAsync(new Uri(ROUTE + "?name=Order", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage entrypoint = await http.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, runs.StatusCode);
		Assert.False(await ReadFeatureAsync(entrypoint).ConfigureAwait(true));
	}

	[Fact]
	public async Task AStoreWithTheFacet_ReportsRuns()
	{
		using HttpResponseMessage entrypoint = await GetAsync(new FakeWorkflowStore(), "/v1/api/default").ConfigureAwait(true);

		Assert.True(await ReadFeatureAsync(entrypoint).ConfigureAwait(true));

		// The client's copy is what a UI looks the flag up by.
		Assert.Equal(WorkflowApiFeatures.WORKFLOW_RUNS, WorkflowApiFeatureNames.WORKFLOW_RUNS);
	}

	[Theory]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_LIST, HttpStatusCode.Forbidden)]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_READ, HttpStatusCode.Forbidden)]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_LIST + " " + WorkflowApiPolicies.WORKFLOWS_READ, HttpStatusCode.OK)]
	public async Task Runs_NeedTheListAndTheReadScope(string scopes, HttpStatusCode expected)
	{
		ArgumentNullException.ThrowIfNull(scopes);
		FakeWorkflowStore store = new();
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndLocalJwtSigningKey(store, signingKey, ISSUER, AUDIENCE);
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, scopes.Split(' ')));

		using HttpResponseMessage response = await http.GetAsync(new Uri(ROUTE + "?name=Order", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
	}

	private static async Task<bool> ReadFeatureAsync(HttpResponseMessage entrypoint)
	{
		using JsonDocument document = JsonDocument.Parse(
			await entrypoint.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));

		return document.RootElement.GetProperty("features").GetProperty(WorkflowApiFeatures.WORKFLOW_RUNS).GetBoolean();
	}

	private static async Task<HttpResponseMessage> GetAsync(FakeWorkflowStore store, string path)
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		return await http.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private static WorkflowSnapshot Run(string instanceId, WorkflowStatus status) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = "e-" + instanceId },
		Name = "Order",
		Status = status,
		CreatedTime = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
	};

	private static List<WorkflowHistoryEnvelope> History(params string[] payloads)
		=> [.. payloads.Select(static (payload, sequence) => new WorkflowHistoryEnvelope { SequenceNumber = sequence, Payload = payload })];

	private static string Scheduled(int taskId, string name)
		=> JsonPayloadSerializer.Default.Serialize(new StepScheduledRecord { EventId = taskId, Name = name })!;

	private static string Completed(int taskId)
		=> JsonPayloadSerializer.Default.Serialize(new StepCompletedRecord { EventId = -1, TaskScheduledId = taskId })!;

	private static string Failed(int taskId)
		=> JsonPayloadSerializer.Default.Serialize(new StepFailedRecord { EventId = -1, TaskScheduledId = taskId })!;

	/// <summary>Forwards the store itself to <see cref="Target"/>, which hides every facet that object has.</summary>
	[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "A proxy type must not be sealed: the proxy that DispatchProxy generates derives from it.")]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy creates it.")]
	private class ForwardingStore : DispatchProxy
	{
		public object? Target { get; set; }

		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
		{
			ArgumentNullException.ThrowIfNull(targetMethod);
			return targetMethod.Invoke(Target, args);
		}
	}
}

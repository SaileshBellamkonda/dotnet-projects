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

using WorkflowPageResponse = GoldBull.Workflow.Api.Client.WorkflowPageResponse;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves the read of an execution's direct child workflows: which executions of the parent are asked for, which rows of a
/// rewound or run-again one are kept, and who may read them.
/// </summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowChildrenEndpointTests
{
	private const string ISSUER = "https://issuer.test/";
	private const string AUDIENCE = "workflow-api-tests";
	private const string ROUTE = "/v1/api/default/workflows/parent/children";

	[Fact]
	public async Task Children_AreThoseOfTheCurrentExecution()
	{
		FakeWorkflowStore store = Store(History(new ExecutionStartedRecord { EventId = -1, Name = "Order" }));
		store.ChildrenResult = new WorkflowQueryResult { Instances = [Child("parent:0", "e-2")], ContinuationToken = "next" };
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();
		IWorkflowApiClient api = WorkflowApiClientFactory.Create(http);

		ApiResponse<WorkflowPageResponse> response = await api
			.ListChildWorkflowsAsync("default", "parent", pageSize: 5, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Assert.True(response.IsSuccessful, response.Error?.ToString());
		Assert.Equal("parent:0", Assert.Single(response.Content!.Instances).InstanceId);
		Assert.Equal("next", response.Content.ContinuationToken);
		Assert.Equal("parent", store.LastChildRead!.Value.ParentInstanceId);
		Assert.Equal(["e-2"], store.LastChildRead.Value.ParentExecutionIds);
		Assert.Equal(5, store.LastChildRead.Value.PageSize);
	}

	[Theory]
	[InlineData(ROUTE)]
	[InlineData(ROUTE + "?includeHidden=false")]
	[InlineData(ROUTE + "?includeHidden=true")]
	public async Task AHiddenChild_IsListed_WhateverTheRequestSaysAboutHidden(string path)
	{
		FakeWorkflowStore store = Store(History(new ExecutionStartedRecord { EventId = -1, Name = "Order" }));
		store.ChildrenResult = new WorkflowQueryResult { Instances = [Child("parent:0", "e-2") with { IsHidden = true }, Child("parent:1", "e-2")] };

		using JsonDocument document = await ReadAsync(store, path).ConfigureAwait(true);

		Assert.Equal(
			[("parent:0", true), ("parent:1", false)],
			document.RootElement.GetProperty("instances").EnumerateArray()
				.Select(static row => (row.GetProperty("instanceId").GetString()!, row.GetProperty("isHidden").GetBoolean())));
	}

	[Fact]
	public async Task OfARewoundExecution_KeepsWhatItsHistoryStillAsksForFromEarlierOnes()
	{
		FakeWorkflowStore store = Store(History(
			new ExecutionStartedRecord { EventId = -1, Name = "Order", RewoundFromExecutionIds = ["e-1"], RerunFromExecutionIds = ["e-0"] },
			new SubWorkflowCreatedRecord { EventId = 0, Name = "Ship", InstanceId = "e-1:0" },
			new SubWorkflowCreatedRecord { EventId = 1, Name = "Bill", InstanceId = "e-2:1" }));
		store.ChildrenResult = new WorkflowQueryResult { Instances = [Child("e-1:0", "e-1"), Child("e-0:3", "e-0"), Child("e-2:1", "e-2")] };

		using JsonDocument document = await ReadAsync(store, ROUTE).ConfigureAwait(true);

		Assert.Equal(
			["e-1:0", "e-2:1"],
			document.RootElement.GetProperty("instances").EnumerateArray().Select(static row => row.GetProperty("instanceId").GetString()));
		Assert.Equal(["e-2", "e-1", "e-0"], store.LastChildRead!.Value.ParentExecutionIds);
		Assert.Equal(100, store.LastChildRead.Value.PageSize);
	}

	[Fact]
	public async Task OfAnExecutionNamed_AsksForThatExecution()
	{
		FakeWorkflowStore store = Store([]);
		store.Snapshot = Snapshot("e-1");

		using JsonDocument document = await ReadAsync(store, ROUTE + "?executionId=e-1&continuationToken=t").ConfigureAwait(true);

		Assert.Equal(["e-1"], store.LastChildRead!.Value.ParentExecutionIds);
		Assert.Equal("t", store.LastChildRead.Value.ContinuationToken);
	}

	[Fact]
	public async Task AnUnknownInstance_Is404()
	{
		using HttpResponseMessage response = await GetAsync(new FakeWorkflowStore(), ROUTE).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
	}

	[Fact]
	public async Task ATokenOfAnotherList_Is400()
	{
		FakeWorkflowStore store = Store([]);
		store.ChildrenException = new ContinuationTokenMismatchException("another list");

		using HttpResponseMessage response = await GetAsync(store, ROUTE + "?continuationToken=t").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	public async Task AStoreWithoutTheFacet_Is501_AndReportsNoChildren()
	{
		IWorkflowStore store = DispatchProxy.Create<IWorkflowStore, ForwardingStore>();
		((ForwardingStore)(object)store).Target = Store([]);
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
			services => services.AddKeyedSingleton<IWorkflowStore>("default", (_, _) => store)));
		using HttpClient http = host.CreateClient();

		using HttpResponseMessage children = await http.GetAsync(new Uri(ROUTE, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage entrypoint = await http.GetAsync(new Uri("/v1/api/default", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotImplemented, children.StatusCode);
		Assert.False(await ReadFeatureAsync(entrypoint).ConfigureAwait(true));
	}

	[Fact]
	public async Task AStoreWithTheFacet_ReportsChildren()
	{
		using HttpResponseMessage entrypoint = await GetAsync(new FakeWorkflowStore(), "/v1/api/default").ConfigureAwait(true);

		Assert.True(await ReadFeatureAsync(entrypoint).ConfigureAwait(true));
		Assert.Equal(WorkflowApiFeatures.WORKFLOW_CHILDREN, WorkflowApiFeatureNames.WORKFLOW_CHILDREN);
	}

	[Theory]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_LIST, HttpStatusCode.Forbidden)]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_READ, HttpStatusCode.Forbidden)]
	[InlineData(WorkflowApiPolicies.WORKFLOWS_LIST + " " + WorkflowApiPolicies.WORKFLOWS_READ, HttpStatusCode.OK)]
	public async Task Children_NeedTheListAndTheReadScope(string scopes, HttpStatusCode expected)
	{
		ArgumentNullException.ThrowIfNull(scopes);
		FakeWorkflowStore store = Store([]);
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		using WorkflowApiFactory factory = new(WorkflowApiFactory.SecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStoreAndLocalJwtSigningKey(store, signingKey, ISSUER, AUDIENCE);
		using HttpClient http = host.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", JwtTestTokenFactory.CreateToken(signingKey, ISSUER, AUDIENCE, scopes.Split(' ')));

		using HttpResponseMessage response = await http.GetAsync(new Uri(ROUTE, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, response.StatusCode);
	}

	private static async Task<bool> ReadFeatureAsync(HttpResponseMessage entrypoint)
	{
		using JsonDocument document = JsonDocument.Parse(
			await entrypoint.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));

		return document.RootElement.GetProperty("features").GetProperty(WorkflowApiFeatures.WORKFLOW_CHILDREN).GetBoolean();
	}

	private static async Task<JsonDocument> ReadAsync(FakeWorkflowStore store, string path)
	{
		using HttpResponseMessage response = await GetAsync(store, path).ConfigureAwait(false);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	private static async Task<HttpResponseMessage> GetAsync(FakeWorkflowStore store, string path)
	{
		using WorkflowApiFactory factory = new(WorkflowApiFactory.UnsecuredSettings());
		using WebApplicationFactory<Program> host = factory.WithStore(store);
		using HttpClient http = host.CreateClient();

		return await http.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private static FakeWorkflowStore Store(IReadOnlyList<WorkflowHistoryEnvelope> history)
		=> new() { Snapshot = Snapshot("e-2"), History = history };

	private static WorkflowSnapshot Snapshot(string executionId) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = "parent", ExecutionId = executionId },
		Name = "Order",
		Status = WorkflowStatus.Running,
	};

	private static WorkflowSnapshot Child(string instanceId, string parentExecutionId) => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = instanceId, ExecutionId = "x" },
		Parent = new ParentWorkflowInfo { Instance = new WorkflowInstanceId { InstanceId = "parent", ExecutionId = parentExecutionId }, TaskScheduleId = 0 },
		Name = "Ship",
		Status = WorkflowStatus.Completed,
		CreatedTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
		LastUpdatedTime = new DateTime(2026, 1, 1, 0, 1, 0, DateTimeKind.Utc),
	};

	private static List<WorkflowHistoryEnvelope> History(params WorkflowEvent[] records)
		=> [.. records.Select(static (record, sequence) => new WorkflowHistoryEnvelope { SequenceNumber = sequence, Payload = JsonPayloadSerializer.Default.Serialize(record)! })];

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

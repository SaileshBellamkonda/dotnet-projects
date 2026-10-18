// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc.Testing;

using Refit;

namespace GoldBull.Workflow.Api.Integration;

/// <summary>
/// Proves that the REST client and the API over a real PostgreSQL store agree on hidden instances: left out of the list,
/// the counts, the trend and the recent runs unless asked for, and always returned by id.
/// </summary>
/// <remarks>
/// The instances are written through the store itself, so nothing here depends on how a start creates them.
/// </remarks>
/// <param name="fixture">The shared real PostgreSQL container, injected by xUnit.</param>
[Collection(nameof(RoundTripPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class HiddenInstanceRoundTripTests(PostgreSqlContainerFixture fixture)
{
	private const string NAME = "HiddenRoundTrip";
	private const string VISIBLE_ID = "visible";
	private const string HIDDEN_ID = "hidden";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task HiddenInstances_AreLeftOutUnlessAskedFor_AndAlwaysReadById()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"hidden-{Guid.NewGuid():N}";
		using WorkflowApiFactory apiFactory = new(new Dictionary<string, string?>(StringComparer.Ordinal)
		{
			["WorkflowApi:Authentication:DisableAuthorization"] = "true",
			[$"WorkflowApi:TaskHubs:{taskHub}:ConnectionString"] = fixture.ConnectionString,
		});
		using HttpClient http = apiFactory.CreateClient();
		IWorkflowApiClient client = WorkflowApiClientFactory.Create(http);

		IWorkflowStore store = apiFactory.Services.GetRequiredKeyedService<IWorkflowStore>(taskHub);
		await store.CreateIfNotExistsAsync(ct).ConfigureAwait(true);
		DateTime createdAt = DateTime.UtcNow;
		await SeedAsync(store, VISIBLE_ID, hidden: false, createdAt, ct).ConfigureAwait(true);
		await SeedAsync(store, HIDDEN_ID, hidden: true, createdAt, ct).ConfigureAwait(true);

		await AssertReadsAsync(client, taskHub, createdAt, includeHidden: null, [VISIBLE_ID], ct).ConfigureAwait(true);
		await AssertReadsAsync(client, taskHub, createdAt, includeHidden: true, [HIDDEN_ID, VISIBLE_ID], ct).ConfigureAwait(true);

		ApiResponse<WorkflowInstanceResponse> hidden = await client.GetWorkflowAsync(taskHub, HIDDEN_ID, ct).ConfigureAwait(true);
		ApiResponse<WorkflowInstanceResponse> visible = await client.GetWorkflowAsync(taskHub, VISIBLE_ID, ct).ConfigureAwait(true);
		Assert.True(hidden.IsSuccessStatusCode, (hidden.Error as ApiException)?.Content);
		Assert.True(visible.IsSuccessStatusCode, (visible.Error as ApiException)?.Content);
		Assert.True(hidden.Content!.IsHidden);
		Assert.False(visible.Content!.IsHidden);

		ApiResponse<EntrypointResponse> entrypoint = await client.GetEntrypointAsync(taskHub, ct).ConfigureAwait(true);
		Assert.True(entrypoint.IsSuccessStatusCode, (entrypoint.Error as ApiException)?.Content);
		Assert.True(entrypoint.Content!.Features[WorkflowApiFeatureNames.WORKFLOW_HIDDEN]);
	}

	/// <summary>Reads the list with its total, the counts, the trend and the recent runs, which must all see the same instances.</summary>
	private static async Task AssertReadsAsync(
		IWorkflowApiClient client,
		string taskHub,
		DateTime createdAt,
		bool? includeHidden,
		string[] expected,
		CancellationToken cancellationToken)
	{
		ApiResponse<WorkflowPageResponse> list = await client
			.ListWorkflowsAsync(taskHub, includeTotal: true, includeHidden: includeHidden, cancellationToken: cancellationToken)
			.ConfigureAwait(true);
		ApiResponse<WorkflowCountsResponse> counts = await client
			.CountWorkflowsAsync(taskHub, includeHidden: includeHidden, cancellationToken: cancellationToken)
			.ConfigureAwait(true);
		ApiResponse<WorkflowTrendResponse> trend = await client
			.GetWorkflowTrendAsync(
				taskHub,
				createdAt.AddHours(-1),
				createdAt.AddHours(1),
				TimeSpan.FromHours(2),
				includeHidden: includeHidden,
				cancellationToken: cancellationToken)
			.ConfigureAwait(true);
		ApiResponse<WorkflowRunsResponse> runs = await client
			.ListWorkflowRunsAsync(taskHub, NAME, includeHidden: includeHidden, cancellationToken: cancellationToken)
			.ConfigureAwait(true);

		Assert.True(list.IsSuccessStatusCode, (list.Error as ApiException)?.Content);
		Assert.True(counts.IsSuccessStatusCode, (counts.Error as ApiException)?.Content);
		Assert.True(trend.IsSuccessStatusCode, (trend.Error as ApiException)?.Content);
		Assert.True(runs.IsSuccessStatusCode, (runs.Error as ApiException)?.Content);

		Assert.Equal(expected, list.Content!.Instances.Select(static row => row.InstanceId).Order(StringComparer.Ordinal));
		Assert.All(list.Content.Instances, static row => Assert.Equal(row.InstanceId == HIDDEN_ID, row.IsHidden));
		Assert.Equal(expected.Length.ToString(CultureInfo.InvariantCulture), Assert.Single(list.Headers!.GetValues("X-Total-Count")));
		Assert.Equal(expected.Length, counts.Content!.Total);
		Assert.Equal(expected.Length, Assert.Single(trend.Content!.Buckets).Created);
		Assert.Equal(expected, runs.Content!.Runs.Select(static run => run.InstanceId).Order(StringComparer.Ordinal));
	}

	private static Task SeedAsync(IWorkflowStore store, string instanceId, bool hidden, DateTime createdAt, CancellationToken cancellationToken)
		=> store.CreateWorkflowAsync(
			new CreateWorkflowRequest
			{
				InstanceId = instanceId,
				ExecutionId = Guid.NewGuid().ToString("N"),
				ExecutionCreatedAt = createdAt,
				Name = NAME,
				Version = "V1",
				StartMessagePayload = """{"eventType":"ExecutionStarted"}""",
				DedupeStatuses = [],
				IsHidden = hidden,
			},
			cancellationToken);
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Refit;

namespace GoldBull.Workflow.Api.Integration;

/// <summary>
/// Proves hidden sub-workflows end to end: a real <see cref="WorkflowWorker"/> creates them, and the REST client reads
/// them and acts on them through the API over a real PostgreSQL store.
/// </summary>
/// <remarks>
/// The API refuses to restart a sub-workflow or to run one again, so those two are proven to keep the flag on an
/// instance that is hidden because it was started so.
/// </remarks>
/// <param name="fixture">The shared real PostgreSQL container, injected by xUnit.</param>
[Collection(nameof(RoundTripPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HiddenSubWorkflowRoundTripTests(PostgreSqlContainerFixture fixture)
{
	private const string SUB_WORKFLOW_CREATED = "SubWorkflowCreated";

	private static readonly TimeSpan _pollTimeout = TimeSpan.FromSeconds(30);

	private static readonly JsonElement _emptyInputJson = JsonElement.Parse("{}");

	[Fact]
	public async Task ASubWorkflow_IsHiddenByDefault_LeftOutOfReadsUnlessAskedFor_AndFoundByIdAndAsAChild()
		=> await RunAsync(async (client, taskHub, ct) =>
		{
			ApiResponse<EntrypointResponse> entrypoint = await client.GetEntrypointAsync(taskHub, ct).ConfigureAwait(true);
			Assert.True(entrypoint.IsSuccessStatusCode, (entrypoint.Error as ApiException)?.Content);
			Assert.True(entrypoint.Content!.Features[WorkflowApiFeatureNames.WORKFLOW_HIDDEN]);

			WorkflowInstanceResponse parent = await StartAndAwaitAsync(client, taskHub, nameof(DefaultChildParentWorkflow), "Completed", ct).ConfigureAwait(true);
			WorkflowInstanceResponse child = await ChildOfAsync(client, taskHub, parent.InstanceId, ct).ConfigureAwait(true);

			Assert.False(parent.IsHidden);
			Assert.True(child.IsHidden);
			Assert.True((await ReadAsync(client, taskHub, child.InstanceId, ct).ConfigureAwait(true)).IsHidden);
			await AssertListedAsync(client, taskHub, includeHidden: null, [parent.InstanceId], ct).ConfigureAwait(true);
			await AssertListedAsync(client, taskHub, includeHidden: true, [parent.InstanceId, child.InstanceId], ct).ConfigureAwait(true);
		}).ConfigureAwait(true);

	[Fact]
	public async Task ASubWorkflowThatAsksToBeVisible_IsListed()
		=> await RunAsync(async (client, taskHub, ct) =>
		{
			WorkflowInstanceResponse parent = await StartAndAwaitAsync(client, taskHub, nameof(VisibleChildParentWorkflow), "Completed", ct).ConfigureAwait(true);
			WorkflowInstanceResponse child = await ChildOfAsync(client, taskHub, parent.InstanceId, ct).ConfigureAwait(true);

			Assert.False(child.IsHidden);
			await AssertListedAsync(client, taskHub, includeHidden: null, [parent.InstanceId, child.InstanceId], ct).ConfigureAwait(true);
		}).ConfigureAwait(true);

	[Fact]
	public async Task RewindingAHiddenSubWorkflow_KeepsItHidden()
		=> await RunAsync(async (client, taskHub, ct) =>
		{
			WorkflowInstanceResponse parent = await StartAndAwaitAsync(client, taskHub, nameof(FailingChildParentWorkflow), "Failed", ct).ConfigureAwait(true);
			WorkflowInstanceResponse failed = await ChildOfAsync(client, taskHub, parent.InstanceId, ct).ConfigureAwait(true);
			Assert.Equal("Failed", failed.Status);
			Assert.True(failed.IsHidden);

			ApiResponse<string> rewound = await client.RewindWorkflowAsync(taskHub, failed.InstanceId, new ControlRequest { Reason = "round trip" }, ct).ConfigureAwait(true);
			Assert.True(rewound.IsSuccessStatusCode, (rewound.Error as ApiException)?.Content);

			WorkflowInstanceResponse again = await AwaitAsync(
				client,
				taskHub,
				failed.InstanceId,
				instance => instance.ExecutionId != failed.ExecutionId && instance.Status == "Completed",
				ct).ConfigureAwait(true);
			Assert.True(again.IsHidden);
			await AssertTheStartRecordSaysHiddenAsync(client, taskHub, again, ct).ConfigureAwait(true);
			await AssertListedAsync(client, taskHub, includeHidden: null, [parent.InstanceId], ct).ConfigureAwait(true);
			await AssertListedAsync(client, taskHub, includeHidden: true, [parent.InstanceId, failed.InstanceId], ct).ConfigureAwait(true);
		}).ConfigureAwait(true);

	[Fact]
	public async Task AHiddenSubWorkflow_CannotBeRestartedOrRunAgainByItself()
		=> await RunAsync(async (client, taskHub, ct) =>
		{
			WorkflowInstanceResponse parent = await StartAndAwaitAsync(client, taskHub, nameof(DefaultChildParentWorkflow), "Completed", ct).ConfigureAwait(true);
			WorkflowInstanceResponse child = await ChildOfAsync(client, taskHub, parent.InstanceId, ct).ConfigureAwait(true);

			ApiResponse<StartWorkflowResponse> restarted = await client
				.RestartWorkflowAsync(taskHub, child.InstanceId, new RestartWorkflowRequest(), ct)
				.ConfigureAwait(true);
			ApiResponse<string> rerun = await client
				.RerunWorkflowAsync(taskHub, child.InstanceId, new RerunWorkflowRequest { ExpectedExecutionId = child.ExecutionId!, SequenceNumber = 0 }, ct)
				.ConfigureAwait(true);

			Assert.Equal(HttpStatusCode.Conflict, restarted.StatusCode);
			Assert.Equal(HttpStatusCode.Conflict, rerun.StatusCode);
			Assert.True((await ReadAsync(client, taskHub, child.InstanceId, ct).ConfigureAwait(true)).IsHidden);
		}).ConfigureAwait(true);

	[Fact]
	public async Task RunningAgainAndRestartingAnInstanceStartedHidden_KeepsItHidden()
		=> await RunAsync(async (client, taskHub, ct) =>
		{
			WorkflowInstanceResponse first = await StartAndAwaitAsync(client, taskHub, nameof(DefaultChildParentWorkflow), "Completed", ct, hidden: true).ConfigureAwait(true);
			Assert.True(first.IsHidden);

			ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>> history = await client
				.GetWorkflowHistoryAsync(taskHub, first.InstanceId, first.ExecutionId!, ct)
				.ConfigureAwait(true);
			Assert.True(history.IsSuccessStatusCode, (history.Error as ApiException)?.Content);
			long task = history.Content!.Single(static row => row.EventType == SUB_WORKFLOW_CREATED).SequenceNumber;
			ApiResponse<string> rerun = await client
				.RerunWorkflowAsync(taskHub, first.InstanceId, new RerunWorkflowRequest { ExpectedExecutionId = first.ExecutionId!, SequenceNumber = task }, ct)
				.ConfigureAwait(true);
			Assert.True(rerun.IsSuccessStatusCode, (rerun.Error as ApiException)?.Content);

			WorkflowInstanceResponse again = await AwaitAsync(
				client,
				taskHub,
				first.InstanceId,
				instance => instance.ExecutionId != first.ExecutionId && instance.Status == "Completed",
				ct).ConfigureAwait(true);
			Assert.True(again.IsHidden);
			await AssertTheStartRecordSaysHiddenAsync(client, taskHub, again, ct).ConfigureAwait(true);

			ApiResponse<StartWorkflowResponse> restarted = await client
				.RestartWorkflowAsync(taskHub, first.InstanceId, new RestartWorkflowRequest(), ct)
				.ConfigureAwait(true);
			Assert.True(restarted.IsSuccessStatusCode, (restarted.Error as ApiException)?.Content);
			WorkflowInstanceResponse copy = await AwaitAsync(client, taskHub, restarted.Content!.InstanceId, static instance => instance.Status == "Completed", ct).ConfigureAwait(true);
			Assert.True(copy.IsHidden);

			// Every instance here is hidden: the two started through the API and the sub-workflows below them.
			await AssertListedAsync(client, taskHub, includeHidden: null, [], ct).ConfigureAwait(true);
		}).ConfigureAwait(true);

	/// <summary>Runs a scenario with a worker and the API on one task hub of its own.</summary>
	private async Task RunAsync(Func<IWorkflowApiClient, string, CancellationToken, Task> scenario)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"hidden-sub-{Guid.NewGuid():N}";

		using IHost workerHost = BuildWorkerHost(taskHub);
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			using WorkflowApiFactory apiFactory = new(RealStoreSettings(taskHub));
			using HttpClient http = apiFactory.CreateClient();

			await scenario(WorkflowApiClientFactory.Create(http), taskHub, ct).ConfigureAwait(true);
		}
		finally
		{
			await workerHost.StopAsync(ct).ConfigureAwait(true);
		}
	}

	private IHost BuildWorkerHost(string hubName)
	{
		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
		builder.Services.AddSingleton(fixture.DataSource);
		builder.Services.AddPostgreSqlWorkflowStore(options => options.HubName = hubName);
		builder.Services.AddWorkflowClient();
		builder.Services.AddWorkflowWorker(workerBuilder =>
		{
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(DefaultChildParentWorkflow));
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(VisibleChildParentWorkflow));
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(FailingChildParentWorkflow));
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(CompletingChildWorkflow));
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(FailingFirstChildWorkflow));
		});

		return builder.Build();
	}

	private Dictionary<string, string?> RealStoreSettings(string taskHub) => new(StringComparer.Ordinal)
	{
		["WorkflowApi:Authentication:DisableAuthorization"] = "true",
		[$"WorkflowApi:TaskHubs:{taskHub}:ConnectionString"] = fixture.ConnectionString,
	};

	private static async Task<WorkflowInstanceResponse> StartAndAwaitAsync(
		IWorkflowApiClient client,
		string taskHub,
		string name,
		string status,
		CancellationToken cancellationToken,
		bool hidden = false)
	{
		ApiResponse<StartWorkflowResponse> started = await client
			.StartWorkflowAsync(taskHub, new StartWorkflowRequest { Name = name, Version = "V1", Input = _emptyInputJson, IsHidden = hidden }, cancellationToken)
			.ConfigureAwait(true);
		Assert.True(started.IsSuccessStatusCode, (started.Error as ApiException)?.Content);

		return await AwaitAsync(client, taskHub, started.Content!.InstanceId, instance => instance.Status == status, cancellationToken).ConfigureAwait(true);
	}

	private static async Task<WorkflowInstanceResponse> ReadAsync(IWorkflowApiClient client, string taskHub, string instanceId, CancellationToken cancellationToken)
	{
		ApiResponse<WorkflowInstanceResponse> response = await client.GetWorkflowAsync(taskHub, instanceId, cancellationToken).ConfigureAwait(true);
		Assert.True(response.IsSuccessStatusCode, (response.Error as ApiException)?.Content);

		return response.Content!;
	}

	/// <summary>Gets the one child the API lists below a parent, which it does whether or not the child is hidden.</summary>
	private static async Task<WorkflowInstanceResponse> ChildOfAsync(IWorkflowApiClient client, string taskHub, string parentId, CancellationToken cancellationToken)
	{
		ApiResponse<WorkflowPageResponse> children = await client
			.ListChildWorkflowsAsync(taskHub, parentId, cancellationToken: cancellationToken)
			.ConfigureAwait(true);
		Assert.True(children.IsSuccessStatusCode, (children.Error as ApiException)?.Content);

		return Assert.Single(children.Content!.Instances);
	}

	/// <summary>Asserts that the history of an execution starts it hidden.</summary>
	/// <remarks>
	/// The store keeps the flag it was given when the instance was created, so a rewind or a run again that lost it would
	/// show only in the start record of the new execution, which whatever is built from that history takes it from.
	/// </remarks>
	private static async Task AssertTheStartRecordSaysHiddenAsync(IWorkflowApiClient client, string taskHub, WorkflowInstanceResponse instance, CancellationToken cancellationToken)
	{
		ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>> history = await client
			.GetWorkflowHistoryAsync(taskHub, instance.InstanceId, instance.ExecutionId!, cancellationToken)
			.ConfigureAwait(true);
		Assert.True(history.IsSuccessStatusCode, (history.Error as ApiException)?.Content);

		JsonElement started = history.Content!.Single(static row => row.EventType == "ExecutionStarted").Raw!.Value;
		Assert.True(started.TryGetProperty("isHidden", out JsonElement hidden) && hidden.GetBoolean(), started.GetRawText());
	}

	/// <summary>Asserts which instances the list returns, and that its total and the counts agree with its rows.</summary>
	private static async Task AssertListedAsync(
		IWorkflowApiClient client,
		string taskHub,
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

		Assert.True(list.IsSuccessStatusCode, (list.Error as ApiException)?.Content);
		Assert.True(counts.IsSuccessStatusCode, (counts.Error as ApiException)?.Content);
		Assert.Equal(expected.Order(StringComparer.Ordinal), list.Content!.Instances.Select(static row => row.InstanceId).Order(StringComparer.Ordinal));
		Assert.Equal(expected.Length.ToString(CultureInfo.InvariantCulture), Assert.Single(list.Headers!.GetValues("X-Total-Count")));
		Assert.Equal(expected.Length, counts.Content!.Total);
	}

	/// <summary>Reads an instance until it is as wanted; it may not be there yet at first.</summary>
	private static async Task<WorkflowInstanceResponse> AwaitAsync(
		IWorkflowApiClient client,
		string taskHub,
		string instanceId,
		Func<WorkflowInstanceResponse, bool> isDone,
		CancellationToken cancellationToken)
	{
		DateTime deadline = DateTime.UtcNow + _pollTimeout;
		while (true)
		{
			ApiResponse<WorkflowInstanceResponse> response = await client.GetWorkflowAsync(taskHub, instanceId, cancellationToken).ConfigureAwait(true);
			if (response is { IsSuccessStatusCode: true, Content: { } instance } && isDone(instance))
			{
				return instance;
			}

			if (DateTime.UtcNow > deadline)
			{
				throw new TimeoutException($"Condition not met within {_pollTimeout}. Last value: {JsonSerializer.Serialize(response.Content)}");
			}

			await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(true);
		}
	}
}

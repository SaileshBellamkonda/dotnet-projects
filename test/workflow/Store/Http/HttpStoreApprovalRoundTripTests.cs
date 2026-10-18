// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves approvals end to end for a consumer that reaches the store over HTTP only: a real <c>WorkflowWorker</c>, an
/// approval gate and the approval client all work through the store plane of a real, socket-listening
/// <c>Workflow.Api</c> host backed by PostgreSQL, and every way an approval can end completes the workflow with that
/// answer.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="HttpStorePostgreSqlCollection"/>.</param>
[Collection(nameof(HttpStorePostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class HttpStoreApprovalRoundTripTests(PostgreSqlContainerFixture fixture)
{
	private const string DECIDER = "http-round-trip-approver";

	private static readonly TimeSpan _waitTimeout = TimeSpan.FromSeconds(30);

	// Long enough that only a decision can end it within a test.
	private static readonly TimeSpan _openTimeout = TimeSpan.FromMinutes(10);
	private static readonly TimeSpan _shortTimeout = TimeSpan.FromSeconds(3);

	[Theory]
	[InlineData(ApprovalDecision.Approve, null, WorkflowApprovalStatus.Approved)]
	[InlineData(ApprovalDecision.Deny, "Over budget.", WorkflowApprovalStatus.Denied)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DecisionRoundTrip_TheWorkflowCompletesWithTheDecision(ApprovalDecision decision, string? reason, WorkflowApprovalStatus expectedStatus)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"httpapproval-{Guid.NewGuid():N}";
		InMemoryWorkflowApprovalGate gate = new();

		using WorkflowApiFactory apiFactory = new(StoreSettings(taskHub));
		Uri baseAddress = apiFactory.StartOnRealKestrelServerWithRealStore(fixture.DataSource, taskHub);

		using IHost workerHost = BuildWorkerHost(baseAddress, taskHub, gate);
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			IWorkflowClient client = workerHost.Services.GetRequiredService<IWorkflowClient>();
			IWorkflowApprovalClient approvals = workerHost.Services.GetRequiredService<IWorkflowApprovalClient>();

			string instanceId = await StartAsync(client, _openTimeout, ct).ConfigureAwait(true);
			WorkflowApprovalRequest opened = await WaitForGateAsync(gate, ct).ConfigureAwait(true);
			Assert.Equal(instanceId, opened.InstanceId);

			WorkflowApprovalResolveResult resolved = await approvals
				.ResolveApprovalAsync(opened.ApprovalId, new ApprovalResult(decision, reason), DECIDER, ct)
				.ConfigureAwait(true);
			Assert.Equal(WorkflowApprovalResolveResult.Accepted, resolved);

			await AssertCompletedWithAsync(client, instanceId, decision, reason, ct).ConfigureAwait(true);

			WorkflowApproval? recorded = await approvals.GetApprovalAsync(opened.ApprovalId, ct).ConfigureAwait(true);
			Assert.NotNull(recorded);
			Assert.Equal(expectedStatus, recorded.Status);
			Assert.Equal(reason, recorded.Reason);
			Assert.Equal(DECIDER, recorded.DecidedBy);

			// The gate is told that the approval is over, too.
			await WaitUntilAsync(() => gate.OpenApprovals.Count == 0, "the gate to be told of the decision", ct).ConfigureAwait(true);
		}
		finally
		{
			await workerHost.StopAsync(ct).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EngineTimeOutRoundTrip_NobodyDecidingCompletesTheWorkflowWithTimeOut()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"httpapproval-{Guid.NewGuid():N}";
		ClosingRecordGate gate = new();

		using WorkflowApiFactory apiFactory = new(StoreSettings(taskHub));
		Uri baseAddress = apiFactory.StartOnRealKestrelServerWithRealStore(fixture.DataSource, taskHub);

		using IHost workerHost = BuildWorkerHost(baseAddress, taskHub, gate);
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			IWorkflowClient client = workerHost.Services.GetRequiredService<IWorkflowClient>();
			IWorkflowApprovalClient approvals = workerHost.Services.GetRequiredService<IWorkflowApprovalClient>();

			string instanceId = await StartAsync(client, _shortTimeout, ct).ConfigureAwait(true);

			await AssertCompletedWithAsync(client, instanceId, ApprovalDecision.TimeOut, reason: null, ct).ConfigureAwait(true);

			WorkflowApprovalQueryResult found = await approvals
				.QueryApprovalsAsync(new WorkflowApprovalQuery { InstanceId = instanceId }, ct)
				.ConfigureAwait(true);
			WorkflowApproval recorded = Assert.Single(found.Approvals);
			Assert.Equal(WorkflowApprovalStatus.TimedOut, recorded.Status);
			Assert.Null(recorded.DecidedBy);

			// The engine ended it, so a decision that comes afterwards is refused.
			Assert.Equal(
				WorkflowApprovalResolveResult.Expired,
				await approvals.ResolveApprovalAsync(recorded.Request.ApprovalId, new ApprovalResult(ApprovalDecision.Approve), DECIDER, ct).ConfigureAwait(true));

			// The gate is told that it timed out, so that an approval service can cancel its pending request.
			await WaitUntilAsync(() => !gate.Closed.IsEmpty, "the gate to be told of the timeout", ct).ConfigureAwait(true);
			Assert.True(gate.Closed.TryPeek(out WorkflowApproval? closed));
			Assert.Equal(recorded.Request.ApprovalId, closed.Request.ApprovalId);
			Assert.Equal(WorkflowApprovalStatus.TimedOut, closed.Status);
		}
		finally
		{
			await workerHost.StopAsync(ct).ConfigureAwait(true);
		}
	}

	private static Dictionary<string, string?> StoreSettings(string taskHub) => new(StringComparer.Ordinal)
	{
		["WorkflowApi:Authentication:DisableAuthorization"] = "true",
		[$"WorkflowApi:TaskHubs:{taskHub}:ConnectionString"] = "Host=unused;Database=unused;Username=unused;Password=unused",
		["WorkflowApi:EnableStore"] = "true",
		// The worker creates its task hub as it starts, which HttpWorkflowStore routes to the admin plane.
		["WorkflowApi:EnableAdmin"] = "true",
	};

	private static IHost BuildWorkerHost(Uri baseAddress, string hubName, IWorkflowApprovalGate gate)
	{
		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
		builder.Services.AddHttpWorkflowStore(options =>
		{
			options.BaseAddress = baseAddress;
			options.HubName = hubName;
			// Never validated: the API host above is built with authorization switched off.
			options.ApiKey = "unused-since-auth-is-disabled";
		});
		builder.Services.AddWorkflowClient();
		builder.Services.AddWorkflowWorker(workerBuilder => workerBuilder.AddAnnotatedWorkflowsFrom(typeof(HttpApprovalRoundTripWorkflow)));
		// Registered after the worker, so that the task hub exists by the time notices are asked for.
		builder.Services.AddWorkflowApprovalGate(_ => gate);

		return builder.Build();
	}

	private static async Task<string> StartAsync(IWorkflowClient client, TimeSpan approvalTimeout, CancellationToken cancellationToken)
	{
		WorkflowInstanceId started = await client
			.StartWorkflowAsync(
				nameof(HttpApprovalRoundTripWorkflow),
				"V1",
				new HttpApprovalRoundTripInput { TimeoutSeconds = (int)approvalTimeout.TotalSeconds },
				cancellationToken)
			.ConfigureAwait(true);

		return started.InstanceId;
	}

	private static async Task<WorkflowApprovalRequest> WaitForGateAsync(InMemoryWorkflowApprovalGate gate, CancellationToken cancellationToken)
	{
		await WaitUntilAsync(() => gate.OpenApprovals.Count > 0, "the gate to be told of the approval", cancellationToken).ConfigureAwait(true);

		return Assert.Single(gate.OpenApprovals);
	}

	private static async Task AssertCompletedWithAsync(
		IWorkflowClient client,
		string instanceId,
		ApprovalDecision decision,
		string? reason,
		CancellationToken cancellationToken)
	{
		WorkflowSnapshot? finished = await client
			.WaitForCompletionAsync(instanceId, executionId: null, _waitTimeout, cancellationToken)
			.ConfigureAwait(true);

		Assert.NotNull(finished);
		Assert.Equal(WorkflowStatus.Completed, finished.Status);
		HttpApprovalRoundTripResult result = Assert.IsType<HttpApprovalRoundTripResult>(
			JsonPayloadSerializer.Default.Deserialize(finished.Output, typeof(HttpApprovalRoundTripResult)));
		Assert.Equal(decision, result.Decision);
		Assert.Equal(reason, result.Reason);
	}

	private static async Task WaitUntilAsync(Func<bool> isDone, string expectation, CancellationToken cancellationToken)
	{
		DateTime deadline = DateTime.UtcNow + _waitTimeout;
		while (!isDone())
		{
			if (DateTime.UtcNow > deadline)
			{
				throw new TimeoutException($"Waited {_waitTimeout} for {expectation}.");
			}

			await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(true);
		}
	}

	/// <summary>A gate that keeps the approvals it was told to close, with how they ended.</summary>
	private sealed class ClosingRecordGate : IWorkflowApprovalGate
	{
		public ConcurrentQueue<WorkflowApproval> Closed { get; } = new();

		public Task OpenAsync(WorkflowApprovalRequest approval, CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task CloseAsync(WorkflowApproval approval, CancellationToken cancellationToken = default)
		{
			Closed.Enqueue(approval);
			return Task.CompletedTask;
		}
	}
}

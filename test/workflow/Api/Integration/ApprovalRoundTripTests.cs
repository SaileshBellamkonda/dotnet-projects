// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

using Refit;

namespace GoldBull.Workflow.Api.Integration;

/// <summary>
/// Proves approvals end to end against a real, running <see cref="WorkflowWorker"/> and a real PostgreSQL database,
/// decided through the REST approval routes: every way an approval can end completes the workflow with that answer.
/// </summary>
/// <param name="fixture">The shared real PostgreSQL container, injected by xUnit.</param>
[Collection(nameof(RoundTripPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ApprovalRoundTripTests(PostgreSqlContainerFixture fixture)
{
	private static readonly TimeSpan _pollTimeout = TimeSpan.FromSeconds(30);

	// Long enough that only a decision can end it within a test.
	private static readonly TimeSpan _openTimeout = TimeSpan.FromMinutes(10);
	private static readonly TimeSpan _shortTimeout = TimeSpan.FromSeconds(3);

	[Theory]
	[InlineData("Approve", null, "Approved")]
	[InlineData("Deny", "Over budget.", "Denied")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DecisionRoundTrip_TheWorkflowCompletesWithTheDecision(string decision, string? reason, string expectedStatus)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string taskHub = $"roundtrip-{Guid.NewGuid():N}";

		using IHost workerHost = BuildWorkerHost(taskHub);
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			using WorkflowApiFactory apiFactory = new(ApprovalSettings(taskHub));
			using WebApplicationFactory<Program> host = CreateHost(apiFactory);
			using HttpClient http = host.CreateClient();
			IWorkflowApiClient client = WorkflowApiClientFactory.Create(http);
			IWorkflowApprovalApiClient approvals = WorkflowApiClientFactory.CreateApprovals(http);

			string instanceId = await StartAsync(client, taskHub, _openTimeout, ct).ConfigureAwait(true);
			WorkflowApprovalResponse pending = await WaitForPendingApprovalAsync(approvals, taskHub, instanceId, ct).ConfigureAwait(true);

			ApiResponse<string> decided = await approvals
				.DecideApprovalAsync(taskHub, pending.ApprovalId, new DecideApprovalRequest { Decision = decision, Reason = reason }, ct)
				.ConfigureAwait(true);
			Assert.True(decided.IsSuccessStatusCode, (decided.Error as ApiException)?.Content);

			await AssertCompletedWithAsync(client, taskHub, instanceId, Enum.Parse<ApprovalDecision>(decision), reason, ct).ConfigureAwait(true);

			WorkflowApprovalResponse recorded = await ReadApprovalAsync(approvals, taskHub, pending.ApprovalId, ct).ConfigureAwait(true);
			Assert.Equal(expectedStatus, recorded.Status);
			Assert.Equal(reason, recorded.Reason);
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
		string taskHub = $"roundtrip-{Guid.NewGuid():N}";

		using IHost workerHost = BuildWorkerHost(taskHub);
		await workerHost.StartAsync(ct).ConfigureAwait(true);
		try
		{
			using WorkflowApiFactory apiFactory = new(ApprovalSettings(taskHub));
			using WebApplicationFactory<Program> host = CreateHost(apiFactory);
			using HttpClient http = host.CreateClient();
			IWorkflowApiClient client = WorkflowApiClientFactory.Create(http);
			IWorkflowApprovalApiClient approvals = WorkflowApiClientFactory.CreateApprovals(http);

			string instanceId = await StartAsync(client, taskHub, _shortTimeout, ct).ConfigureAwait(true);

			await AssertCompletedWithAsync(client, taskHub, instanceId, ApprovalDecision.TimeOut, reason: null, ct).ConfigureAwait(true);

			WorkflowApprovalResponse recorded = Assert.Single(
				await ListApprovalsAsync(approvals, taskHub, instanceId, status: null, ct).ConfigureAwait(true));
			Assert.Equal("TimedOut", recorded.Status);
			Assert.Null(recorded.DecidedBy);

			// The engine ended it, so a decision that comes afterwards is refused.
			ApiResponse<string> late = await approvals
				.DecideApprovalAsync(taskHub, recorded.ApprovalId, new DecideApprovalRequest { Decision = "Approve" }, ct)
				.ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.Gone, late.StatusCode);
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
		builder.Services.AddWorkflowWorker(workerBuilder => workerBuilder.AddAnnotatedWorkflowsFrom(typeof(ApprovalRoundTripWorkflow)));

		return builder.Build();
	}

	private Dictionary<string, string?> ApprovalSettings(string taskHub) => new(StringComparer.Ordinal)
	{
		["WorkflowApi:Authentication:DisableAuthorization"] = "true",
		[$"WorkflowApi:TaskHubs:{taskHub}:ConnectionString"] = fixture.ConnectionString,
		["WorkflowApi:EnableApprovals"] = "true",
	};

	// Approvals stay closed until a host says who may decide them.
	private static WebApplicationFactory<Program> CreateHost(WorkflowApiFactory factory)
		=> factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
			services.AddSingleton<IWorkflowApprovalAuthorizer>(new FakeApprovalAuthorizer { Groups = [ApprovalRoundTripWorkflow.APPROVER_GROUP] })));

	private static async Task<string> StartAsync(IWorkflowApiClient client, string taskHub, TimeSpan approvalTimeout, CancellationToken cancellationToken)
	{
		JsonElement input = JsonSerializer.SerializeToElement(new { timeoutSeconds = (int)approvalTimeout.TotalSeconds });
		ApiResponse<StartWorkflowResponse> started = await client
			.StartWorkflowAsync(taskHub, new StartWorkflowRequest { Name = nameof(ApprovalRoundTripWorkflow), Version = "V1", Input = input }, cancellationToken)
			.ConfigureAwait(true);
		Assert.True(started.IsSuccessStatusCode, (started.Error as ApiException)?.Content);

		return started.Content!.InstanceId;
	}

	private static async Task<IReadOnlyList<WorkflowApprovalResponse>> ListApprovalsAsync(
		IWorkflowApprovalApiClient approvals,
		string taskHub,
		string instanceId,
		string[]? status,
		CancellationToken cancellationToken)
	{
		ApiResponse<WorkflowApprovalPageResponse> page = await approvals
			.ListApprovalsAsync(taskHub, status: status, instanceId: instanceId, cancellationToken: cancellationToken)
			.ConfigureAwait(true);
		Assert.True(page.IsSuccessStatusCode, (page.Error as ApiException)?.Content);

		return page.Content!.Approvals;
	}

	private static async Task<WorkflowApprovalResponse> WaitForPendingApprovalAsync(
		IWorkflowApprovalApiClient approvals,
		string taskHub,
		string instanceId,
		CancellationToken cancellationToken)
	{
		IReadOnlyList<WorkflowApprovalResponse> pending = await PollUntilAsync(
			() => ListApprovalsAsync(approvals, taskHub, instanceId, ["Pending"], cancellationToken),
			found => found.Count > 0,
			cancellationToken).ConfigureAwait(true);

		return Assert.Single(pending);
	}

	private static async Task<WorkflowApprovalResponse> ReadApprovalAsync(
		IWorkflowApprovalApiClient approvals,
		string taskHub,
		string approvalId,
		CancellationToken cancellationToken)
	{
		ApiResponse<WorkflowApprovalResponse> read = await approvals.GetApprovalAsync(taskHub, approvalId, cancellationToken).ConfigureAwait(true);
		Assert.True(read.IsSuccessStatusCode, (read.Error as ApiException)?.Content);

		return read.Content!;
	}

	private static async Task AssertCompletedWithAsync(
		IWorkflowApiClient client,
		string taskHub,
		string instanceId,
		ApprovalDecision decision,
		string? reason,
		CancellationToken cancellationToken)
	{
		// A failed instance ends the wait too, so that it is reported as such rather than as a timeout.
		WorkflowInstanceResponse? finished = await PollUntilAsync(
			() => ReadOrNullAsync(client.GetWorkflowAsync(taskHub, instanceId, cancellationToken)),
			instance => instance?.Status is "Completed" or "Failed",
			cancellationToken).ConfigureAwait(true);

		Assert.Equal("Completed", finished!.Status);
		ApprovalRoundTripResult result = Assert.IsType<ApprovalRoundTripResult>(
			JsonPayloadSerializer.Default.Deserialize(finished.Output, typeof(ApprovalRoundTripResult)));
		Assert.Equal(decision, result.Decision);
		Assert.Equal(reason, result.Reason);
	}

	private static async Task<T?> ReadOrNullAsync<T>(Task<ApiResponse<T>> call)
		where T : class
	{
		ApiResponse<T> response = await call.ConfigureAwait(true);
		return response.IsSuccessStatusCode ? response.Content : null;
	}

	private static async Task<T> PollUntilAsync<T>(Func<Task<T>> poll, Func<T, bool> isDone, CancellationToken cancellationToken)
	{
		DateTime deadline = DateTime.UtcNow + _pollTimeout;
		while (true)
		{
			T result = await poll().ConfigureAwait(true);
			if (isDone(result))
			{
				return result;
			}

			if (DateTime.UtcNow > deadline)
			{
				throw new TimeoutException($"Condition not met within {_pollTimeout}. Last value: {JsonSerializer.Serialize(result)}");
			}

			await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(true);
		}
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>One hub of a running demo, as a test uses it: the engine's client, and the REST client the screens use.</summary>
internal sealed class DemoHubDriver : IDisposable
{
	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(90);

	private readonly HttpClient _http;

	public DemoHubDriver(RunningDemo demo, string hub)
	{
		Hub = hub;
		Client = demo.Api.Services.GetRequiredKeyedService<IWorkflowClient>(hub);
		_http = new HttpClient { BaseAddress = demo.ApiAddress };
		Api = WorkflowApiClientFactory.Create(_http);
		Approvals = WorkflowApiClientFactory.CreateApprovals(_http);
	}

	public string Hub { get; }

	public IWorkflowClient Client { get; }

	public IWorkflowApiClient Api { get; }

	public IWorkflowApprovalApiClient Approvals { get; }

	/// <summary>An instance id of this test run, ending in what the fake services look for.</summary>
	public static string NewId(string suffix = "") => $"test-{Guid.NewGuid():N}{suffix}";

	public async Task<string> StartAsync(string name, string instanceId, object input, StartWorkflowOptions? options = null)
	{
		await Client.StartWorkflowAsync(instanceId, name, "V1", input, options, TestContext.Current.CancellationToken).ConfigureAwait(false);
		return instanceId;
	}

	/// <summary>Reads the instance until it meets the condition, and fails with its last state when it does not in time.</summary>
	public async Task<WorkflowSnapshot> UntilAsync(string instanceId, Func<WorkflowSnapshot, bool> condition)
	{
		Stopwatch waited = Stopwatch.StartNew();
		WorkflowSnapshot? last = null;
		while (waited.Elapsed < _limit)
		{
			last = await Client.GetStateAsync(instanceId, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false);
			if (last is not null && condition(last))
			{
				return last;
			}

			await Task.Delay(100, TestContext.Current.CancellationToken).ConfigureAwait(false);
		}

		Assert.Fail($"{instanceId} did not get there: status {last?.Status}, custom status {last?.CustomStatus}, output {last?.Output}, failure {last?.FailureDetails?.ErrorMessage}");
		return last!;
	}

	public Task<WorkflowSnapshot> UntilStatusAsync(string instanceId, WorkflowStatus status) => UntilAsync(instanceId, state => state.Status == status);

	/// <summary>Waits until the instance says it is at a stage; its custom status is the JSON of that text.</summary>
	public Task<WorkflowSnapshot> UntilStageAsync(string instanceId, string stage)
		=> UntilAsync(instanceId, state => state.CustomStatus?.Contains(stage, StringComparison.Ordinal) == true);

	/// <summary>Waits for the instance to complete and reads what it answered.</summary>
	public async Task<TResult> ResultAsync<TResult>(string instanceId)
	{
		WorkflowSnapshot state = await UntilAsync(instanceId, static state => state.Status.IsTerminal()).ConfigureAwait(false);
		Assert.True(state.Status == WorkflowStatus.Completed, $"{instanceId} ended {state.Status}: {state.FailureDetails?.ErrorMessage}");

		return (TResult)JsonPayloadSerializer.Default.Deserialize(state.Output, typeof(TResult))!;
	}

	/// <summary>The sub-workflows of an instance, once there are as many as asked for.</summary>
	public async Task<IReadOnlyList<WorkflowInstanceResponse>> ChildrenAsync(string instanceId, int count)
	{
		Stopwatch waited = Stopwatch.StartNew();
		IReadOnlyList<WorkflowInstanceResponse> children = [];
		while (waited.Elapsed < _limit)
		{
			using ApiResponse<WorkflowPageResponse> page = await Api.ListChildWorkflowsAsync(Hub, instanceId, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false);
			children = page.Content?.Instances ?? [];
			if (children.Count >= count)
			{
				return children;
			}

			await Task.Delay(100, TestContext.Current.CancellationToken).ConfigureAwait(false);
		}

		Assert.Fail($"{instanceId} has {children.Count} sub-workflows, not {count}.");
		return children;
	}

	public void Dispose() => _http.Dispose();
}

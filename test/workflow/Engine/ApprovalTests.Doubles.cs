// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class ApprovalTests
{
	private static async Task<WorkflowCheckpointRequest> RunAsync(
		WorkflowWorkItem workItem,
		WorkflowDefinition definition,
		Action<WorkflowDispatcher>? configure = null,
		bool supportsApprovals = true,
		TimeProvider? timeProvider = null)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource<WorkflowCheckpointRequest> checkpointed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RegisteredInstanceCatalog<WorkflowDefinition> catalog = new();
		catalog.Add(new InstanceFactory<WorkflowDefinition>("TestWorkflow", version: null, _ => definition));
		int served = 0;
		using WorkflowDispatcher dispatcher = new(
			"approvals",
			(_, _) => Task.FromResult<WorkflowWorkItem?>(Interlocked.Exchange(ref served, 1) == 0 ? workItem : null),
			request =>
			{
				checkpointed.TrySetResult(request);
				return Task.CompletedTask;
			},
			catalog)
		{
			SupportsApprovals = supportsApprovals,
			TimeProvider = timeProvider ?? TimeProvider.System,
		};
		configure?.Invoke(dispatcher);

		await dispatcher.StartAsync(ct).ConfigureAwait(false);
		WorkflowCheckpointRequest result = await checkpointed.Task.WaitAsync(_assertionTimeout, ct).ConfigureAwait(false);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(false);

		return result;
	}

	/// <summary>
	/// Asks for an approval through a real dispatcher, opens it in an in-memory store through the real binding, lets the
	/// clock pass its expiry and takes the engine's timeout, which answers the workflow and records the approval as timed out.
	/// </summary>
	private static async Task<(InMemoryWorkflowApprovalStore Store, WorkflowApprovalRequest Approval, OffsetTimeProvider Clock)> OpenAndTimeOutThroughTheEngineAsync()
	{
		OffsetTimeProvider clock = new();
		InMemoryWorkflowApprovalStore store = new() { TimeProvider = clock };
		ScriptedWorkflowDefinition definition = WaitingWorkflow();
		WorkflowCheckpointRequest requested = await RunAsync(Start(), definition, timeProvider: clock).ConfigureAwait(false);
		store.ApplyCheckpoint(await CheckpointThroughTheBindingAsync(requested).ConfigureAwait(false));
		WorkflowApprovalRequest approval = Assert.Single(requested.OpenedApprovals);

		// Nothing is due while the approval is open.
		Assert.Empty(store.TakeDueMessages());

		clock.Advance(_oneHour + TimeSpan.FromMinutes(1));
		WorkflowMessage timeout = Assert.IsType<WorkflowMessage>(JsonPayloadSerializer.Default.Deserialize(Assert.Single(store.TakeDueMessages()).Payload, typeof(WorkflowMessage)));
		WorkflowCheckpointRequest timedOut = await RunAsync(NextTurn(requested, timeout), definition, timeProvider: clock).ConfigureAwait(false);
		Assert.Equal(nameof(ApprovalDecision.TimeOut), Assert.Single(timedOut.ReplayState.NewEvents.OfType<ExecutionCompletedRecord>()).Result);
		Assert.Equal(WorkflowApprovalStatus.TimedOut, (await store.GetApprovalAsync(approval.ApprovalId).ConfigureAwait(false))!.Status);

		return (store, approval, clock);
	}

	private static async Task<WorkflowStoreCheckpoint> CheckpointThroughTheBindingAsync(WorkflowCheckpointRequest request)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedApprovalWorkflowStore store = new();

		await new WorkflowStoreBinding(store).CheckpointAsync(request, ct).ConfigureAwait(false);

		return await store.CheckpointFor(request.WorkItem.InstanceId).WaitAsync(_assertionTimeout, ct).ConfigureAwait(false);
	}

	/// <summary>A clock that runs with the system's and can be moved forward, so that an expiry passes without a wait.</summary>
	private sealed class OffsetTimeProvider : TimeProvider
	{
		private long _offsetTicks;

		public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + TimeSpan.FromTicks(Interlocked.Read(ref _offsetTicks));

		public void Advance(TimeSpan by) => Interlocked.Add(ref _offsetTicks, by.Ticks);
	}

	/// <summary>A gate that records what it was told, and when it was told a close.</summary>
	private sealed class RecordingGate : IWorkflowApprovalGate
	{
		public ConcurrentQueue<string> Calls { get; } = new();

		public ConcurrentQueue<WorkflowApproval> Closed { get; } = new();

		public TaskCompletionSource ClosedSeen { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task OpenAsync(WorkflowApprovalRequest approval, CancellationToken cancellationToken = default)
		{
			Calls.Enqueue($"open {approval.ApprovalId}");
			return Task.CompletedTask;
		}

		public Task CloseAsync(WorkflowApproval approval, CancellationToken cancellationToken = default)
		{
			Calls.Enqueue($"close {approval.Request.ApprovalId} {approval.Status}");
			Closed.Enqueue(approval);
			ClosedSeen.TrySetResult();
			return Task.CompletedTask;
		}
	}

	private sealed class ScriptedWorkflowDefinition(Func<WorkflowRunContext, string?, Task<string?>> execute) : WorkflowDefinition
	{
		public override Task<string?> Execute(WorkflowRunContext context, string? input) => execute(context, input);
	}

	/// <summary>A run context written before approvals existed: it overrides every abstract member and nothing more.</summary>
	private sealed class BareRunContext : WorkflowRunContext
	{
		public override WorkflowInstanceId Instance => _instance;

		public override bool IsReplaying => false;

		public override DateTime CurrentUtcDateTime => DateTime.UnixEpoch;

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, params object?[] parameters) => throw new NotSupportedException();

		public override Task<TResult> ScheduleStep<TResult>(string name, string? version, StepScheduleOptions options, params object?[] parameters) => throw new NotSupportedException();

		public override Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input) => throw new NotSupportedException();

		public override Task<T> CreateTimer<T>(DateTime fireAt, T state, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public override Task<T> ReceiveEvent<T>(string name, TimeSpan? timeout = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public override void SendEvent(string instanceId, string eventName, object? eventData, DateTime? deliverAt = null) => throw new NotSupportedException();

		public override string GetVersion(string versionKey, string currentVersion) => throw new NotSupportedException();

		public override void SetDeadline(DateTime deadline) => throw new NotSupportedException();

		public override Task<TResult> CallEntity<TResult>(string instanceId, string operationName, object? input) => throw new NotSupportedException();

		public override Task<IAsyncDisposable> LockEntities(IReadOnlyList<string> instanceIds) => throw new NotSupportedException();

		public override void ContinueAsNew(object? input, string? newVersion = null, bool carryUnreceivedEvents = false, bool carryVersions = false) => throw new NotSupportedException();

		public override Guid NewGuid() => throw new NotSupportedException();
	}
}

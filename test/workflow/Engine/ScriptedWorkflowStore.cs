// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// A store that serves a scripted set of claims and records everything the engine writes back, so a real
/// <see cref="WorkflowWorker"/> can be run through one workflow turn, step or entity batch without a database.
/// </summary>
/// <remarks>
/// Claims are served once, by pool: workflow claims to the workflow dispatcher, entity claims to the entity
/// dispatcher, step claims to the step dispatcher. An empty pool waits briefly before reporting nothing available,
/// so an idle pump does not spin. Everything else on the contract throws, because no test using this store should
/// reach it.
/// </remarks>
internal class ScriptedWorkflowStore : IWorkflowStore
{
	private static readonly TimeSpan _idleDelay = TimeSpan.FromMilliseconds(20);

	private readonly ConcurrentQueue<WorkflowClaim> _workflowClaims = new();

	private readonly ConcurrentQueue<WorkflowClaim> _entityClaims = new();

	private readonly ConcurrentQueue<StepClaim> _stepClaims = new();

	private readonly ConcurrentDictionary<string, TaskCompletionSource<WorkflowStoreCheckpoint>> _checkpoints = new(StringComparer.Ordinal);

	private readonly ConcurrentDictionary<string, TaskCompletionSource<StepCompletion>> _completions = new(StringComparer.Ordinal);

	private readonly TaskCompletionSource<WorkflowQuery> _firstCount = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Gets a task that completes with the query of the first count asked of the store.</summary>
	public Task<WorkflowQuery> FirstCount => _firstCount.Task;

	/// <summary>Gets the history <see cref="GetHistoryEventsAsync"/> returns for any instance.</summary>
	public IReadOnlyList<WorkflowHistoryEnvelope> History { get; set; } = [];

	/// <summary>Gets every start request a client wrote.</summary>
	public ConcurrentQueue<CreateWorkflowRequest> Created { get; } = new();

	/// <summary>Gets every message a client sent to an existing instance.</summary>
	public ConcurrentQueue<WorkflowOutboundMessage> Sent { get; } = new();

	/// <inheritdoc/>
	public string HubName => "scripted-hub";

	/// <summary>Queues a claim for the workflow dispatcher.</summary>
	/// <param name="claim">The claim to serve once.</param>
	public void EnqueueWorkflow(WorkflowClaim claim) => _workflowClaims.Enqueue(claim);

	/// <summary>Queues a claim for the entity dispatcher.</summary>
	/// <param name="claim">The claim to serve once.</param>
	public void EnqueueEntity(WorkflowClaim claim) => _entityClaims.Enqueue(claim);

	/// <summary>Queues a claim for the step dispatcher.</summary>
	/// <param name="claim">The claim to serve once.</param>
	public void EnqueueStep(StepClaim claim) => _stepClaims.Enqueue(claim);

	/// <summary>Gets a task that completes with the checkpoint written for an instance.</summary>
	/// <param name="instanceId">The instance whose checkpoint to wait for.</param>
	/// <returns>The checkpoint, once the engine writes it.</returns>
	public Task<WorkflowStoreCheckpoint> CheckpointFor(string instanceId)
		=> _checkpoints.GetOrAdd(instanceId, static _ => new TaskCompletionSource<WorkflowStoreCheckpoint>(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

	/// <summary>Gets a task that completes with the completion written for a step message.</summary>
	/// <param name="messageId">The claimed step message's id.</param>
	/// <returns>The completion, once the engine writes it.</returns>
	public Task<StepCompletion> CompletionFor(string messageId)
		=> _completions.GetOrAdd(messageId, static _ => new TaskCompletionSource<StepCompletion>(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

	/// <inheritdoc/>
	public async Task<WorkflowClaim?> TryClaimWorkflowAsync(WorkflowWorkItemKind kind, TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
	{
		ConcurrentQueue<WorkflowClaim> pool = kind == WorkflowWorkItemKind.Entity ? _entityClaims : _workflowClaims;
		if (pool.TryDequeue(out WorkflowClaim? claim))
		{
			return claim;
		}

		await IdleAsync(cancellationToken).ConfigureAwait(false);
		return null;
	}

	/// <inheritdoc/>
	public async Task<StepClaim?> TryClaimStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
	{
		if (_stepClaims.TryDequeue(out StepClaim? claim))
		{
			return claim;
		}

		await IdleAsync(cancellationToken).ConfigureAwait(false);
		return null;
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken = default)
		=> Task.FromResult(History);

	/// <inheritdoc/>
	public virtual Task CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default)
	{
		_checkpoints.GetOrAdd(checkpoint.InstanceId, static _ => new TaskCompletionSource<WorkflowStoreCheckpoint>(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult(checkpoint);
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task CompleteStepAsync(StepCompletion completion, CancellationToken cancellationToken = default)
	{
		_completions.GetOrAdd(completion.MessageId, static _ => new TaskCompletionSource<StepCompletion>(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult(completion);
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task CreateWorkflowAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default)
	{
		Created.Enqueue(request);
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task SendMessagesAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default)
	{
		foreach (WorkflowOutboundMessage message in messages)
		{
			Sent.Enqueue(message);
		}

		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task<DateTime> RenewWorkflowLockAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
		=> Task.FromResult(DateTime.UtcNow.AddMinutes(10));

	/// <inheritdoc/>
	public Task<DateTime> RenewStepLockAsync(string messageId, string lockToken, CancellationToken cancellationToken = default)
		=> Task.FromResult(DateTime.UtcNow.AddMinutes(10));

	/// <inheritdoc/>
	public Task AbandonWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => Task.CompletedTask;

	/// <inheritdoc/>
	public Task ReleaseWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default) => Task.CompletedTask;

	/// <inheritdoc/>
	public Task AbandonStepAsync(string messageId, string lockToken, CancellationToken cancellationToken = default) => Task.CompletedTask;

	/// <inheritdoc/>
	public Task<WorkflowSnapshot?> GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<IReadOnlyList<WorkflowSnapshot>> GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task<WorkflowCountResult> CountAsync(WorkflowQuery query, CancellationToken cancellationToken = default)
	{
		_firstCount.TrySetResult(query);
		return Task.FromResult(new WorkflowCountResult { CountsByStatus = new Dictionary<WorkflowStatus, long>() });
	}

	/// <inheritdoc/>
	public Task<WorkflowPurgeResult> PurgeInstancesAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task CreateIfNotExistsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task DeleteAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task StartAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

	/// <inheritdoc/>
	public Task StopAsync(bool isForced, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	private static async Task IdleAsync(CancellationToken cancellationToken)
	{
		try
		{
			await Task.Delay(_idleDelay, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			// The pump is stopping; reporting "nothing available" is what lets it drain.
		}
	}
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The workflow store that keeps a task hub in process memory.
/// </summary>
/// <remarks>Every operation throws <see cref="NotImplementedException"/>: the behaviour is not written yet.</remarks>
/// <param name="options">The options of the store.</param>
internal sealed class InMemoryWorkflowStore(InMemoryWorkflowStoreOptions options) : IWorkflowStore
{
	/// <inheritdoc />
	public string HubName => options.HubName;

	/// <inheritdoc />
	public Task CreateIfNotExistsAsync(CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task DeleteAsync(CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task StartAsync(CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task StopAsync(bool isForced, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task CreateWorkflowAsync(CreateWorkflowRequest request, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task CheckpointWorkflowAsync(WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task CompleteStepAsync(StepCompletion completion, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<WorkflowClaim?> TryClaimWorkflowAsync(WorkflowWorkItemKind kind, TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<DateTime> RenewWorkflowLockAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task AbandonWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task ReleaseWorkflowAsync(string instanceId, string lockToken, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<StepClaim?> TryClaimStepAsync(TimeSpan receiveTimeout, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<DateTime> RenewStepLockAsync(string messageId, string lockToken, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task AbandonStepAsync(string messageId, string lockToken, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task SendMessagesAsync(IReadOnlyList<WorkflowOutboundMessage> messages, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<WorkflowSnapshot?> GetWorkflowStateAsync(string instanceId, string? executionId, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<IReadOnlyList<WorkflowSnapshot>> GetAllExecutionStatesAsync(string instanceId, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<IReadOnlyList<WorkflowHistoryEnvelope>> GetHistoryEventsAsync(string instanceId, string executionId, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<WorkflowQueryResult> QueryAsync(WorkflowQuery query, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<WorkflowCountResult> CountAsync(WorkflowQuery query, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<WorkflowPurgeResult> PurgeInstancesAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}

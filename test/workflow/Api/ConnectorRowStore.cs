// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>A store that holds one valid connector version and one live worker that runs connectors, and counts the writes.</summary>
internal sealed class ConnectorRowStore : FakeWorkflowStore, IWorkflowConnectorPublishingStore, IWorkflowWorkerRegistry
{
	private static readonly WorkflowConnectorVersion _row = new()
	{
		Name = "crm",
		Version = 1,
		Status = WorkflowConnectorStatus.Active,
		Sha256 = WorkflowConnectorVersion.ComputeSha256(ConnectorTestHost.Document()),
		Document = ConnectorTestHost.Document(),
		CreatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
		UpdatedAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
	};

	/// <summary>Gets how often a publication or a status change reached the store.</summary>
	public int Writes { get; private set; }

	/// <summary>Gets or sets the document a read of the version returns, under the hash of the one the row was made with.</summary>
	public string Document { get; set; } = ConnectorTestHost.Document();

	/// <summary>Gets what a read of the worker registry throws instead of answering.</summary>
	public Exception? RegistryFailure { get; init; }

	public Task<WorkflowConnectorVersion?> GetConnectorAsync(string name, int version, string? knownSha256 = null, CancellationToken cancellationToken = default)
		=> Task.FromResult(name == _row.Name && version == _row.Version ? _row with { Document = Document } : null);

	public Task<IReadOnlyList<WorkflowConnectorVersion>> ListConnectorsAsync(CancellationToken cancellationToken = default)
		=> Task.FromResult<IReadOnlyList<WorkflowConnectorVersion>>([_row with { Document = null }]);

	public Task<WorkflowConnectorVersion> PublishConnectorAsync(WorkflowConnectorPublication publication, string? actor, CancellationToken cancellationToken = default)
	{
		Writes++;
		return Task.FromResult(_row with { Version = publication.Version, Document = null });
	}

	public Task<WorkflowConnectorVersion?> SetConnectorStatusAsync(string name, int version, WorkflowConnectorStatus status, string? actor, CancellationToken cancellationToken = default)
	{
		Writes++;
		return Task.FromResult<WorkflowConnectorVersion?>(_row with { Status = status, Document = null });
	}

	public Task RegisterWorkerAsync(WorkflowWorkerRegistration registration, CancellationToken cancellationToken = default) => Task.CompletedTask;

	public Task<bool> HeartbeatWorkerAsync(string workerId, CancellationToken cancellationToken = default) => Task.FromResult(true);

	public Task RemoveWorkerAsync(string workerId, CancellationToken cancellationToken = default) => Task.CompletedTask;

	public Task<IReadOnlyList<WorkflowWorkerInfo>?> ListWorkersAsync(CancellationToken cancellationToken = default)
		=> RegistryFailure is not null ? Task.FromException<IReadOnlyList<WorkflowWorkerInfo>?>(RegistryFailure) : Task.FromResult<IReadOnlyList<WorkflowWorkerInfo>?>(
		[
			FakeWorkerRegistryWorkflowStore.Worker("w-1", definitions: [new WorkflowDefinitionDescriptor
			{
				Kind = WorkflowDefinitionKind.Workflow,
				Name = WorkflowPublishedSteps.TEST_WORKFLOW_NAME,
				Version = WorkflowPublishedSteps.TEST_WORKFLOW_VERSION,
			}]),
		]);
}

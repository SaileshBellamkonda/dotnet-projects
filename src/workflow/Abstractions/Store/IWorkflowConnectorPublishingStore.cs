// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>Publishes the connectors of a task hub and moves their status.</summary>
/// <remarks>
/// <para>
/// A published definition decides what a worker sends through a connection, so only a host that has checked who asks
/// hands this facet out. No store that a worker reaches over the network implements it.
/// </para>
/// <para>
/// <strong>A version is immutable.</strong> Nothing changes the document of a stored version, and nothing removes a
/// version except deleting its hub.
/// </para>
/// </remarks>
public interface IWorkflowConnectorPublishingStore : IWorkflowConnectorStore
{
	/// <summary>Stores a new version, which starts as <see cref="WorkflowConnectorStatus.Active"/>.</summary>
	/// <param name="publication">The version and the room the hub has for it.</param>
	/// <param name="actor">Who publishes it, or <see langword="null"/> when nobody is named.</param>
	/// <param name="cancellationToken">A token to observe while storing.</param>
	/// <returns>A task completing with the stored version, without its document.</returns>
	/// <remarks>
	/// The limits are checked and the version is inserted as one step, so that two publishers cannot pass a limit
	/// together. A version that exists is reported as such even when the hub is full.
	/// </remarks>
	/// <exception cref="ArgumentException"><see cref="WorkflowConnectorLimits.Validate"/> finds fault with <paramref name="publication"/>.</exception>
	/// <exception cref="Exceptions.WorkflowConnectorAlreadyExistsException">The hub already holds this name and version.</exception>
	/// <exception cref="Exceptions.WorkflowConnectorLimitExceededException">
	/// The hub holds <see cref="WorkflowConnectorLimits.MAX_VERSIONS_PER_HUB"/> versions, or the active versions and this
	/// one would have more steps or schema bytes than the publication allows.
	/// </exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<WorkflowConnectorVersion> PublishConnectorAsync(WorkflowConnectorPublication publication, string? actor, CancellationToken cancellationToken = default);

	/// <summary>Moves a version to a later status.</summary>
	/// <param name="name">The name of the connector.</param>
	/// <param name="version">The version.</param>
	/// <param name="status">The status to move to. The status the version already has changes nothing.</param>
	/// <param name="actor">Who changes it, or <see langword="null"/> when nobody is named.</param>
	/// <param name="cancellationToken">A token to observe while storing.</param>
	/// <returns>
	/// A task completing with the version as it then is, without its document, or with <see langword="null"/> when the hub
	/// has no such version.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="status"/> is not a defined status.</exception>
	/// <exception cref="Exceptions.WorkflowConnectorStatusConflictException">The version would move back.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<WorkflowConnectorVersion?> SetConnectorStatusAsync(string name, int version, WorkflowConnectorStatus status, string? actor, CancellationToken cancellationToken = default);
}

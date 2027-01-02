// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>Reads the connectors published to a task hub.</summary>
/// <remarks>
/// <para>
/// An optional facet, like <see cref="IWorkflowScheduleStore"/>: a provider without it runs workflows exactly as one
/// with it. Writing is a facet of its own, <see cref="IWorkflowConnectorPublishingStore"/>, so that a store that serves
/// workers can offer them the reading alone.
/// </para>
/// <para>
/// <strong>Hub scope.</strong> Every member reads the connectors of the store's own task hub only. The same name and
/// version may exist in two hubs. Deleting a hub removes its connectors.
/// </para>
/// <para>
/// <strong>Failures.</strong> A <see cref="Exceptions.WorkflowStoreConfigurationException"/> means that the store
/// refuses access or cannot serve connectors, so another attempt fails the same way. Any other
/// <see cref="Exceptions.WorkflowStoreException"/> is worth another attempt.
/// </para>
/// </remarks>
public interface IWorkflowConnectorStore
{
	/// <summary>Reads one version of a connector, whatever its status.</summary>
	/// <param name="name">The name of the connector, compared by ordinal.</param>
	/// <param name="version">The version.</param>
	/// <param name="knownSha256">
	/// The <see cref="WorkflowConnectorVersion.Sha256"/> of a document the caller already holds, or
	/// <see langword="null"/>. When the version has that hash, its document is left out.
	/// </param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the version, or with <see langword="null"/> when the hub has no such version.</returns>
	/// <exception cref="Exceptions.WorkflowStoreConfigurationException">The store refuses access or cannot serve connectors.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<WorkflowConnectorVersion?> GetConnectorAsync(string name, int version, string? knownSha256 = null, CancellationToken cancellationToken = default);

	/// <summary>Lists every version of every connector of the hub, ordered by name, by ordinal, and then by version.</summary>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the versions, each without its document.</returns>
	/// <exception cref="Exceptions.WorkflowStoreConfigurationException">The store refuses access or cannot serve connectors.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<IReadOnlyList<WorkflowConnectorVersion>> ListConnectorsAsync(CancellationToken cancellationToken = default);
}

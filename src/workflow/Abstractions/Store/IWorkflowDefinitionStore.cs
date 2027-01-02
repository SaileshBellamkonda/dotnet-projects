// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>Reads the workflow definitions published to a task hub.</summary>
/// <remarks>
/// <para>
/// An optional facet of <see cref="IWorkflowStore"/>: one store serves one task hub, and a caller finds the facet with
/// <c>store is IWorkflowDefinitionStore</c>. Writing is a facet of its own,
/// <see cref="IWorkflowDefinitionPublishingStore"/>, so that a store that serves workers can offer them the reading alone.
/// </para>
/// <para>
/// <strong>Hub scope.</strong> Every member reads the definitions of the store's own task hub only. The same name and
/// version may exist in two hubs. Deleting a hub removes its definitions.
/// </para>
/// <para>
/// <strong>Failures.</strong> A <see cref="Exceptions.WorkflowStoreConfigurationException"/> means that the store
/// refuses access or cannot serve definitions, so another attempt fails the same way. Any other
/// <see cref="Exceptions.WorkflowStoreException"/> is worth another attempt.
/// </para>
/// </remarks>
public interface IWorkflowDefinitionStore
{
	/// <summary>Reads one version of a definition.</summary>
	/// <param name="name">The name of the definition, compared by ordinal.</param>
	/// <param name="version">
	/// The version, which is returned whether or not it is retired, or <see langword="null"/> for the latest version that is
	/// not retired.
	/// </param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the version, or with <see langword="null"/> when the hub has no such version.</returns>
	/// <exception cref="Exceptions.WorkflowStoreConfigurationException">The store refuses access or cannot serve definitions.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<WorkflowDefinitionVersion?> GetDefinitionAsync(string name, int? version = null, CancellationToken cancellationToken = default);

	/// <summary>Lists every version of every definition of the hub, ordered by name, by ordinal, and then by version.</summary>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the versions, each without its source text and document.</returns>
	/// <exception cref="Exceptions.WorkflowStoreConfigurationException">The store refuses access or cannot serve definitions.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<IReadOnlyList<WorkflowDefinitionVersion>> ListDefinitionsAsync(CancellationToken cancellationToken = default);
}

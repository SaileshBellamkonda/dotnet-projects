// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>Publishes and retires the workflow definitions of a task hub.</summary>
/// <remarks>
/// <para>
/// A published definition decides which steps run, so only a host that has checked who asks hands this facet out. The
/// store does not check the document.
/// </para>
/// <para>
/// <strong>A version is immutable.</strong> Nothing changes the source text or the document of a stored version, and
/// nothing removes a version except deleting its hub.
/// </para>
/// </remarks>
public interface IWorkflowDefinitionPublishingStore : IWorkflowDefinitionStore
{
	/// <summary>Stores a new version. The store assigns the next version of the name, from 1.</summary>
	/// <param name="name">The name of the definition.</param>
	/// <param name="source">The text that was published.</param>
	/// <param name="sourceFormat">The format of <paramref name="source"/>.</param>
	/// <param name="document">The canonical JSON of the definition, whose hash the store keeps with it.</param>
	/// <param name="actor">Who publishes it, or <see langword="null"/> when nobody is named.</param>
	/// <param name="cancellationToken">A token to observe while storing.</param>
	/// <returns>A task completing with the stored version, without its source text and document.</returns>
	/// <exception cref="ArgumentException"><paramref name="name"/>, <paramref name="source"/> or <paramref name="document"/> is empty.</exception>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<WorkflowDefinitionVersion> PublishDefinitionAsync(string name, string source, WorkflowDefinitionSourceFormat sourceFormat, string document, string? actor, CancellationToken cancellationToken = default);

	/// <summary>Retires a version. Only <see cref="WorkflowDefinitionVersion.RetiredAt"/> changes.</summary>
	/// <param name="name">The name of the definition.</param>
	/// <param name="version">The version.</param>
	/// <param name="actor">Who retires it, or <see langword="null"/> when nobody is named.</param>
	/// <param name="cancellationToken">A token to observe while storing.</param>
	/// <returns>
	/// A task completing with the version as it then is, without its source text and document, or with
	/// <see langword="null"/> when the hub has no such version. A version that is already retired keeps its time.
	/// </returns>
	/// <exception cref="Exceptions.WorkflowStoreException">The underlying store call failed.</exception>
	Task<WorkflowDefinitionVersion?> RetireDefinitionAsync(string name, int version, string? actor, CancellationToken cancellationToken = default);
}

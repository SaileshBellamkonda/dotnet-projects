// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.ApiKeys;

/// <summary>
/// An API key store whose keys can be limited to workflow names.
/// </summary>
/// <remarks>
/// Optional: a store that implements only <see cref="IWorkflowApiKeyStore"/> keeps working, and every key it holds is
/// unrestricted. A store that implements this one holds the patterns with each key and returns them in
/// <see cref="ApiKeyCreated.WorkflowNames"/> and <see cref="ApiKeyMetadata.WorkflowNames"/>.
/// <para>
/// <strong><see cref="IWorkflowApiKeyStore.ValidateKeyAsync"/> of such a store must not match a restricted key.</strong>
/// It returns scopes alone, so a caller using it would drop the restriction. A restricted key is validated only through
/// <see cref="ValidateKeyGrantAsync"/>.
/// </para>
/// </remarks>
public interface IWorkflowNamedApiKeyStore : IWorkflowApiKeyStore
{
	/// <summary>Creates a new API key for a hub, scoped to the given policies and limited to the given workflow names.</summary>
	/// <param name="hubName">The hub this key authorizes.</param>
	/// <param name="name">An operator-facing label for the key.</param>
	/// <param name="scopes">The space-delimited scopes this key grants.</param>
	/// <param name="workflowNames">The name patterns, read as <see cref="WorkflowNamePatterns"/> describes. The single pattern <c>*</c> is no restriction; an empty list allows no name.</param>
	/// <param name="cancellationToken">A token to observe while creating the key.</param>
	/// <returns>The created key's metadata, including the raw key value, which is available only here.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="workflowNames"/> is <see langword="null"/>.</exception>
	Task<ApiKeyCreated> CreateKeyAsync(string hubName, string name, string scopes, IReadOnlyList<string> workflowNames, CancellationToken cancellationToken = default);

	/// <summary>Validates a presented key against a hub and returns what it grants.</summary>
	/// <param name="hubName">The hub the key must authorize.</param>
	/// <param name="presentedKey">The raw key value presented by the caller.</param>
	/// <param name="cancellationToken">A token to observe while validating.</param>
	/// <returns>The matched key's scopes and name patterns, restricted or not, or <see langword="null"/> if no active key for this hub matches.</returns>
	Task<ApiKeyGrant?> ValidateKeyGrantAsync(string hubName, string presentedKey, CancellationToken cancellationToken = default);
}

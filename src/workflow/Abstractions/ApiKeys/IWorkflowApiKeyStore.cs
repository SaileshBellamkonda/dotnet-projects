// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.ApiKeys;

/// <summary>
/// Issues and validates API keys that authorize a caller against one hub's store-plane REST surface.
/// </summary>
/// <remarks>
/// <strong>Independent of <see cref="Store.IWorkflowStore"/> by design, not an optional facet of it.</strong> A
/// deployment may run entirely without an implementation of this interface registered — the store plane still
/// authenticates against <c>WorkflowApiAuthenticationOptions.ApiKeys</c>'s statically configured keys either way —
/// so this is never folded into <see cref="Store.IWorkflowStore"/>'s own optional-capability composition the way
/// <see cref="Store.IWorkflowEntityStore"/>/<see cref="Store.IWorkAvailableSignal"/>/<see cref="Store.IWorkflowStoreMaintenance"/>
/// are. Its own backing storage is likewise independent of task-hub data — a separate table, not a new facet of
/// <see cref="Store.IWorkflowStateStore"/>.
/// <para>
/// A key always authorizes exactly one hub, matching the store plane's own <c>{taskHub}</c> addressing — there is
/// no cross-hub key.
/// </para>
/// </remarks>
public interface IWorkflowApiKeyStore
{
	/// <summary>Creates a new API key for a hub, scoped to the given policies.</summary>
	/// <param name="hubName">The hub this key authorizes.</param>
	/// <param name="name">An operator-facing label for the key.</param>
	/// <param name="scopes">The space-delimited scopes this key grants.</param>
	/// <param name="cancellationToken">A token to observe while creating the key.</param>
	/// <returns>The created key's metadata, including the raw key value — the only time it is ever available.</returns>
	Task<ApiKeyCreated> CreateKeyAsync(string hubName, string name, string scopes, CancellationToken cancellationToken = default);

	/// <summary>Revokes a key of one hub so it never authenticates again.</summary>
	/// <param name="hubName">The hub the key must belong to.</param>
	/// <param name="keyId">The key's ID.</param>
	/// <param name="cancellationToken">A token to observe while revoking.</param>
	/// <returns>A task that completes once the key is revoked.</returns>
	/// <exception cref="ApiKeyNotFoundException">The hub has no active key with that ID: unknown, already revoked, or another hub's.</exception>
	/// <remarks>A soft delete: the key's row is kept for audit purposes, only <c>IsActive</c> changes.</remarks>
	Task RevokeKeyAsync(string hubName, Guid keyId, CancellationToken cancellationToken = default);

	/// <summary>Lists every active key registered for a hub.</summary>
	/// <param name="hubName">The hub to list keys for.</param>
	/// <param name="cancellationToken">A token to observe while listing.</param>
	/// <returns>The hub's active keys, most recently created first. Never includes a key's hash or raw value.</returns>
	Task<IReadOnlyList<ApiKeyMetadata>> ListKeysAsync(string hubName, CancellationToken cancellationToken = default);

	/// <summary>Validates a presented key against a hub and returns the scopes it grants.</summary>
	/// <param name="hubName">The hub the key must authorize.</param>
	/// <param name="presentedKey">The raw key value presented by the caller.</param>
	/// <param name="cancellationToken">A token to observe while validating.</param>
	/// <returns>The matched key's space-delimited scopes, or <see langword="null"/> if no active key for this hub matches.</returns>
	Task<string?> ValidateKeyAsync(string hubName, string presentedKey, CancellationToken cancellationToken = default);
}

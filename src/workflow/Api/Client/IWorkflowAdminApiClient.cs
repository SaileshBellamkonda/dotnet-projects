// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>
/// Defines the HTTP client interface for the workflow REST API's admin plane: hubs, API keys and maintenance.
/// </summary>
/// <remarks>
/// <strong>Separate from <see cref="IWorkflowApiClient"/> because it is a separate trust boundary.</strong> A host maps
/// these routes only by choosing to (<c>MapWorkflowAdminApi</c>), and every one of them requires a bearer token carrying
/// <see cref="WorkflowApiPolicyNames.ADMIN"/>; an API key never satisfies it. Read
/// <see cref="EntrypointResponse.Features"/> for what a deployment offers: <see cref="WorkflowApiFeatureNames.ADMIN"/>,
/// <see cref="WorkflowApiFeatureNames.ADMIN_API_KEYS"/> and <see cref="WorkflowApiFeatureNames.ADMIN_MAINTENANCE"/>.
/// <para>
/// Every method returns <see cref="ApiResponse{T}"/> for the same reason <see cref="IWorkflowApiClient"/> does. Where
/// the plane is not mapped, every operation answers <c>404</c>, as an unknown hub does.
/// </para>
/// </remarks>
[Headers("Accept: application/json")]
public interface IWorkflowAdminApiClient
{
	/// <summary>Creates a task hub's backing resources if they do not already exist.</summary>
	/// <param name="taskHub">A configured task hub.</param>
	/// <param name="cancellationToken">A token to observe while creating.</param>
	/// <returns>A task completing with <c>204</c>, or a <c>404</c> response for a hub the API does not serve.</returns>
	[Post("/v1/api/{taskHub}/admin/create")]
	Task<ApiResponse<string>> CreateHubAsync(string taskHub, CancellationToken cancellationToken = default);

	/// <summary>Deletes a task hub's backing resources and everything in them, and revokes its API keys.</summary>
	/// <param name="taskHub">The task hub to delete.</param>
	/// <param name="cancellationToken">A token to observe while deleting.</param>
	/// <returns>A task completing with <c>204</c>, or a <c>404</c> response for a hub the API does not serve.</returns>
	/// <remarks>
	/// Unrecoverable. Waits for the long request timeout (<see cref="WorkflowApiClientOptions.LongRequestTimeout"/>): the API
	/// deletes everything the hub holds, from every table that keeps its data, in one call.
	/// </remarks>
	[Delete("/v1/api/{taskHub}/admin")]
	[Headers(WorkflowApiTimeoutHandler.LONG_REQUEST_MARKER)]
	Task<ApiResponse<string>> DeleteHubAsync(string taskHub, CancellationToken cancellationToken = default);

	/// <summary>Creates an API key for a task hub.</summary>
	/// <param name="taskHub">The task hub the key authorizes.</param>
	/// <param name="request">The key's label and scopes.</param>
	/// <param name="cancellationToken">A token to observe while creating.</param>
	/// <returns>A task completing with the key, or a <c>501</c> response when the deployment has no API-key store.</returns>
	/// <remarks>The raw key is in this response and nowhere else, ever.</remarks>
	[Post("/v1/api/{taskHub}/admin/keys")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<WorkflowApiKeyCreatedResponse>> CreateApiKeyAsync(
		string taskHub,
		[Body] CreateWorkflowApiKeyRequest request,
		CancellationToken cancellationToken = default);

	/// <summary>Lists a task hub's active API keys.</summary>
	/// <param name="taskHub">The task hub whose keys to list.</param>
	/// <param name="cancellationToken">A token to observe while listing.</param>
	/// <returns>A task completing with the keys, most recently created first, or a <c>501</c> response when the deployment has no API-key store.</returns>
	[Get("/v1/api/{taskHub}/admin/keys")]
	Task<ApiResponse<IReadOnlyList<WorkflowApiKeyResponse>>> ListApiKeysAsync(string taskHub, CancellationToken cancellationToken = default);

	/// <summary>Revokes an API key so it never authenticates again.</summary>
	/// <param name="taskHub">The task hub the request is addressed to.</param>
	/// <param name="keyId">The key to revoke.</param>
	/// <param name="cancellationToken">A token to observe while revoking.</param>
	/// <returns>A task completing with <c>204</c>, <c>404</c> when there is no such active key, or <c>501</c> without an API-key store.</returns>
	[Delete("/v1/api/{taskHub}/admin/keys/{keyId}")]
	Task<ApiResponse<string>> RevokeApiKeyAsync(string taskHub, Guid keyId, CancellationToken cancellationToken = default);

	/// <summary>Runs one round of store maintenance.</summary>
	/// <param name="taskHub">The task hub whose store runs the round.</param>
	/// <param name="cancellationToken">A token to observe while the round runs; canceling it stops the round.</param>
	/// <returns>
	/// A task completing with <c>204</c> once the round has run, <c>409</c> when another round is already running against the
	/// same storage, <c>500</c> with a problem body when the store may not remove an expired partition (the rest of the round
	/// has run), or <c>501</c> when the hub's store has no maintenance.
	/// </returns>
	/// <remarks>
	/// Partitioned storage is shared by every hub in the database, so a round reaches beyond <paramref name="taskHub"/>. The
	/// response arrives when the round ends, which on a large database can take longer than the client's default timeout, so
	/// it waits for the long request timeout (<see cref="WorkflowApiClientOptions.LongRequestTimeout"/>) instead.
	/// </remarks>
	[Post("/v1/api/{taskHub}/admin/maintenance")]
	[Headers(WorkflowApiTimeoutHandler.LONG_REQUEST_MARKER)]
	Task<ApiResponse<string>> RunMaintenanceAsync(string taskHub, CancellationToken cancellationToken = default);
}

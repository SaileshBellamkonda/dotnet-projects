// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

public partial interface IWorkflowApiClient
{
	/// <summary>Lists and searches durable entities.</summary>
	/// <param name="taskHub">The task hub to query.</param>
	/// <param name="instanceIdStartsWith">Restricts results to entity ids starting with this, e.g. <c>@counter@</c>.</param>
	/// <param name="includeState">Whether to return each entity's serialized state.</param>
	/// <param name="pageSize">Rows per page. The server clamps this.</param>
	/// <param name="continuationToken">The token from a prior page, or <see langword="null"/> for the first.</param>
	/// <param name="lockedOnly">
	/// <see langword="null"/> for every entity, <see langword="true"/> for locked entities only, or
	/// <see langword="false"/> for unlocked entities only.
	/// </param>
	/// <param name="includeTotal">
	/// Whether to count every entity the filter matches and return it in <c>X-Total-Count</c>. Answers <c>501</c> when
	/// the deployment's store cannot count them.
	/// </param>
	/// <param name="cancellationToken">A token to observe while querying.</param>
	/// <returns>A task completing with one page of entities.</returns>
	[Get("/v1/api/{taskHub}/entities")]
	Task<ApiResponse<EntityPageResponse>> ListEntitiesAsync(
		string taskHub,
		[Query] string? instanceIdStartsWith = null,
		[Query] bool? includeState = null,
		[Query] int? pageSize = null,
		[Query] string? continuationToken = null,
		[Query] bool? lockedOnly = null,
		[Query] bool? includeTotal = null,
		CancellationToken cancellationToken = default);

	/// <summary>Reads a durable entity's metadata and, optionally, its state.</summary>
	/// <param name="taskHub">The task hub holding the entity.</param>
	/// <param name="entityName">The entity's name. Must not contain <c>@</c>.</param>
	/// <param name="entityKey">The entity's key. May contain <c>/</c> and <c>@</c>.</param>
	/// <param name="includeState">Whether to return the entity's serialized state.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the entity, or a <c>404</c> response.</returns>
	/// <remarks>
	/// The key is unconstrained — only the name rejects <c>@</c> — so it may hold <c>/</c>, which travels as <c>%2F</c> and
	/// reads back as the same key; the API also reads a key sent with a plain <c>/</c> as the same key. A key of exactly
	/// <c>.</c> or <c>..</c>, or of exactly <c>backlog</c>, cannot be read. See the remarks of <see cref="IWorkflowApiClient"/> for what a proxy has to pass through.
	/// </remarks>
	[Get("/v1/api/{taskHub}/entities/{entityName}/{entityKey}")]
	Task<ApiResponse<EntityResponse>> GetEntityAsync(
		string taskHub,
		string entityName,
		string entityKey,
		[Query] bool? includeState = null,
		CancellationToken cancellationToken = default);

	/// <summary>Lists the raw messages queued against a durable entity, oldest first. A peek, not a claim.</summary>
	/// <param name="taskHub">The task hub holding the entity.</param>
	/// <param name="entityName">The entity's name. Must not contain <c>@</c>.</param>
	/// <param name="entityKey">The entity's key. May contain <c>/</c> and <c>@</c>.</param>
	/// <param name="limit">The maximum number of messages to return.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the queued messages, or a <c>404</c> response if no such entity exists.</returns>
	[Get("/v1/api/{taskHub}/entities/{entityName}/backlog/{entityKey}")]
	Task<ApiResponse<IReadOnlyList<EntityBacklogMessageResponse>>> GetEntityBacklogAsync(
		string taskHub,
		string entityName,
		string entityKey,
		[Query] int? limit = null,
		CancellationToken cancellationToken = default);

	/// <summary>Reports which entities are cleanup candidates. Reports only; deletes or unlocks nothing.</summary>
	/// <param name="taskHub">The task hub to scan.</param>
	/// <param name="request">Which kinds of candidate to look for.</param>
	/// <param name="cancellationToken">A token to observe while scanning.</param>
	/// <returns>A task completing with the candidates found.</returns>
	/// <remarks>
	/// Waits for the long request timeout (<see cref="WorkflowApiClientOptions.LongRequestTimeout"/>): the scan goes through
	/// every entity of the hub and has no limit.
	/// </remarks>
	[Post("/v1/api/{taskHub}/entities/cleanup")]
	[Headers(WorkflowApiTimeoutHandler.LONG_REQUEST_MARKER)]
	Task<ApiResponse<EntityCleanupResponse>> ListEntitiesForCleanupAsync(
		string taskHub,
		[Body] EntityCleanupRequest request,
		CancellationToken cancellationToken = default);

	/// <summary>Deletes the entities the request names that currently match an empty-entity cleanup filter. Unrecoverable.</summary>
	/// <param name="taskHub">The task hub to clean up.</param>
	/// <param name="request">The empty entities to delete, which it must name.</param>
	/// <param name="cancellationToken">A token to observe while deleting.</param>
	/// <returns>A task completing with the entities actually deleted, or a <c>400</c> response if the request names none.</returns>
	/// <remarks>
	/// There is no request that deletes "every entity that qualifies": the API refuses one without the ids, and the
	/// reviewed ids come from a prior <see cref="ListEntitiesForCleanupAsync"/> scan. Waits for the long request timeout
	/// (<see cref="WorkflowApiClientOptions.LongRequestTimeout"/>): it locks and deletes the named entities from five tables.
	/// </remarks>
	[Post("/v1/api/{taskHub}/entities/cleanup/apply")]
	[Headers(WorkflowApiTimeoutHandler.LONG_REQUEST_MARKER)]
	Task<ApiResponse<EntityCleanupApplyResponse>> ApplyEntityCleanupAsync(
		string taskHub,
		[Body] EntityCleanupApplyRequest request,
		CancellationToken cancellationToken = default);

	/// <summary>Force-releases a durable entity's critical section, held by an instance that will never call the ordinary release path.</summary>
	/// <param name="taskHub">The task hub holding the entity.</param>
	/// <param name="entityName">The entity's name. Must not contain <c>@</c>.</param>
	/// <param name="entityKey">The entity's key. May contain <c>/</c> and <c>@</c>.</param>
	/// <param name="request">The reason, recorded in the entity's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task completing with <c>202</c> once queued, <c>404</c> if no such entity exists, or <c>400</c> if it is not currently locked.</returns>
	/// <remarks>Accepted, not applied: the entity may not have processed the release yet when this returns.</remarks>
	[Post("/v1/api/{taskHub}/entities/{entityName}/forceReleaseLock/{entityKey}")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> ForceReleaseEntityLockAsync(
		string taskHub,
		string entityName,
		string entityKey,
		[Body] ControlRequest request,
		CancellationToken cancellationToken = default);

	/// <summary>Signals a durable entity, creating it if it does not exist.</summary>
	/// <param name="taskHub">The task hub holding the entity.</param>
	/// <param name="entityName">The entity's registered name. Must not contain <c>@</c>.</param>
	/// <param name="entityKey">The entity's key. May contain <c>/</c> and <c>@</c>.</param>
	/// <param name="request">The operation, its input, and optionally the earliest delivery time.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>
	/// A task completing with <c>202</c> once queued; <c>400</c> for a bad name or no operation; or <c>501</c> when the
	/// deployment cannot signal entities.
	/// </returns>
	/// <remarks>Fire-and-forget: there is no reply, and an operation the entity does not know fails on the entity, not here.</remarks>
	[Post("/v1/api/{taskHub}/entities/{entityName}/signal/{entityKey}")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<string>> SignalEntityAsync(
		string taskHub,
		string entityName,
		string entityKey,
		[Body] SignalEntityRequest request,
		CancellationToken cancellationToken = default);

	/// <summary>Calls a durable entity, creating it if it does not exist, through an instance whose output is its reply.</summary>
	/// <param name="taskHub">The task hub holding the entity.</param>
	/// <param name="entityName">The entity's registered name. Must not contain <c>@</c>.</param>
	/// <param name="entityKey">The entity's key. May contain <c>/</c> and <c>@</c>.</param>
	/// <param name="request">The operation and its input.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>
	/// A task completing with <c>202</c> and the instance that makes the call; <c>400</c> for a bad name or no operation;
	/// <c>403</c> without both the <see cref="WorkflowApiPolicyNames.ENTITIES_SIGNAL"/> and the
	/// <see cref="WorkflowApiPolicyNames.WORKFLOWS_CREATE"/> scope; <c>404</c> for an unknown hub; or <c>501</c> when no
	/// healthy worker runs entity calls.
	/// </returns>
	/// <remarks>
	/// Poll <see cref="GetWorkflowAsync"/> until the instance finishes: its output is the reply, and it fails when the
	/// operation does.
	/// </remarks>
	[Post("/v1/api/{taskHub}/entities/{entityName}/call/{entityKey}")]
	[Headers("Content-Type: application/json")]
	Task<ApiResponse<StartWorkflowResponse>> CallEntityAsync(
		string taskHub,
		string entityName,
		string entityKey,
		[Body] CallEntityRequest request,
		CancellationToken cancellationToken = default);
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>
/// Maps the admin-plane endpoints onto a task-hub-scoped route group: the two <see cref="IWorkflowStoreLifecycle"/>
/// members — <c>CreateIfNotExistsAsync</c> and <c>DeleteAsync</c> — that provision and destroy a hub's backing
/// resources, API-key issuance/revocation/listing against an optionally registered <see cref="IWorkflowApiKeyStore"/>,
/// and one maintenance round of a store that implements <see cref="IWorkflowStoreMaintenance"/>. None of this is
/// exposed by the control or store plane.
/// </summary>
/// <remarks>
/// <strong>A third, narrower trust boundary than either <see cref="WorkflowEndpoints"/> or
/// <see cref="WorkflowStoreEndpoints"/>.</strong> A remote <c>IWorkflowStore</c> implementation (an
/// <c>HttpWorkflowStore</c>, say) still needs some way to satisfy those two SPI members without local access to
/// the backing system — that gap is what this file closes. It is deliberately not folded into the store plane:
/// a worker's ordinary store credential authorizes claiming and checkpointing work, not destroying a hub's
/// entire history or minting new credentials, so the two are gated by different policies
/// (<see cref="WorkflowApiPolicies.ADMIN"/> here, <see cref="WorkflowApiPolicies.STORE"/> there) and mapped
/// independently of both.
/// <para>
/// <strong>The API-key routes answer <c>501</c>, not <c>404</c>, when no <see cref="IWorkflowApiKeyStore"/> is
/// registered.</strong> Mirrors <see cref="WorkflowEndpoints"/>'s durable-entity facet check: a deployment that
/// never calls <c>AddPostgreSqlApiKeyStore</c> is a legitimate, supported shape (static keys only), not unfinished
/// work — and the task-hub existence check still runs first, so an unknown hub is never misreported as <c>501</c>.
/// </para>
/// </remarks>
internal static class WorkflowAdminEndpoints
{
	/// <summary>Maps every admin-plane endpoint under the task-hub group.</summary>
	/// <param name="group">The <c>{taskHub}</c>-scoped route group.</param>
	/// <returns>The group, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
	public static RouteGroupBuilder MapWorkflowAdminEndpoints(this RouteGroupBuilder group)
	{
		ArgumentNullException.ThrowIfNull(group);

		group.MapPost("/admin/create", static async Task<Results<NoContent, NotFound>> (
			HttpContext context,
			string taskHub,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveAdminStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			await store.CreateIfNotExistsAsync(cancellationToken).ConfigureAwait(false);
			return TypedResults.NoContent();
		})
		.WithName("CreateHub")
		.WithSummary("Creates this task hub's backing resources if they do not already exist.")
		.RequireAuthorization(WorkflowApiPolicies.ADMIN);

		group.MapDelete("/admin", static async Task<Results<NoContent, NotFound>> (
			HttpContext context,
			string taskHub,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveAdminStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			await store.DeleteAsync(cancellationToken).ConfigureAwait(false);

			// Revoke by the route segment explicitly, rather than relying solely on the store's own DeleteAsync.
			// A dynamic API key is issued and looked up by taskHub (see CreateApiKey/ListApiKeys above), but a
			// provider's own IWorkflowStore.HubName is a separately configurable value that need not match it --
			// so a provider whose internal cleanup keys off its own HubName could leave a route segment's keys
			// active. This is a best-effort pass over whatever keys ListKeysAsync(taskHub) reports right now, not
			// atomic with the store delete above.
			if (context.RequestServices.GetService<IWorkflowApiKeyStore>() is { } keyStore)
			{
				IReadOnlyList<ApiKeyMetadata> keys = await keyStore.ListKeysAsync(taskHub, cancellationToken).ConfigureAwait(false);
				foreach (ApiKeyMetadata key in keys)
				{
					try
					{
						await keyStore.RevokeKeyAsync(taskHub, key.Id, cancellationToken).ConfigureAwait(false);
					}
					catch (ApiKeyNotFoundException)
					{
						// Already gone -- another caller revoked it, or the store's own delete above already did.
					}
				}
			}

			return TypedResults.NoContent();
		})
		.WithName("DeleteHub")
		.WithSummary("Deletes this task hub's backing resources and everything in them, and revokes every API key registered for it. Unrecoverable.")
		.RequireAuthorization(WorkflowApiPolicies.ADMIN);

		group.MapPost("/admin/keys", static async Task<Results<Ok<ApiKeyCreated>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			CreateApiKeyRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveAdminStore(taskHub) is null)
			{
				return TypedResults.NotFound();
			}

			if (context.RequestServices.GetService<IWorkflowApiKeyStore>() is not { } keyStore)
			{
				return ApiKeySubsystemUnavailable();
			}

			if (request.WorkflowNames is null || IsUnrestrictedKeyRequest(request.WorkflowNames))
			{
				ApiKeyCreated unrestricted = await keyStore.CreateKeyAsync(taskHub, request.Name, request.Scopes, cancellationToken).ConfigureAwait(false);
				return TypedResults.Ok(unrestricted);
			}

			// Every refusal comes before the store is asked for anything, so a refused request leaves it unchanged.
			if (RefuseKeyNames(request.WorkflowNames, request.Scopes) is { } refusal)
			{
				return TypedResults.Problem(refusal, statusCode: StatusCodes.Status400BadRequest);
			}

			if (keyStore is not IWorkflowNamedApiKeyStore namedStore)
			{
				return TypedResults.Problem(
					"This deployment's API-key store does not keep workflow names, so it cannot create a key limited to some.",
					statusCode: StatusCodes.Status501NotImplemented);
			}

			// The names go as given: they are literal patterns, so nothing is trimmed, reordered or merged.
			ApiKeyCreated created = await namedStore.CreateKeyAsync(taskHub, request.Name, request.Scopes, request.WorkflowNames, cancellationToken).ConfigureAwait(false);
			return TypedResults.Ok(created);
		})
		.WithName("CreateApiKey")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Creates a new API key authorizing the store plane for this task hub. The raw key is returned exactly once, here.")
		.RequireAuthorization(WorkflowApiPolicies.ADMIN);

		group.MapDelete("/admin/keys/{keyId}", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			Guid keyId,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveAdminStore(taskHub) is null)
			{
				return TypedResults.NotFound();
			}

			if (context.RequestServices.GetService<IWorkflowApiKeyStore>() is not { } keyStore)
			{
				return ApiKeySubsystemUnavailable();
			}

			try
			{
				await keyStore.RevokeKeyAsync(taskHub, keyId, cancellationToken).ConfigureAwait(false);
				return TypedResults.NoContent();
			}
			catch (ApiKeyNotFoundException)
			{
				return TypedResults.NotFound();
			}
		})
		.WithName("RevokeApiKey")
		.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
		.WithSummary("Revokes an API key so it never authenticates again.")
		.RequireAuthorization(WorkflowApiPolicies.ADMIN);

		group.MapGet("/admin/keys", static async Task<Results<Ok<IReadOnlyList<ApiKeyMetadata>>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveAdminStore(taskHub) is null)
			{
				return TypedResults.NotFound();
			}

			if (context.RequestServices.GetService<IWorkflowApiKeyStore>() is not { } keyStore)
			{
				return ApiKeySubsystemUnavailable();
			}

			IReadOnlyList<ApiKeyMetadata> keys = await keyStore.ListKeysAsync(taskHub, cancellationToken).ConfigureAwait(false);
			return TypedResults.Ok(keys);
		})
		.WithName("ListApiKeys")
		.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
		.WithSummary("Lists every active API key registered for this task hub. Never returns a key's hash or raw value.")
		.RequireAuthorization(WorkflowApiPolicies.ADMIN);

		group.MapPost("/admin/maintenance", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveAdminStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowStoreMaintenance maintenance)
			{
				return TypedResults.Problem(
					"The configured store for this task hub does not implement store maintenance.",
					statusCode: StatusCodes.Status501NotImplemented);
			}

			bool ran;
			try
			{
				ran = await maintenance.RunMaintenanceAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (PartitionMaintenanceRefusedException)
			{
				// The exception's own text names database objects and the connection; the store has logged it.
				return TypedResults.Problem(
					"The partition step was refused: the role of the store's maintenance connection must be a member of goldbull_owner. The rest of the round ran.",
					statusCode: StatusCodes.Status500InternalServerError);
			}

			return ran
				? TypedResults.NoContent()
				: TypedResults.Problem(
					"A maintenance round is already running against this store's storage.",
					statusCode: StatusCodes.Status409Conflict);
		})
		.WithName("RunMaintenance")
		.ProducesProblemCodes([StatusCodes.Status409Conflict, StatusCodes.Status500InternalServerError, StatusCodes.Status501NotImplemented])
		.WithSummary("Runs one round of store maintenance for this task hub's store. Partitioned storage is shared by every hub in the database.")
		.RequireAuthorization(WorkflowApiPolicies.ADMIN);

		return group;
	}

	private static IWorkflowStore? ResolveAdminStore(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub);

	private const int MAX_KEY_NAMES = 64;
	private const int MAX_KEY_NAME_LENGTH = 256;

	private static bool IsUnrestrictedKeyRequest(IReadOnlyList<string> names)
		=> names.Count == 1 && string.Equals(names[0], "*", StringComparison.Ordinal);

	/// <summary>Gets why a list of names cannot go on a new key, or <see langword="null"/> when it can.</summary>
	/// <remarks>The same bounds the key store enforces, plus the two scopes a restricted key could never use.</remarks>
	private static string? RefuseKeyNames(IReadOnlyList<string> names, string scopes)
	{
		if (names.Count == 0)
		{
			return "A key limited to no names could do nothing. Omit the names for an unrestricted key.";
		}

		// The matcher reads any list holding a lone * as no restriction, so a key that lists * beside other names would behave
		// as unrestricted while looking restricted, and would be refused for the scopes only a restricted key may not hold.
		if (names.Count > 1 && names.Contains("*", StringComparer.Ordinal))
		{
			return "A list that contains * allows every name: send only *, or leave the names out.";
		}

		if (names.Count > MAX_KEY_NAMES)
		{
			return $"A key holds at most {MAX_KEY_NAMES} name patterns.";
		}

		foreach (string? pattern in names)
		{
			if (string.IsNullOrWhiteSpace(pattern))
			{
				return "A name pattern must not be empty or blank.";
			}

			if (pattern.EnumerateRunes().Count() > MAX_KEY_NAME_LENGTH)
			{
				return $"A name pattern holds at most {MAX_KEY_NAME_LENGTH} characters.";
			}
		}

		string[] granted = scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		if (granted.Contains(WorkflowApiPolicies.STORE, StringComparer.Ordinal) || granted.Contains(WorkflowApiPolicies.ADMIN, StringComparer.Ordinal))
		{
			return $"A key limited to some names cannot hold the '{WorkflowApiPolicies.STORE}' or '{WorkflowApiPolicies.ADMIN}' scope: those planes are refused to it.";
		}

		return null;
	}

	private static ProblemHttpResult ApiKeySubsystemUnavailable()
		=> TypedResults.Problem(
			"This deployment has not registered a dynamic API-key store (see AddPostgreSqlApiKeyStore).",
			statusCode: StatusCodes.Status501NotImplemented);
}

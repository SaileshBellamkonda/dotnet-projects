// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

internal static partial class WorkflowEndpoints
{
	private static void MapEntityReads(this RouteGroupBuilder group)
	{
		group.MapGet("/entities", static async Task<Results<Ok<EntityPageResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string? instanceIdStartsWith,
			bool? includeState,
			int? pageSize,
			string? continuationToken,
			bool? lockedOnly,
			bool? includeTotal,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveEntities(taskHub) is not { } store)
			{
				return context.HubExists(taskHub)
					? EntityFacetUnavailable()
					: TypedResults.NotFound();
			}

			// Refused before the page is read: a caller that asked for the total must not take its absence for zero.
			IWorkflowInsightsStore? insights = includeTotal == true ? context.ResolveInsights(taskHub) : null;
			if (includeTotal == true && insights is null)
			{
				return InsightsFacetUnavailable();
			}

			// The store filters before it pages, by the entity name and the execution name, so a store that does not say it
			// can is refused for a restricted caller.
			(bool canServe, IReadOnlyList<string>? allowedNamePatterns) = await context.ResolveNamePatternsAsync(taskHub, cancellationToken).ConfigureAwait(false);
			if (!canServe)
			{
				return NameFilteringUnavailable();
			}

			WorkflowEntityQuery query = new()
			{
				InstanceIdStartsWith = instanceIdStartsWith,
				IncludeState = includeState ?? false,
				PageSize = ClampPageSize(pageSize),
				ContinuationToken = continuationToken,
				LockedOnly = lockedOnly,
				AllowedNamePatterns = allowedNamePatterns,
			};

			WorkflowEntityQueryResult result = await store.QueryEntitiesAsync(query, cancellationToken).ConfigureAwait(false);

			if (insights is not null)
			{
				long total = await insights.CountEntitiesAsync(query, cancellationToken).ConfigureAwait(false);
				context.Response.Headers["X-Total-Count"] = total.ToString(CultureInfo.InvariantCulture);
			}

			return TypedResults.Ok(new EntityPageResponse
			{
				Entities = [.. result.Entities.Select(EntityResponse.From)],
				ContinuationToken = result.ContinuationToken,
			});
		})
		.WithName("ListEntities")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
		.WithSummary("Lists and searches durable entities in a task hub.")
		.RequireAuthorization(WorkflowApiPolicies.ENTITIES_READ);

		// Two segments, matching the Durable Functions convention. A caller-supplied name without the leading @ is
		// normalized server-side by Format, and the key may itself contain @, which is why the key is the last
		// segment and is taken verbatim.
		// CATCH-ALL on the key, not a single segment, so that a key holding a slash reaches the handler and is refused
		// with a 400 naming the key, not lost as a 404 that reads as "no such entity". A key may hold @ signs; the rest
		// of what it may hold is InstanceIdRule's.
		group.MapGet("/entities/{entityName}/{*entityKey}", static async Task<Results<Ok<EntityResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string entityName,
			string entityKey,
			bool? includeState,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveEntities(taskHub) is not { } store)
			{
				return context.HubExists(taskHub)
					? EntityFacetUnavailable()
					: TypedResults.NotFound();
			}

			if (RefuseEntityAddress(entityName, entityKey, out string name) is { } refusal)
			{
				return refusal;
			}

			// A name the caller may not see is answered as an entity that is not there, before the store is read.
			if (await IsEntityHiddenAsync(context, taskHub, name, entityKey, cancellationToken).ConfigureAwait(false))
			{
				return TypedResults.NotFound();
			}

			WorkflowEntityMetadata? entity = await store
				.GetEntityAsync(EntityInstanceId.Format(name, entityKey), includeState ?? true, cancellationToken)
				.ConfigureAwait(false);

			return entity is null
				? TypedResults.NotFound()
				: TypedResults.Ok(EntityResponse.From(entity));
		})
		.WithName("GetEntity")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Reads a durable entity's metadata and, optionally, its state.")
		.RequireAuthorization(WorkflowApiPolicies.ENTITIES_READ);

		// Route note: "backlog" sandwiched between name and key, exactly like forceReleaseLock below -
		// {*entityKey} must be the last segment in its own template, so it can't follow the key the way an
		// ordinary sub-resource route would. Unlike forceReleaseLock this shares GetEntity's own GET verb, so the
		// two templates genuinely overlap in shape - ASP.NET Core's routing precedence always prefers the more
		// specific literal segment ("backlog") over the catch-all at the same position, verified by
		// EntityBacklogTests rather than assumed.
		group.MapGet("/entities/{entityName}/backlog/{*entityKey}", static async Task<Results<Ok<IReadOnlyList<EntityBacklogMessageResponse>>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string entityName,
			string entityKey,
			int? limit,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveEntities(taskHub) is not { } store)
			{
				return context.HubExists(taskHub)
					? EntityFacetUnavailable()
					: TypedResults.NotFound();
			}

			if (RefuseEntityAddress(entityName, entityKey, out string name) is { } refusal)
			{
				return refusal;
			}

			if (await IsEntityHiddenAsync(context, taskHub, name, entityKey, cancellationToken).ConfigureAwait(false))
			{
				return TypedResults.NotFound();
			}

			string instanceId = EntityInstanceId.Format(name, entityKey);

			// The entity itself must exist: a 404 for a never-existed entity, not an always-200-empty-list that
			// can't distinguish "nothing pending" from "no such entity".
			WorkflowEntityMetadata? entity = await store.GetEntityAsync(instanceId, includeState: false, cancellationToken).ConfigureAwait(false);
			if (entity is null)
			{
				return TypedResults.NotFound();
			}

			IReadOnlyList<EntityBacklogMessageEnvelope> backlog = await store
				.ListEntityBacklogAsync(instanceId, ClampPageSize(limit), cancellationToken)
				.ConfigureAwait(false);

			return TypedResults.Ok<IReadOnlyList<EntityBacklogMessageResponse>>([.. backlog.Select(DescribeBacklogMessage)]);
		})
		.WithName("GetEntityBacklog")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Lists the raw messages queued against a durable entity.")
		.RequireAuthorization(WorkflowApiPolicies.ENTITIES_READ);

		group.MapPost("/entities/cleanup", static async Task<Results<Ok<EntityCleanupResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			EntityCleanupRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveEntities(taskHub) is not { } store)
			{
				return context.HubExists(taskHub)
					? EntityFacetUnavailable()
					: TypedResults.NotFound();
			}

			if (request is null)
			{
				return TypedResults.Problem("A cleanup request is required.", statusCode: StatusCodes.Status400BadRequest);
			}

			(bool canServe, IReadOnlyList<string>? allowedNamePatterns) = await context.ResolveNamePatternsAsync(taskHub, cancellationToken).ConfigureAwait(false);
			if (!canServe)
			{
				return NameFilteringUnavailable();
			}

			// The patterns never come from the body: the property is not read from JSON, and this replaces whatever it holds.
			EntityCleanupResult result = await store
				.ListEntitiesForCleanupAsync(request with { AllowedNamePatterns = allowedNamePatterns }, cancellationToken)
				.ConfigureAwait(false);

			return TypedResults.Ok(new EntityCleanupResponse
			{
				InstanceIdsWithOrphanedLocks = result.InstanceIdsWithOrphanedLocks,
				EmptyEntityInstanceIds = result.EmptyEntityInstanceIds,
			});
		})
		.WithName("ListEntitiesForCleanup")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Reports entities that are cleanup candidates. Reports only; deletes nothing.")
		.RequireAuthorization(WorkflowApiPolicies.ENTITIES_CLEAN);
	}

	/// <summary>Reports whether the entity at an address is one a restricted caller may not see.</summary>
	/// <returns>A task completing with <see langword="true"/> when the caller is restricted and the entity name is not allowed.</returns>
	/// <remarks>
	/// The name checked is the one parsed back out of the entity id the store will be asked for, so it is the very name the
	/// engine and the store see: an entity name holds no <c>@</c>, and a key may, so a key cannot pass for part of the name.
	/// </remarks>
	private static async Task<bool> IsEntityHiddenAsync(HttpContext context, string taskHub, string name, string entityKey, CancellationToken cancellationToken)
	{
		if (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is not { } patterns)
		{
			return false;
		}

		return !EntityInstanceId.TryParse(EntityInstanceId.Format(name, entityKey), out string? entityName, out _)
			|| !WorkflowNamePatterns.IsAllowed(patterns, entityName);
	}

	/// <summary>Maps entity writes: the one <see cref="IWorkflowEntityStore"/> exposes, and force-release.</summary>
	/// <remarks>
	/// A separate method from <see cref="MapEntityReads"/> rather than one more endpoint inside it, mirroring the
	/// <see cref="MapWorkflowReads"/>/<see cref="MapWorkflowControl"/> split, so a reader of the "reads" method
	/// never has to notice a write hiding among the queries.
	/// </remarks>
	private static void MapEntityControl(this RouteGroupBuilder group)
	{
		group.MapPost("/entities/cleanup/apply", static async Task<Results<Ok<EntityCleanupApplyResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			EntityCleanupApplyRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveEntities(taskHub) is not { } store)
			{
				return context.HubExists(taskHub)
					? EntityFacetUnavailable()
					: TypedResults.NotFound();
			}

			// The ids are the whole point of the request: with none, the store would be left to choose what to delete, and
			// "every entity that matches" is a choice no caller reviewed. Required at the model level too, so a body without
			// the property never reaches here; this refuses the ones that name it as null or as nothing.
			if (request?.InstanceIds is null)
			{
				return TypedResults.Problem("The ids of the entities to delete are required.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (request.InstanceIds.Count == 0)
			{
				return TypedResults.Problem("At least one id of an entity to delete is required.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (request.Limit is <= 0)
			{
				return TypedResults.Problem("Limit must be positive when supplied.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (request.InstanceIds.Any(string.IsNullOrWhiteSpace))
			{
				return TypedResults.Problem("An instance id to delete must not be empty.", statusCode: StatusCodes.Status400BadRequest);
			}

			(bool canServe, IReadOnlyList<string>? allowedNamePatterns) = await context.ResolveNamePatternsAsync(taskHub, cancellationToken).ConfigureAwait(false);
			if (!canServe)
			{
				return NameFilteringUnavailable();
			}

			// The patterns never come from the body: the property is not read from JSON, and this replaces whatever it holds.
			EntityCleanupApplyResult result = await store
				.ApplyEntityCleanupAsync(request with { AllowedNamePatterns = allowedNamePatterns }, cancellationToken)
				.ConfigureAwait(false);

			return TypedResults.Ok(new EntityCleanupApplyResponse { DeletedInstanceIds = result.DeletedInstanceIds });
		})
		.WithName("ApplyEntityCleanup")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Deletes the entities the request names that currently match an empty-entity cleanup filter. The ids are required. Unrecoverable.")
		.RequireAuthorization(WorkflowApiPolicies.ENTITIES_CLEAN);

		// Route note: {*entityKey} must be the last segment in its own pattern, so unlike a workflow control
		// route (`/workflows/{instanceId}/terminate`) the verb cannot follow the key; it sits between the name
		// and the key instead. A different HTTP method and an extra literal segment versus GetEntity's
		// `/entities/{entityName}/{*entityKey}` route, so there is no conflict.
		group.MapPost("/entities/{entityName}/forceReleaseLock/{*entityKey}", static async Task<Results<Accepted, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string entityName,
			string entityKey,
			ControlRequest? request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveEntities(taskHub) is not { } store)
			{
				return context.HubExists(taskHub)
					? EntityFacetUnavailable()
					: TypedResults.NotFound();
			}

			if (RefuseEntityAddress(entityName, entityKey, out string name) is { } refusal)
			{
				return refusal;
			}

			// A hidden entity answers what a missing one does, before the store is read or the client is called.
			if (await IsEntityHiddenAsync(context, taskHub, name, entityKey, cancellationToken).ConfigureAwait(false))
			{
				return TypedResults.NotFound();
			}

			string instanceId = EntityInstanceId.Format(name, entityKey);
			WorkflowEntityMetadata? entity = await store.GetEntityAsync(instanceId, includeState: false, cancellationToken).ConfigureAwait(false);
			if (entity is null)
			{
				return TypedResults.NotFound();
			}

			if (entity.LockedBy is not { } lockedBy)
			{
				return TypedResults.Problem($"Entity '{instanceId}' is not currently locked.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (context.ResolveClient(taskHub) is not { } client)
			{
				return TypedResults.NotFound();
			}

			await client.ForceReleaseEntityLockAsync(instanceId, lockedBy, request?.Reason ?? string.Empty, cancellationToken).ConfigureAwait(false);
			return TypedResults.Accepted(new Uri(EntityRouteFor(context, taskHub, name, entityKey), UriKind.Relative));
		})
		.WithName("ForceReleaseEntityLock")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Force-releases a durable entity's critical section, held by an instance that will never call the ordinary release path.")
		.RequireAuthorization(WorkflowApiPolicies.ENTITIES_CONTROL);

		group.MapEntitySignal();
		group.MapEntityCall();
	}
}

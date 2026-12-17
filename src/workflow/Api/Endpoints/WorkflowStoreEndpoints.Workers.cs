// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

internal static partial class WorkflowStoreEndpoints
{
	private static void MapWorkerEndpoints(this RouteGroupBuilder group)
	{
		group.MapPost("/store/workers/register", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowWorkerRegistration registration,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowWorkerRegistry registry)
			{
				return WorkerRegistryUnavailable();
			}

			// Refused here with a reason, rather than as a store failure.
			if (WorkflowWorkerRegistryLimits.Validate(registration) is { } problem)
			{
				return TypedResults.Problem(problem, statusCode: StatusCodes.Status400BadRequest);
			}

			await registry.RegisterWorkerAsync(registration, cancellationToken).ConfigureAwait(false);
			return TypedResults.NoContent();
		})
		.WithName("RegisterWorker")
		.WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(WorkflowWorkerRegistryLimits.MAX_REQUEST_BYTES))
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Records a worker and what it can run, replacing whatever is kept under its id.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/workers/heartbeat", static async Task<Results<Ok<WorkerHeartbeatResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkerIdRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowWorkerRegistry registry)
			{
				return WorkerRegistryUnavailable();
			}

			if (!WorkflowWorkerRegistryLimits.IsValidWorkerId(request.WorkerId))
			{
				return WorkerIdRefused();
			}

			bool known = await registry.HeartbeatWorkerAsync(request.WorkerId, cancellationToken).ConfigureAwait(false);
			return TypedResults.Ok(new WorkerHeartbeatResponse { Known = known });
		})
		.WithName("HeartbeatWorker")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Records that a registered worker is still there, and says whether it is registered.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/workers/remove", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkerIdRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowWorkerRegistry registry)
			{
				return WorkerRegistryUnavailable();
			}

			if (!WorkflowWorkerRegistryLimits.IsValidWorkerId(request.WorkerId))
			{
				return WorkerIdRefused();
			}

			await registry.RemoveWorkerAsync(request.WorkerId, cancellationToken).ConfigureAwait(false);
			return TypedResults.NoContent();
		})
		.WithName("RemoveWorker")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Forgets a worker.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapGet("/store/workers", static async Task<Results<Ok<IReadOnlyList<WorkflowWorkerInfo>>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			// A store that is itself a proxy says null when the one behind it keeps no registry.
			IReadOnlyList<WorkflowWorkerInfo>? workers = store is IWorkflowWorkerRegistry registry
				? await registry.ListWorkersAsync(cancellationToken).ConfigureAwait(false)
				: null;

			return workers is null ? WorkerRegistryUnavailable() : TypedResults.Ok(workers);
		})
		.WithName("ListWorkersOnStorePlane")
		.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
		.WithSummary("Lists the workers of a task hub, the stale ones included.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);
	}

	private static ProblemHttpResult WorkerRegistryUnavailable()
		=> TypedResults.Problem(
			"The configured store for this task hub does not implement the worker registry facet.",
			statusCode: StatusCodes.Status501NotImplemented);

	private static ProblemHttpResult WorkerIdRefused()
		=> TypedResults.Problem(
			$"A worker id needs from 1 to {WorkflowWorkerRegistryLimits.MAX_WORKER_ID_LENGTH} characters, none of them a control character.",
			statusCode: StatusCodes.Status400BadRequest);
}

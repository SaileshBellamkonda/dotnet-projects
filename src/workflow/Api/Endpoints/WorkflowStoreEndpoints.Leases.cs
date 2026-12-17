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
	private static void MapClaimEndpoints(this RouteGroupBuilder group)
	{
		group.MapPost("/store/claim/workflow", static async Task<Results<Ok<WorkflowClaim>, NoContent, NotFound>> (
			HttpContext context,
			string taskHub,
			ClaimWorkflowRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			WorkflowClaim? claim = await store.TryClaimWorkflowAsync(request.Kind, ClampReceiveTimeout(request.ReceiveTimeout), cancellationToken).ConfigureAwait(false);
			return claim is null ? TypedResults.NoContent() : TypedResults.Ok(claim);
		})
		.WithName("ClaimWorkflow")
		.WithSummary("Claims the next available batch of workflow or entity messages, waiting up to the given timeout.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/claim/step", static async Task<Results<Ok<StepClaim>, NoContent, NotFound>> (
			HttpContext context,
			string taskHub,
			ClaimStepRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			StepClaim? claim = await store.TryClaimStepAsync(ClampReceiveTimeout(request.ReceiveTimeout), cancellationToken).ConfigureAwait(false);
			return claim is null ? TypedResults.NoContent() : TypedResults.Ok(claim);
		})
		.WithName("ClaimStep")
		.WithSummary("Claims the next available step message, waiting up to the given timeout.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);
	}

	private static void MapLeaseEndpoints(this RouteGroupBuilder group)
	{
		group.MapPost("/store/renew/workflow", static async Task<Results<Ok<RenewLockResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowLockRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			try
			{
				DateTime lockedUntil = await store.RenewWorkflowLockAsync(request.InstanceId, request.LockToken, cancellationToken).ConfigureAwait(false);
				return TypedResults.Ok(new RenewLockResponse { LockedUntil = lockedUntil });
			}
			catch (LeaseLostException exception)
			{
				return LeaseLost(exception);
			}
		})
		.WithName("RenewWorkflowLock")
		.ProducesProblemCodes([StatusCodes.Status409Conflict])
		.WithSummary("Extends a claimed workflow instance's lease.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/renew/step", static async Task<Results<Ok<RenewLockResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			StepLockRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			try
			{
				DateTime lockedUntil = await store.RenewStepLockAsync(request.MessageId, request.LockToken, cancellationToken).ConfigureAwait(false);
				return TypedResults.Ok(new RenewLockResponse { LockedUntil = lockedUntil });
			}
			catch (LeaseLostException exception)
			{
				return LeaseLost(exception);
			}
		})
		.WithName("RenewStepLock")
		.ProducesProblemCodes([StatusCodes.Status409Conflict])
		.WithSummary("Extends a claimed step message's lease.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/abandon/workflow", static async Task<Results<NoContent, NotFound>> (
			HttpContext context,
			string taskHub,
			WorkflowLockRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (request.RetryDelay is { } retryDelay)
			{
				await store.AbandonWorkflowAsync(request.InstanceId, request.LockToken, ClampRetryDelay(retryDelay), cancellationToken).ConfigureAwait(false);
			}
			else
			{
				await store.AbandonWorkflowAsync(request.InstanceId, request.LockToken, cancellationToken).ConfigureAwait(false);
			}

			return TypedResults.NoContent();
		})
		.WithName("AbandonWorkflow")
		.WithSummary("Gives up a claimed workflow instance, immediately claimable again unless RetryDelay holds it back.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/abandon/step", static async Task<Results<NoContent, NotFound>> (
			HttpContext context,
			string taskHub,
			StepLockRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (request.RetryDelay is { } retryDelay)
			{
				await store.AbandonStepAsync(request.MessageId, request.LockToken, ClampRetryDelay(retryDelay), cancellationToken).ConfigureAwait(false);
			}
			else
			{
				await store.AbandonStepAsync(request.MessageId, request.LockToken, cancellationToken).ConfigureAwait(false);
			}

			return TypedResults.NoContent();
		})
		.WithName("AbandonStep")
		.WithSummary("Gives up a claimed step message, immediately claimable again unless RetryDelay holds it back.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/release/workflow", static async Task<Results<NoContent, NotFound>> (
			HttpContext context,
			string taskHub,
			WorkflowLockRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			await store.ReleaseWorkflowAsync(request.InstanceId, request.LockToken, cancellationToken).ConfigureAwait(false);
			return TypedResults.NoContent();
		})
		.WithName("ReleaseWorkflow")
		.WithSummary("Gives up a claimed workflow instance because the caller intentionally stopped processing it.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);
	}
}

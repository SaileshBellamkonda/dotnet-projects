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
	private static void MapApprovalEndpoints(this RouteGroupBuilder group)
	{
		group.MapPost("/store/checkpoint/approvals", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowStoreCheckpoint checkpoint,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			// Refused before anything is applied: a store without the facet would apply the rest and drop the approvals.
			if (store is not IWorkflowApprovalStore)
			{
				return ApprovalFacetUnavailable();
			}

			return await ApplyCheckpointAsync(store, checkpoint, cancellationToken).ConfigureAwait(false);
		})
		.WithName("CheckpointWorkflowWithApprovals")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented, StatusCodes.Status503ServiceUnavailable])
		.WithSummary("Atomically applies everything one dispatched batch changed, the approvals it opens and closes included.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		// 204 rather than 404 for an unknown id, so a client can tell it from a hub or a route that is not there.
		group.MapGet("/store/approvals/{approvalId}", static async Task<Results<Ok<WorkflowApproval>, NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			string approvalId,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowApprovalStore approvals)
			{
				return ApprovalFacetUnavailable();
			}

			WorkflowApproval? approval = await approvals.GetApprovalAsync(approvalId, cancellationToken).ConfigureAwait(false);
			return approval is null ? TypedResults.NoContent() : TypedResults.Ok(approval);
		})
		.WithName("GetApprovalOnStorePlane")
		.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
		.WithSummary("Reads one approval.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/approvals/query", static async Task<Results<Ok<WorkflowApprovalQueryResult>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowApprovalQuery query,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowApprovalStore approvals)
			{
				return ApprovalFacetUnavailable();
			}

			try
			{
				WorkflowApprovalQueryResult result = await approvals
					.QueryApprovalsAsync(query with { PageSize = WorkflowEndpoints.ClampPageSize(query.PageSize) }, cancellationToken)
					.ConfigureAwait(false);
				return TypedResults.Ok(result);
			}
			catch (WorkflowStoreException exception) when (exception is not TransientWorkflowStoreException)
			{
				// Such as a continuation token the store did not issue: the request's fault, not the server's.
				return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
			}
		})
		.WithName("QueryApprovalsOnStorePlane")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Queries approvals, oldest request first.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/approvals/resolve", static async Task<Results<Ok<ResolveApprovalResponse>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			ResolveApprovalRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowApprovalStore approvals)
			{
				return ApprovalFacetUnavailable();
			}

			// A null that "required" lets through, or a number that names no decision, is the caller's mistake too.
			if (string.IsNullOrWhiteSpace(request.ApprovalId) || request.Message is null
				|| request.Result is null || !Enum.IsDefined(request.Result.Decision))
			{
				return TypedResults.Problem("An approval id, a decision and the message that carries it are required.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (request.Result.Decision == ApprovalDecision.Deny && string.IsNullOrWhiteSpace(request.Result.Reason))
			{
				return TypedResults.Problem("A Deny decision requires a reason.", statusCode: StatusCodes.Status400BadRequest);
			}

			WorkflowStoreApprovalResolution resolution = new()
			{
				ApprovalId = request.ApprovalId,
				Result = new ApprovalResult(request.Result.Decision, request.Result.Reason),
				DecidedBy = request.DecidedBy,
				Message = request.Message,
			};

			// Every outcome is a 200: a 404 here would be read as a hub or a route that is not there.
			WorkflowApprovalResolveResult result = await approvals.ResolveApprovalAsync(resolution, cancellationToken).ConfigureAwait(false);
			return TypedResults.Ok(new ResolveApprovalResponse { Result = result });
		})
		.WithName("ResolveApprovalOnStorePlane")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Records a decision and queues it to the workflow, if the approval still accepts one.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);
	}

	private static void MapApprovalNoticeEndpoints(this RouteGroupBuilder group)
	{
		group.MapPost("/store/approvals/notices/claim", static async Task<Results<Ok<WorkflowApprovalNoticeClaim>, NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			ClaimApprovalNoticeRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowApprovalStore approvals)
			{
				return ApprovalFacetUnavailable();
			}

			WorkflowApprovalNoticeClaim? claim = await approvals.TryClaimApprovalNoticeAsync(ClampReceiveTimeout(request.ReceiveTimeout), cancellationToken).ConfigureAwait(false);
			return claim is null ? TypedResults.NoContent() : TypedResults.Ok(claim);
		})
		.WithName("ClaimApprovalNotice")
		.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
		.WithSummary("Leases the next waiting approval notice, waiting up to the given timeout.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/approvals/notices/acknowledge", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			ApprovalNoticeLockRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowApprovalStore approvals)
			{
				return ApprovalFacetUnavailable();
			}

			try
			{
				await approvals.AcknowledgeApprovalNoticeAsync(request.NoticeId, request.LockToken, cancellationToken).ConfigureAwait(false);
				return TypedResults.NoContent();
			}
			catch (LeaseLostException exception)
			{
				return LeaseLost(exception);
			}
		})
		.WithName("AcknowledgeApprovalNotice")
		.ProducesProblemCodes([StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented])
		.WithSummary("Removes a delivered approval notice.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/approvals/notices/abandon", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			ApprovalNoticeLockRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (store is not IWorkflowApprovalStore approvals)
			{
				return ApprovalFacetUnavailable();
			}

			await approvals.AbandonApprovalNoticeAsync(request.NoticeId, request.LockToken, ClampRetryDelay(request.RetryDelay ?? TimeSpan.Zero), cancellationToken).ConfigureAwait(false);
			return TypedResults.NoContent();
		})
		.WithName("AbandonApprovalNotice")
		.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
		.WithSummary("Gives up an approval notice that was not delivered, claimable again after RetryDelay.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);
	}

	/// <summary>Reports whether a queued message would answer an approval.</summary>
	/// <param name="message">The message a caller asks to have queued.</param>
	/// <returns><see langword="true"/> if the engine would read it as an approval's result.</returns>
	/// <remarks>
	/// Read with the serializer the engine reads it with, so that no spelling the engine would accept slips past. A
	/// payload that cannot be read is let through: it is opaque to this plane, and the engine can take no decision from
	/// it either.
	/// </remarks>
	private static bool IsApprovalResult(WorkflowOutboundMessage? message)
	{
		try
		{
			return JsonPayloadSerializer.Default.Deserialize(message?.Payload, typeof(WorkflowMessage)) is WorkflowMessage { Event: ApprovalResolvedRecord };
		}
		catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidOperationException or ArgumentException or FormatException)
		{
			return false;
		}
	}

	/// <summary>Checks the target of every message of a batch against <see cref="InstanceIdRule"/>.</summary>
	/// <param name="messages">The batch a caller asks to have queued.</param>
	/// <returns>The <c>400</c> problem naming <c>TargetInstanceId</c> for the first target outside the rule, or <see langword="null"/> when every target follows it.</returns>
	/// <remarks>
	/// The whole batch is checked before anything is queued, so a refused request enqueues nothing. A message to an id
	/// the database would refuse is not stored and could never be delivered, so the plane answers for it as the database would.
	/// </remarks>
	private static ProblemHttpResult? RefuseTargetInstanceIds(IReadOnlyList<WorkflowOutboundMessage> messages)
	{
		foreach (WorkflowOutboundMessage? message in messages)
		{
			if (WorkflowEndpoints.RefuseInstanceId(nameof(WorkflowOutboundMessage.TargetInstanceId), message?.TargetInstanceId) is { } refusal)
			{
				return refusal;
			}
		}

		return null;
	}

	private static ProblemHttpResult ApprovalResultRefused()
		=> TypedResults.Problem(
			"An approval's result cannot be queued directly; decide the approval, which checks that it still accepts one.",
			statusCode: StatusCodes.Status400BadRequest);
}

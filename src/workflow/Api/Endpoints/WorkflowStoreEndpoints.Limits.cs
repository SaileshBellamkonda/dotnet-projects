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
	// The checkpoint and send routes for steps with a limit, a priority or a fairness key.
	private static void MapLimitCommitEndpoints(this RouteGroupBuilder group)
	{
		group.MapPost("/store/checkpoint/limits", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowStoreCheckpoint checkpoint,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			// Refused before anything is applied: such a store would queue the step unlimited.
			if (!store.SupportsStepLimits)
			{
				return StepLimitsUnavailable();
			}

			// This route takes a checkpoint with approvals too, so it refuses what the approvals route does.
			if (checkpoint.Approvals is not null && store is not IWorkflowApprovalStore)
			{
				return ApprovalFacetUnavailable();
			}

			return await ApplyCheckpointAsync(store, checkpoint, cancellationToken).ConfigureAwait(false);
		})
		.WithName("CheckpointWorkflowWithLimits")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented, StatusCodes.Status503ServiceUnavailable])
		.WithSummary("Atomically applies everything one dispatched batch changed, steps with a limit, priority or fairness key included.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/send-messages/limits", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			IReadOnlyList<WorkflowOutboundMessage> messages,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (!store.SupportsStepLimits)
			{
				return StepLimitsUnavailable();
			}

			// A batch may also ask to run again, which the rerun route refuses for such a store.
			if (!store.CanReviveForRerun && messages.Any(static message => message.RevivesForRerun))
			{
				return TypedResults.Problem(
					"The configured store for this task hub cannot deliver a request to run a finished instance again.",
					statusCode: StatusCodes.Status501NotImplemented);
			}

			// As on the plain send route, so that this one is no way around those refusals.
			if (messages.Any(IsApprovalResult))
			{
				return ApprovalResultRefused();
			}

			if (RefuseTargetInstanceIds(messages) is { } refusal)
			{
				return refusal;
			}

			await store.SendMessagesAsync(messages, cancellationToken).ConfigureAwait(false);
			return TypedResults.NoContent();
		})
		.WithName("SendLimitMessages")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Enqueues messages of which at least one has a limit, priority or fairness key.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);
	}

	private static ProblemHttpResult StepLimitsUnavailable()
		=> TypedResults.Problem(
			"The configured store for this task hub does not enforce step limits, priority or fairness keys.",
			statusCode: StatusCodes.Status501NotImplemented);
}

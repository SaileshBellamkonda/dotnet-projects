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
	private static void MapCommitEndpoints(this RouteGroupBuilder group)
	{
		group.MapPost("/store/checkpoint", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			WorkflowStoreCheckpoint checkpoint,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			return await ApplyCheckpointAsync(store, checkpoint, cancellationToken).ConfigureAwait(false);
		})
		.WithName("CheckpointWorkflow")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status503ServiceUnavailable])
		.WithSummary("Atomically applies everything one dispatched batch changed.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/complete-step", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			StepCompletion completion,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			// Before the store sees it: a refused completion keeps its claim and queues nothing.
			if (IsApprovalResult(completion.Response))
			{
				return ApprovalResultRefused();
			}

			try
			{
				await store.CompleteStepAsync(completion, cancellationToken).ConfigureAwait(false);
				return TypedResults.NoContent();
			}
			catch (LeaseLostException exception)
			{
				return LeaseLost(exception);
			}
		})
		.WithName("CompleteStep")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict])
		.WithSummary("Atomically records a step's response and consumes the claim that produced it.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/create-workflow", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			CreateWorkflowRequest request,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (WorkflowEndpoints.RefuseInstanceId(nameof(request.InstanceId), request.InstanceId) is { } refusal)
			{
				return refusal;
			}

			try
			{
				await store.CreateWorkflowAsync(request, cancellationToken).ConfigureAwait(false);
				return TypedResults.NoContent();
			}
			catch (WorkflowInstanceAlreadyExistsException exception)
			{
				return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status409Conflict);
			}
			catch (InvalidDedupeStatusException exception)
			{
				return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
			}
		})
		.WithName("CreateWorkflow")
		.ProducesProblemCodes([StatusCodes.Status409Conflict, StatusCodes.Status400BadRequest])
		.WithSummary("Atomically creates a workflow instance and enqueues the message that starts it.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/send-messages", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			IReadOnlyList<WorkflowOutboundMessage> messages,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			// The whole batch, so a refused request enqueues nothing rather than everything but the decision.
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
		.WithName("SendMessages")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest])
		.WithSummary("Enqueues messages that are not tied to a claim.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapPost("/store/send-messages/rerun", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			IReadOnlyList<WorkflowOutboundMessage> messages,
			CancellationToken cancellationToken) =>
		{
			if (context.ResolveStore(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			// Refused before anything is queued: such a store would keep the message and never deliver it.
			if (!store.CanReviveForRerun)
			{
				return TypedResults.Problem(
					"The configured store for this task hub cannot deliver a request to run a finished instance again.",
					statusCode: StatusCodes.Status501NotImplemented);
			}

			// As on the plain send route: this one queues the same batch, so it must not be a way around that refusal.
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
		.WithName("SendRerunMessages")
		.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
		.WithSummary("Enqueues messages of which at least one asks a finished instance to run again.")
		.RequireAuthorization(WorkflowApiPolicies.STORE);
	}

	/// <summary>Applies a checkpoint and translates what the store's contract can throw, for both checkpoint routes.</summary>
	/// <param name="store">The hub's store.</param>
	/// <param name="checkpoint">The checkpoint to apply.</param>
	/// <param name="cancellationToken">A token to observe while applying it.</param>
	/// <returns>A task completing with <c>204</c>, <c>409</c> for a lost lease, <c>503</c> for a store that is unavailable or misconfigured, or <c>400</c> for any other store failure.</returns>
	/// <remarks>
	/// The status carries the kind of failure back to <c>HttpWorkflowStore</c>, which reads a <c>5xx</c> as a transient
	/// failure and a <c>400</c> as a permanent one. The engine does not count a transient failure toward poisoning a
	/// workflow and counts a permanent one. It does not count a store that is unavailable (a database outage) or
	/// misconfigured (a missing permission or table) when it meets one in process, so neither must be answered with a
	/// <c>4xx</c>: the workflow has done nothing wrong, and failing it would not fix the store.
	/// </remarks>
	private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> ApplyCheckpointAsync(IWorkflowStore store, WorkflowStoreCheckpoint checkpoint, CancellationToken cancellationToken)
	{
		try
		{
			await store.CheckpointWorkflowAsync(checkpoint, cancellationToken).ConfigureAwait(false);
			return TypedResults.NoContent();
		}
		catch (LeaseLostException exception)
		{
			return LeaseLost(exception);
		}
		catch (WorkflowStoreException exception) when (exception is TransientWorkflowStoreException or WorkflowStoreConfigurationException)
		{
			// A store that is unavailable for now (a deadlock, a lost connection, an aborted attempt) or misconfigured (a
			// missing permission or table) is not the workflow's fault, and the engine does not poison a workflow for
			// either when it meets them in process. A 5xx, which HttpWorkflowStore translates to a
			// TransientWorkflowStoreException: the same effect for the engine over HTTP.
			return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
		}
		catch (WorkflowStoreException exception)
		{
			// What is left of IWorkflowStore's contract here beyond a lease conflict and a store that is unavailable or
			// misconfigured: a failure that repeating the call does not change - e.g. a ContinueAsNew checkpoint naming a
			// previous execution that does not exist. A 4xx, not the 5xx an unhandled exception would surface as: the
			// request is what the store refuses, and HttpWorkflowStore translates any 5xx to a transient failure, which
			// the engine does not count toward poisoning the workflow. It translates this status to the base exception
			// type - see its TranslateFailure remarks.
			return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
		}
	}
}

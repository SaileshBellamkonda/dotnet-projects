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

/// <content>Following one instance as server-sent events instead of polling.</content>
internal static partial class WorkflowEndpoints
{
	/// <summary>Maps the events stream of one instance.</summary>
	/// <remarks>
	/// Answers <c>text/event-stream</c> for as long as the caller reads (<see cref="WorkflowEventStreamResult"/>), and
	/// <c>501</c>, as a problem, when the hub's store has no change feed. The stream carries the instance id, the execution id
	/// and the kind of change, nothing else, so it asks no more than the read it replaces: the policy of reading the instance.
	/// A hub-wide stream is not a control-plane route; a worker's store reads it from the store plane
	/// (<see cref="WorkflowStoreEndpoints"/>).
	/// </remarks>
	private static void MapWorkflowEvents(this RouteGroupBuilder group)
		=> group.MapGet("/workflows/{instanceId}/events", static async Task<Results<WorkflowEventStreamResult, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string instanceId,
				CancellationToken cancellationToken) =>
			{
				if (context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is not { } store)
				{
					return TypedResults.NotFound();
				}

				if (store is not IWorkflowChangeFeed feed)
				{
					return WorkflowEventStreamResult.FacetUnavailable();
				}

				// Before the stream starts, so that an unknown instance is a 404 and not a stream that never says anything. The
				// check is the read the stream stands in for; once it is open, an instance that is purged does not end it.
				if (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is not { } patterns)
				{
					if (store is IWorkflowStateStore state
						&& await state.GetWorkflowStateAsync(instanceId, executionId: null, cancellationToken).ConfigureAwait(false) is null)
					{
						return TypedResults.NotFound();
					}

					return new WorkflowEventStreamResult(feed, new WorkflowChangeFilter { InstanceId = instanceId });
				}

				// A store that cannot say what an execution is called cannot be followed by a restricted caller.
				if (store is not IWorkflowStateStore names)
				{
					return NameFilteringUnavailable();
				}

				WorkflowSnapshot? opened = await names.GetWorkflowStateAsync(instanceId, executionId: null, cancellationToken).ConfigureAwait(false);
				if (opened is null || !WorkflowNamePatterns.IsExecutionAllowed(patterns, opened.Name, opened.Instance.InstanceId))
				{
					return TypedResults.NotFound();
				}

				return new WorkflowEventStreamResult(
					feed,
					new WorkflowChangeFilter { InstanceId = instanceId },
					AdmitAllowedExecution(names, patterns, instanceId, opened.Instance.ExecutionId));
			})
			.WithName("WatchWorkflowEvents")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
			.WithSummary("Follows one workflow instance as server-sent events: a resync event first, then a change event for every change.")
			.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_READ);

	/// <summary>Builds the check that lets a signal of a stream reach a restricted caller only for an execution that was checked.</summary>
	/// <returns>The check, which keeps the execution it last checked.</returns>
	/// <remarks>
	/// A signal names its execution, and a new execution may carry another name under the same instance id, so the id is
	/// checked again, by a state read, when it differs from the one checked. A resync is checked against the current
	/// execution, since what the reader will then read is not known. A signal of the execution already checked costs no
	/// read. A refused signal ends the stream, with the signal unwritten.
	/// </remarks>
	private static Func<WorkflowChange, CancellationToken, ValueTask<bool>> AdmitAllowedExecution(
		IWorkflowStateStore store,
		IReadOnlyList<string> patterns,
		string instanceId,
		string? checkedExecutionId)
	{
		string? checkedId = checkedExecutionId;

		return async (change, cancellationToken) =>
		{
			bool resync = change.Kind == WorkflowChangeKind.ResyncRequired;
			if (!resync && string.Equals(change.ExecutionId, checkedId, StringComparison.Ordinal))
			{
				return true;
			}

			WorkflowSnapshot? snapshot = await store
				.GetWorkflowStateAsync(instanceId, resync ? null : change.ExecutionId, cancellationToken)
				.ConfigureAwait(false);
			if (snapshot is null || !WorkflowNamePatterns.IsExecutionAllowed(patterns, snapshot.Name, snapshot.Instance.InstanceId))
			{
				return false;
			}

			checkedId = snapshot.Instance.ExecutionId;
			return true;
		};
	}
}

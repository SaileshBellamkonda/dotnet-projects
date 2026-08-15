// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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
				if (store is IWorkflowStateStore state
					&& await state.GetWorkflowStateAsync(instanceId, executionId: null, cancellationToken).ConfigureAwait(false) is null)
				{
					return TypedResults.NotFound();
				}

				return new WorkflowEventStreamResult(feed, new WorkflowChangeFilter { InstanceId = instanceId });
			})
			.WithName("WatchWorkflowEvents")
			.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
			.WithSummary("Follows one workflow instance as server-sent events: a resync event first, then a change event for every change.")
			.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_READ);
}

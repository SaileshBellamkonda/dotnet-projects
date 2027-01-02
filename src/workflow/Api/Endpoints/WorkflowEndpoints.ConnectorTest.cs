// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace GoldBull.Workflow.Api.Endpoints;

internal static partial class WorkflowEndpoints
{
	/// <summary>
	/// Whether a name is the connector test workflow, bare or under any service key. Only the connector test route starts
	/// it, which needs the publish permission; every other way of starting a workflow refuses the name.
	/// </summary>
	internal static bool IsConnectorTestName(string name)
		=> string.Equals(name, WorkflowPublishedSteps.TEST_WORKFLOW_NAME, StringComparison.Ordinal)
			|| name.EndsWith("/" + WorkflowPublishedSteps.TEST_WORKFLOW_NAME, StringComparison.Ordinal);

	/// <summary>Refuses to run an instance of the connector test workflow again. A hidden instance was refused before this.</summary>
	/// <remarks>Only a hub whose store keeps connectors can have one, so no other hub is read.</remarks>
	private static async Task<ProblemHttpResult?> RefuseConnectorTestAsync(HttpContext context, string taskHub, string instanceId, CancellationToken cancellationToken)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is IWorkflowConnectorStore and IWorkflowStateStore state
			&& await state.GetWorkflowStateAsync(instanceId, executionId: null, cancellationToken).ConfigureAwait(false) is { } snapshot
			&& IsConnectorTestName(snapshot.Name)
				? TypedResults.Problem($"Instance '{instanceId}' tested a connector; run the test again instead.", statusCode: StatusCodes.Status409Conflict)
				: null;
}

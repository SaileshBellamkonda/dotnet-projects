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
	/// <summary>
	/// The problem type of the <c>404</c> for a connector version the hub does not have, which tells it from a server
	/// without the route. The HTTP store provider matches the same text.
	/// </summary>
	private const string CONNECTOR_NOT_FOUND_PROBLEM_TYPE = "urn:goldbull:workflow:connector-not-found";

	/// <summary>Maps the reads of the connectors a hub has published. Nothing on this plane publishes one or changes its status.</summary>
	private static void MapConnectorEndpoints(this RouteGroupBuilder group)
	{
		group.MapGet("/store/connectors", static async Task<Results<Ok<IReadOnlyList<WorkflowConnectorVersion>>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveStore(taskHub) is not { } store)
				{
					return TypedResults.NotFound();
				}

				if (store is not IWorkflowConnectorStore connectors)
				{
					return ConnectorFacetUnavailable();
				}

				try
				{
					return TypedResults.Ok(await connectors.ListConnectorsAsync(cancellationToken).ConfigureAwait(false));
				}
				catch (WorkflowStoreConfigurationException exception)
				{
					return ConnectorStoreUnavailable(exception);
				}
			})
			.WithName("ListConnectorsOnStorePlane")
			.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
			.WithSummary("Lists every connector version of the hub with its status, without the documents.")
			.RequireAuthorization(WorkflowApiPolicies.STORE);

		group.MapGet("/store/connectors/{name}/versions/{version:int}", static async Task<Results<Ok<WorkflowConnectorVersion>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string name,
				int version,
				string? knownSha256,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveStore(taskHub) is not { } store)
				{
					return TypedResults.NotFound();
				}

				if (store is not IWorkflowConnectorStore connectors)
				{
					return ConnectorFacetUnavailable();
				}

				try
				{
					return await connectors.GetConnectorAsync(name, version, knownSha256, cancellationToken).ConfigureAwait(false) is { } connector
						? TypedResults.Ok(connector)
						: TypedResults.Problem(
							"The task hub has no such connector version.",
							statusCode: StatusCodes.Status404NotFound,
							type: CONNECTOR_NOT_FOUND_PROBLEM_TYPE);
				}
				catch (WorkflowStoreConfigurationException exception)
				{
					return ConnectorStoreUnavailable(exception);
				}
			})
			.WithName("GetConnectorOnStorePlane")
			.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
			.WithSummary("Reads one connector version, without its document when knownSha256 is the hash of the stored one.")
			.RequireAuthorization(WorkflowApiPolicies.STORE);
	}

	private static ProblemHttpResult ConnectorFacetUnavailable()
		=> TypedResults.Problem(
			"The configured store for this task hub does not implement the connector facet.",
			statusCode: StatusCodes.Status501NotImplemented);

	// A store that refuses access or lacks the object stays so however often it is asked. Not a 5xx a worker retries.
	private static ProblemHttpResult ConnectorStoreUnavailable(WorkflowStoreConfigurationException exception)
		=> TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status501NotImplemented);
}

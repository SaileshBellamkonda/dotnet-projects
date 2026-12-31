// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>The routes of the connectors published to a task hub.</summary>
internal static partial class WorkflowConnectorEndpoints
{
	/// <summary>The most bytes a test request takes.</summary>
	private const int MAX_TEST_BYTES = 1024 * 1024;

	public static RouteGroupBuilder MapWorkflowConnectorEndpoints(this RouteGroupBuilder group)
	{
		ArgumentNullException.ThrowIfNull(group);

		// Handlers read the worker registry before their own try blocks.
		group.AddEndpointFilter(static async (context, next) =>
		{
			try
			{
				return await next(context).ConfigureAwait(false);
			}
			catch (WorkflowStoreConfigurationException exception)
			{
				return Refuse(context.HttpContext, StatusCodes.Status501NotImplemented, exception.Message);
			}
		});

		group.MapGet("/connectors", ListAsync)
			.WithName("ListConnectors")
			.WithSummary("Lists the connector versions of the hub with their status.")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status404NotFound, StatusCodes.Status501NotImplemented])
			.RequireEnabled(publishing: false)
			.RequireAuthorization(WorkflowApiPolicies.CONNECTORS_READ);

		group.MapGet("/connectors/{name}/versions/{version:int}", ViewAsync)
			.WithName("GetConnector")
			.WithSummary("Reads one connector version with its document and step names.")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status404NotFound, StatusCodes.Status501NotImplemented])
			.RequireEnabled(publishing: false)
			.RequireAuthorization(WorkflowApiPolicies.CONNECTORS_READ);

		group.MapPost("/connectors/validate", ValidateAsync)
			.WithName("ValidateConnector")
			.WithSummary("Checks the connector document in the body without storing it.")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.WithMetadata(new RequestSizeLimitAttribute(WorkflowConnectorLimits.MAX_DOCUMENT_BYTES))
			.ProducesProblemCodes([StatusCodes.Status404NotFound, StatusCodes.Status413PayloadTooLarge, StatusCodes.Status501NotImplemented])
			.RequireEnabled(publishing: true)
			.RequireAuthorization(WorkflowApiPolicies.CONNECTORS_PUBLISH);

		group.MapPost("/connectors/import", ImportAsync)
			.WithName("ImportConnector")
			.WithSummary("Drafts a connector document from the OpenAPI document in the body. Nothing is stored and no address is fetched.")
			.WithNameTreatment(WorkflowNameTreatment.NoInstanceData)
			.WithMetadata(new RequestSizeLimitAttribute(WorkflowConnectorLimits.MAX_IMPORT_BYTES))
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status413PayloadTooLarge, StatusCodes.Status501NotImplemented])
			.RequireEnabled(publishing: true)
			.RequireAuthorization(WorkflowApiPolicies.CONNECTORS_PUBLISH);

		group.MapPost("/connectors/{name}", PublishAsync)
			.WithName("PublishConnector")
			.WithSummary("Publishes the connector document in the body to the hub.")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.WithMetadata(new RequestSizeLimitAttribute(WorkflowConnectorLimits.MAX_DOCUMENT_BYTES))
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status413PayloadTooLarge, StatusCodes.Status501NotImplemented])
			.WithConnectorAudit("publish")
			.RequireEnabled(publishing: true)
			.RequireAuthorization(WorkflowApiPolicies.CONNECTORS_PUBLISH);

		group.MapPost("/connectors/{name}/versions/{version:int}/retire", RetireAsync)
			.WithName("RetireConnector")
			.WithSummary("Retires a version. It leaves the step catalogue and running instances still use it.")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented])
			.WithConnectorAudit("retire")
			.RequireEnabled(publishing: true)
			.RequireAuthorization(WorkflowApiPolicies.CONNECTORS_PUBLISH);

		group.MapPost("/connectors/{name}/versions/{version:int}/block", BlockAsync)
			.WithName("BlockConnector")
			.WithSummary("Blocks a version. Every later call of it fails.")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.ProducesProblemCodes([StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status501NotImplemented])
			.WithConnectorAudit("block")
			.RequireEnabled(publishing: true)
			.RequireAuthorization(WorkflowApiPolicies.CONNECTORS_PUBLISH);

		group.MapPost("/connectors/{name}/versions/{version:int}/operations/{operation}/test", TestAsync)
			.WithName("TestConnector")
			.WithSummary("Runs one operation in a workflow on a worker, through the named connection.")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.WithMetadata(new RequestSizeLimitAttribute(MAX_TEST_BYTES))
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status413PayloadTooLarge, StatusCodes.Status501NotImplemented])
			.WithConnectorAudit("test")
			.RequireEnabled(publishing: true)
			.RequireAuthorization(WorkflowApiPolicies.CONNECTORS_PUBLISH, WorkflowApiPolicies.WORKFLOWS_CREATE);

		return group;
	}

	// A host maps these routes only when connectors are enabled; the check here holds for one that maps them anyway.
	private static RouteHandlerBuilder RequireEnabled(this RouteHandlerBuilder builder, bool publishing)
		=> builder.AddEndpointFilter(async (context, next) =>
		{
			WorkflowApiOptions options = context.HttpContext.RequestServices.GetRequiredService<WorkflowApiOptions>();
			if (!options.EnableConnectors)
			{
				return Refuse(context.HttpContext, StatusCodes.Status404NotFound, "Connectors are not enabled.");
			}

			return publishing && !options.EnableConnectorPublishing
				? Refuse(context.HttpContext, StatusCodes.Status403Forbidden, "Publishing connectors is not enabled.")
				: await next(context).ConfigureAwait(false);
		});
}

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

/// <content>Calling a durable entity and having its reply.</content>
internal static partial class WorkflowEndpoints
{
	/// <summary>Maps the entity call: an instance of the built-in entity call workflow, whose output is the reply.</summary>
	/// <remarks>
	/// Both policies are required, because it sends an entity an operation and creates a workflow instance to do it.
	/// Nothing is started unless a healthy worker publishes that workflow, since the instance would otherwise only fail
	/// or wait for ever.
	/// </remarks>
	private static void MapEntityCall(this RouteGroupBuilder group)
		=> group.MapPost("/entities/{entityName}/call/{*entityKey}", static async Task<Results<Accepted<StartWorkflowResponse>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string entityName,
				string entityKey,
				CallEntityRequest request,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveClient(taskHub) is not { } client
					|| context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is not { } store)
				{
					return TypedResults.NotFound();
				}

				if (RefuseEntityAddress(entityName, entityKey, out string name) is { } refusal)
				{
					return refusal;
				}

				if (string.IsNullOrWhiteSpace(request?.Operation))
				{
					return TypedResults.Problem("An operation name is required.", statusCode: StatusCodes.Status400BadRequest);
				}

				IReadOnlyList<WorkflowWorkerInfo>? workers = await ReadWorkersAsync(store, cancellationToken).ConfigureAwait(false);
				if (workers is null || !workers.Any(static worker => !worker.IsStale && worker.Definitions.Any(IsEntityCallWorkflow)))
				{
					return TypedResults.Problem(
						"No healthy worker of this task hub runs entity calls. Register them on a worker with AddEntityCallWorkflow().",
						statusCode: StatusCodes.Status501NotImplemented);
				}

				// With the default serializer, whatever the client's is: it is what the workflow reads its input with.
				PreSerializedPayload input = new(JsonPayloadSerializer.Default.Serialize(new EntityCallWorkflowInput
				{
					EntityId = EntityInstanceId.Format(name, entityKey),
					Operation = request.Operation,
					Input = request.Input,
				}));

				WorkflowInstanceId started = await client.StartWorkflowAsync(
					Guid.NewGuid().ToString("N"),
					WorkflowConstants.WORKFLOW_ENTITY_CALL_NAME,
					WorkflowConstants.WORKFLOW_ENTITY_CALL_VERSION,
					input,
					options: null,
					cancellationToken).ConfigureAwait(false);

				return TypedResults.Accepted(
					new Uri(InstanceRouteFor(context, taskHub, started.InstanceId), UriKind.Relative),
					new StartWorkflowResponse { InstanceId = started.InstanceId, ExecutionId = started.ExecutionId });
			})
			.WithName("CallEntity")
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
			.WithSummary("Calls a durable entity through a workflow instance whose output is the reply.")
			.RequireAuthorization(WorkflowApiPolicies.ENTITIES_SIGNAL, WorkflowApiPolicies.WORKFLOWS_CREATE);

	/// <summary>Gets whether a name is the one reserved for the built-in entity call workflow.</summary>
	/// <remarks>
	/// Its input chooses the entity and the operation, so no route may start it from a caller's own input but the entity
	/// call route, which asks for the permission to signal entities.
	/// </remarks>
	private static bool IsEntityCallName(string name)
		=> string.Equals(name, WorkflowConstants.WORKFLOW_ENTITY_CALL_NAME, StringComparison.Ordinal);

	private static bool IsEntityCallWorkflow(WorkflowDefinitionDescriptor definition)
		=> definition.Kind == WorkflowDefinitionKind.Workflow
			&& IsEntityCallName(definition.Name)
			&& string.Equals(definition.Version, WorkflowConstants.WORKFLOW_ENTITY_CALL_VERSION, StringComparison.Ordinal);
}

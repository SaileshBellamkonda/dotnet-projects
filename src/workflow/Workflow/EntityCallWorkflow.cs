// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Calls one durable-entity operation and completes with its reply, so that a caller outside any workflow can have a
/// request and a response: it starts an instance and reads its output.
/// </summary>
/// <remarks>
/// A failed operation fails the instance, with the entity's failure as its failure details. Nothing here depends on the
/// worker's payload serializer: the operation's input and reply are passed on as they are.
/// </remarks>
[Workflow(Name = WORKFLOW_ENTITY_CALL_NAME, Version = WORKFLOW_ENTITY_CALL_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via reflection by the Workflow runtime, so it is not actually unused.")]
internal sealed class EntityCallWorkflow : WorkflowDefinition
{
	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="input"/> names no entity or no operation.</exception>
	public override async Task<string?> Execute(WorkflowRunContext context, string? input)
	{
		ArgumentNullException.ThrowIfNull(context);

		EntityCallWorkflowInput? call = (EntityCallWorkflowInput?)JsonPayloadSerializer.Default.Deserialize(input, typeof(EntityCallWorkflowInput));

		// Anything but an entity id would address a workflow instance, which never replies.
		if (call is null || !EntityInstanceId.IsEntity(call.EntityId) || string.IsNullOrWhiteSpace(call.Operation))
		{
			throw new ArgumentException("An entity call needs an '@name@key' entity id and an operation name.", nameof(input));
		}

		return await context.CallEntitySerialized(call.EntityId, call.Operation, call.Input?.GetRawText()).ConfigureAwait(true);
	}
}

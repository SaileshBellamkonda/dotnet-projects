// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Sends one event to a workflow instance and completes, so that host code whose store client cannot raise the event
/// itself can have it sent by a worker.
/// </summary>
/// <remarks>
/// The input names the target, so the instance is as trusted as whoever starts it: start it hidden, and only from trusted
/// host code that chose the target. A target shaped like an entity id fails the instance, because an event to an entity
/// runs one of its operations.
/// </remarks>
[Workflow(Name = WORKFLOW_EVENT_RELAY_NAME, Version = WORKFLOW_EVENT_RELAY_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via reflection by the Workflow runtime, so it is not actually unused.")]
internal sealed class EventRelayWorkflow : WorkflowDefinition
{
	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="input"/> names no workflow instance or no event.</exception>
	public override Task<string?> Execute(WorkflowRunContext context, string? input)
	{
		ArgumentNullException.ThrowIfNull(context);

		EventRelayWorkflowInput? relay = (EventRelayWorkflowInput?)JsonPayloadSerializer.Default.Deserialize(input, typeof(EventRelayWorkflowInput));

		if (relay is null || string.IsNullOrWhiteSpace(relay.InstanceId) || EntityInstanceId.IsEntity(relay.InstanceId) || string.IsNullOrWhiteSpace(relay.EventName))
		{
			throw new ArgumentException("An event relay needs the id of a workflow instance, not of an entity, and an event name.", nameof(input));
		}

		context.SendEvent(relay.InstanceId, relay.EventName, new PreSerializedPayload(relay.Data?.GetRawText()));
		return Task.FromResult<string?>(null);
	}
}
